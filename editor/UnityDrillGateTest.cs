// UnityDrillGateTest.cs — the Bake Tests row that runs the Unity drills (2026-12-21, review 8).
//
// Review 8 counted 21 of 45 drills under tools/ that no gate ran: twenty Unity drills (the Lab's Save, filters, stale
// probe and Verify place, Vehicle Generate in Unity, the Workshop's ticks, the flag tint step, the Nation Flags, Tech
// Requires All, Units and Yield Icons windows, the camera view against the game's assemblies, ...) and the .max reader
// drill. Each boots Unity on a throwaway project, so they are too slow for the push; `tools/check.sh` runs them as
// HAF_GATE=unity, one after another, and this row is that run - the same pattern as the parity row
// (BlenderParityGateTest), whose process handling, verdict reading and cancellation it reuses. The push's
// tools/check-drill-wiring.py fails a new drill that no mode names.
//
// What a person sees meanwhile: every drill starts its own Unity editor in batch mode (not this one); the two window
// drills (Tech Requires All, the Verify report's place) open real windows for a moment and put the saved places of
// those windows back; the gate lock is held, so a push started meanwhile waits for it. About an hour.
using System;
using System.IO;
using UnityEngine;

public static class UnityDrillGateTest
{
    const int TimeoutMs = 180 * 60 * 1000;   // about an hour; each drill also has the gate's own step limit (45 min)

    public static BakeTestSection RunSection()
    {
        var s = new BakeTestSection { title = "the Unity drills (tools/check.sh, HAF_GATE=unity): each on a throwaway Unity project, one after another" };
        var body = new System.Text.StringBuilder();
        string root = BlenderParityGateTest.RepoRoot();
        string gate = root == null ? null : Path.Combine(root, "tools", "check.sh").Replace('\\', '/');
        if (gate == null || !File.Exists(gate))
        {
            s.skip = 1; body.AppendLine("SKIP — tools/check.sh not found beside the package (the package must be the repository's editor/ folder, not a copy): " + (gate ?? "no package path"));
            s.body = body.ToString(); return s;
        }
        string bash = BlenderParityGateTest.FindBash();
        if (bash == null)
        {
            s.skip = 1; body.AppendLine("SKIP — Git's bash.exe not found (Git for Windows under Program Files, or bash on PATH outside System32): the drills are shell scripts");
            s.body = body.ToString(); return s;
        }
        string project = Environment.GetEnvironmentVariable("HAF_UNITY_PROJECT");
        if (string.IsNullOrEmpty(project) || !Directory.Exists(project)) project = Directory.GetParent(Application.dataPath).FullName;
        var psi = new System.Diagnostics.ProcessStartInfo(bash, "\"" + gate + "\"")
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = root };
        psi.EnvironmentVariables["HAF_GATE"] = "unity";
        psi.EnvironmentVariables["HAF_ALLOW_SKIP"] = "0";
        psi.EnvironmentVariables["HAF_UNITY_PROJECT"] = project.Replace('\\', '/');
        string blender = UniversalBaker.FindBlender();   // the rig_anim import drill compares with Blender's own import
        if (!string.IsNullOrEmpty(blender) && File.Exists(blender)) psi.EnvironmentVariables["BLENDER"] = blender.Replace('\\', '/');
        foreach (var name in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE", "GIT_COMMON_DIR", "GIT_OBJECT_DIRECTORY",
            "GIT_ALTERNATE_OBJECT_DIRECTORIES", "GIT_PREFIX", "GIT_CONFIG", "GIT_CONFIG_PARAMETERS", "GIT_CONFIG_COUNT" })
            psi.EnvironmentVariables.Remove(name);
        string cancelFile = Path.Combine(Path.GetTempPath(), "haf-gate-cancel-" + Guid.NewGuid().ToString("N"));
        psi.EnvironmentVariables["HAF_GATE_CANCEL_FILE"] = cancelFile.Replace('\\', '/');
        body.AppendLine("gate: " + gate + "  (bash " + bash + ")");
        body.AppendLine("modding project: " + project + (blender != null ? "   Blender: " + blender : ""));
        string o = "", e = ""; bool finished, drained; int rc;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            using (var p = System.Diagnostics.Process.Start(psi))
            {
                finished = BlenderParityGateTest.RunGate(p, cancelFile, TimeoutMs, () => BakeTestRunnerWindow.Progress.CancelRequested,
                    () => BakeTestRunnerWindow.Progress.Heartbeat(), out o, out e, out drained);
                rc = finished ? p.ExitCode : -1;
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            s.fail = 1; body.AppendLine("FAIL — could not start the gate: " + ex.Message);
            s.body = body.ToString(); return s;
        }
        finally { try { File.Delete(cancelFile); } catch { } }
        BlenderParityGateTest.ReadResult(s, o, e, finished, drained, rc, watch.Elapsed.TotalSeconds, "Unity drill", TimeoutMs);
        s.body = body + s.body;
        return s;
    }
}
