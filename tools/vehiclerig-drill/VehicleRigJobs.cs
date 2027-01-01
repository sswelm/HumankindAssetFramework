// VehicleRigJobs.cs - the vehicle_rig.py JOBS of the Vehicle Lab's saved recipes (tools/vehiclerig_drill.sh, step (a) of the
// vehicle_rig port, 2026-10-14): each the argument vector a Generate hands Blender for that recipe, built by the SAME
// builder the window uses (editor/VehicleRigArgs.cs: VehicleRigArgLine.RigArgv on VehicleRigArgLine.RigArgsFromRecipe),
// with the names files and the placement file written under the work folder as the window writes them under its
// preview folder - so the drill runs the script on exactly what a Generate runs it on. The Lab's gate rows hold the
// window's fields to this reader on every saved recipe (VehicleLabWindow.GenerateHeadless).
//
//   VehicleRigJobs.exe <recipes dir> <work dir> [--max-mb N] [--all]
//
// EVERY RECIPE IS THE DEFAULT (2026-12-26, the ninth critical review). Until then a recipe whose source was over 40 MB was
// LEFT unless --all was given, and the drill gave --all only under FULL=1: 14 of 68 saved recipes - the Galliot, the one real
// hull-along-Y oar model, among them - skipped every default parity run while the C# route baked them. A size cap is now
// something the caller asks for (--max-mb N: a quick local run, VEHICLERIG_MAX_MB=N in the drill); --all still overrides it,
// so FULL=1 means what it meant.
//
// One TAB-separated line per recipe:
//   JOB <key> <argv[0]> <argv[1]> ... <argv[k]>      the script's arguments after `--`; argv[2] (the output GLB) and argv[3]
//                                                     (the preview FBX) are the dump's to replace: the key's own files
//   FAST <key> <argv...>                              the same for a recipe on the source-skeleton fast path (rigfast)
//   LEFT <key> <reason>                               a recipe over a size cap that was asked for (--max-mb; FULL=1 / --all takes them) or an .obj/.blend source
//   UNAVAILABLE <key> <reason>                        the source model is not on this machine (exit 3)
//   INVALID <key> <reason>                            the recipe cannot be read (exit 1)
// A key is the recipe file's stem; a name may hold TAB-free characters only (a TAB in a part name is INVALID).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

static class VehicleRigJobs
{
    public static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        return Run(args, Console.Out);
    }

    /// <summary>The size cap: a recipe is LEFT only when a cap was ASKED FOR (--max-mb), --all did not override it, and its
    /// source (with its second model) is over the cap. No cap asked: every recipe is a job, whatever its size.</summary>
    internal static bool OverCap(double mb, double? maxMb, bool all) => !all && maxMb.HasValue && mb > maxMb.Value;

    /// <summary>The options after the two folders. False: not this tool's arguments (the usage line). A cap must be a finite
    /// number above zero - `--max-mb 0` or `--max-mb nan` would leave every recipe or none, and neither is a sample.</summary>
    internal static bool ParseOptions(string[] args, out double? maxMb, out bool all)
    {
        maxMb = null; all = false;
        for (int i = 2; i < args.Length; i++)
        {
            if (args[i] == "--all") all = true;
            else if (args[i] == "--max-mb" && i + 1 < args.Length && double.TryParse(args[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out double cap)
                     && cap > 0 && !double.IsInfinity(cap)) { maxMb = cap; i++; }
            else return false;
        }
        return true;
    }

    /// <summary>Main, with its lines written to `output` (Tests/VehicleRigJobsTests.cs runs it on a folder of recipes it
    /// writes).</summary>
    internal static int Run(string[] args, TextWriter output)
    {
        if (args.Length < 2 || !ParseOptions(args, out double? maxMb, out bool all)) { output.WriteLine("usage: VehicleRigJobs.exe <recipes dir> <work dir> [--max-mb N] [--all]"); return 2; }
        string recipesDir = args[0], work = args[1];
        if (!Directory.Exists(recipesDir)) { output.WriteLine("INVALID\t-\tno recipes directory at " + recipesDir); return 1; }
        Directory.CreateDirectory(work);
        int unavailable = 0, invalid = 0;
        foreach (var file in Directory.GetFiles(recipesDir, "*.json").OrderBy(f => Path.GetFileName(f), StringComparer.Ordinal))
        {
            string key = Path.GetFileNameWithoutExtension(file);
            try
            {
                var r = VehicleRigArgLine.RigArgsFromRecipe(File.ReadAllText(file));
                var a = r.args;
                if (string.IsNullOrWhiteSpace(a.srcFile)) { output.WriteLine($"INVALID\t{key}\tno source model"); invalid++; continue; }
                if (!File.Exists(a.srcFile)) { output.WriteLine($"UNAVAILABLE\t{key}\tsource missing: {a.srcFile}"); unavailable++; continue; }
                if (a.srcFile2.Length > 0 && !File.Exists(a.srcFile2)) { output.WriteLine($"UNAVAILABLE\t{key}\tsecond model missing: {a.srcFile2}"); unavailable++; continue; }
                string srcExt = Path.GetExtension(a.srcFile).ToLowerInvariant();
                if (srcExt != ".glb" && srcExt != ".gltf" && srcExt != ".fbx") { output.WriteLine($"LEFT\t{key}\tthe source is {srcExt}: Blender's own importer, not read here"); continue; }   // an .fbx reads through the FBX reader (step 6f)
                double mb = new FileInfo(a.srcFile).Length / 1048576.0 + (a.srcFile2.Length > 0 ? new FileInfo(a.srcFile2).Length / 1048576.0 : 0);
                if (OverCap(mb, maxMb, all))
                {
                    output.WriteLine("LEFT\t" + key + "\tover " + maxMb.Value.ToString("0.###", CultureInfo.InvariantCulture) + " MB (" + mb.ToString("0.0", CultureInfo.InvariantCulture)
                                      + " MB; the cap was asked for: without VEHICLERIG_MAX_MB, or with FULL=1, it is taken)");
                    continue;
                }
                // the names files, as the window writes them (one name per line, the recipe's order), under <work>/<key>/
                string dir = Path.Combine(work, key); Directory.CreateDirectory(dir);
                foreach (var role in VehicleRigArgLine.NamesRoles)
                {
                    var names = VehicleRigArgLine.NamesOf(r, role);
                    if (names.Any(n => n.IndexOf('\t') >= 0 || n.IndexOf('\n') >= 0)) throw new InvalidDataException("a part name holds a tab or a newline");
                    string path = Path.Combine(dir, key + "_" + role + ".txt").Replace('\\', '/');
                    if (role == "default" && !(a.defaultReducePct > 0f || a.defaultReducePct < 0f)) { if (File.Exists(path)) File.Delete(path); a.namesFiles[role] = path; continue; }   // the window writes it only when the dial asks
                    File.WriteAllLines(path, names, new UTF8Encoding(false));
                    a.namesFiles[role] = path;
                }
                // every two-sided part - the role's and the checked groups' - in the file the twosided= tag names (the window: <base>_twosidedparts.txt)
                var twoSided = VehicleRigArgLine.TwoSidedNames(r);
                if (twoSided.Any(n => n.IndexOf('\t') >= 0 || n.IndexOf('\n') >= 0)) throw new InvalidDataException("a part name holds a tab or a newline");
                string two = Path.Combine(dir, key + "_twosidedparts.txt").Replace('\\', '/');
                if (twoSided.Length > 0) { File.WriteAllLines(two, twoSided, new UTF8Encoding(false)); a.twoSidedFile = two; }
                else { if (File.Exists(two)) File.Delete(two); a.twoSidedFile = null; }
                var unmarked = VehicleRigArgLine.TwoSidedUnmarkedNames(r);
                string unmarkedPath = Path.Combine(dir, key + "_twosidedunmarked.txt").Replace('\\', '/');
                if (unmarked.Length > 0) { File.WriteAllLines(unmarkedPath, unmarked, new UTF8Encoding(false)); a.twoSidedUnmarkedFile = unmarkedPath; }
                else if (File.Exists(unmarkedPath)) File.Delete(unmarkedPath);
                var placement = VehicleRigArgLine.PlacementLines(r);
                string tx = Path.Combine(dir, key + "_parttx.txt").Replace('\\', '/');
                if (placement.Length > 0) { File.WriteAllLines(tx, placement, new UTF8Encoding(false)); a.partTxFile = tx; }
                else { if (File.Exists(tx)) File.Delete(tx); a.partTxFile = null; }
                a.outGlb = Path.Combine(dir, key + "_Spin.glb").Replace('\\', '/'); a.previewFbx = "";   // the dump's to replace; no preview FBX in the drill
                a.reduceKeepTexture = false;   // the C# route's own cut, which Blender has not: the recipe is compared on everything else
                var argv = VehicleRigArgLine.RigArgv(a).Select(x => x.value).ToList();
                if (argv.Any(v => v.IndexOf('\t') >= 0 || v.IndexOf('\n') >= 0)) throw new InvalidDataException("an argument holds a tab or a newline");
                output.WriteLine((a.fast ? "FAST\t" : "JOB\t") + key + "\t" + string.Join("\t", argv));
            }
            catch (Exception e) { output.WriteLine($"INVALID\t{key}\t{e.GetType().Name}: {e.Message}"); invalid++; }
        }
        return invalid > 0 ? 1 : unavailable > 0 ? 3 : 0;
    }
}
