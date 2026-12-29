// EditorRules.cs — PURE decision kernels extracted from the Unity-bound editor windows so the plugin test
// suite can compile and lock them (the GlbDisconnectedParts pattern: production compiles this file in the
// Unity editor assembly; Tests/HumankindAssetFramework.Tests.csproj compiles the same source Unity-free).
//
// The rule for what lives here: logic whose WRONGNESS is invisible at use time. The extraction predicate
// below was wrong for a month (review finding 2, 2026-09-07: it demanded a file only multi-material sources
// have, so single-material hand-edits were deleted on every bake) and nothing crashed, logged, or failed —
// the checkbox just didn't do its job. That failure class is exactly what a unit test catches and an eyeball
// doesn't. Keep these kernels free of UnityEngine/UnityEditor types and of file I/O: callers gather the
// facts, the kernel decides.
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Registry save/load decisions (ModelRegistry calls these; RegistryRulesTests locks them). Extracted in review of
/// PR #100: they guard a pack of 37 models against being written over with an empty list, and the only proof they
/// worked was a one-off manual drill that three later commits never re-ran. A guard like that rots silently.
/// </summary>
public static class RegistryRules
{
    /// <summary>
    /// Does the raw pack text carry a "models" ARRAY? JsonUtility reads `{}` and `"models": []` alike (the list field
    /// defaults to empty), so an empty parse proves nothing on its own: every pack.json the editor writes carries the
    /// key, and a source without it is a broken edit, not an empty pack.
    /// </summary>
    public static bool HasModelsArray(string json) => HasArray(json, "models");

    /// <summary>
    /// The same rule for any registry: an empty parse is an empty registry only when the raw text carries the list's
    /// key as an array (districts: "districts", formations: "links", sounds: "overrides"). `{}`, a file with the wrong
    /// keys and a 0-byte file are broken files, not empty registries (critical review 2026-09-30: SingleSourceRegistry
    /// still read them as "zero entries", and one bake then wrote a one-entry file over the source and the deploy).
    /// </summary>
    public static bool HasArray(string json, string key)
    {
        try { return Newtonsoft.Json.Linq.JObject.Parse(json ?? "")[key] is Newtonsoft.Json.Linq.JArray; }
        catch { return false; }
    }

    public enum EmptySourceVerdict { Allow, RefuseDeployedHasModels, RefuseDeployedUnreadable }

    /// <summary>
    /// May a save go ahead when the SOURCE holds no models? Only when the editor itself wrote it that way (the last
    /// model removed), or when nothing else could still hold them. Every editor save writes both copies, so a deployed
    /// copy that still has models means the source was emptied outside the editor, and a deployed copy that cannot be
    /// READ is no evidence of an empty pack. `deployedModels`: -1 = exists but unreadable, 0 = absent or provably empty.
    /// </summary>
    public static EmptySourceVerdict JudgeEmptySource(bool sourceExists, int sourceModels, bool writtenByEditor, int deployedModels)
    {
        if (!sourceExists || sourceModels > 0 || writtenByEditor) return EmptySourceVerdict.Allow;
        if (deployedModels > 0) return EmptySourceVerdict.RefuseDeployedHasModels;
        if (deployedModels < 0) return EmptySourceVerdict.RefuseDeployedUnreadable;
        return EmptySourceVerdict.Allow;
    }

    /// <summary>
    /// The text the editor's-own-write fingerprint is taken of: line endings normalized. The source is git-tracked,
    /// and git's autocrlf rewriting it on a checkout is not somebody else emptying it (review of PR #100, P3).
    /// </summary>
    public static string FingerprintText(string json) => (json ?? "").Replace("\r\n", "\n");

    /// <summary>
    /// A deploy the game held the file against is retried from Load(), which every window polls. Backing off keeps a
    /// running game's config folder from being written to on every repaint: 2, 4, 8, 16 s, then every 30 s.
    /// </summary>
    public static double PendingRetryDelay(int failures) => Math.Min(30.0, 2.0 * Math.Pow(2, Math.Max(0, Math.Min(failures, 8))));
    public static bool PendingRetryDue(double now, double lastAttempt, int failures) => lastAttempt < 0 || now - lastAttempt >= PendingRetryDelay(failures);

    /// <summary>
    /// Why a file could not be READ - as against one that was read and is broken. Only the second is corruption;
    /// calling the first "corrupt" put a one-click `git checkout -- pack.json` in front of the user for a file with
    /// nothing wrong in it (review of PR #100, P1). Two kinds, because they are not equally temporary (second round):
    /// a lock (IOException - another program has it open, or is replacing it) clears by itself, while access denied
    /// is either a file mid-delete, which also clears, or its permissions, which never do on their own.
    /// </summary>
    public enum ReadFailure { NotARead, Locked, AccessDenied }
    public static ReadFailure ClassifyReadFailure(Exception e) =>
        e is UnauthorizedAccessException ? ReadFailure.AccessDenied : e is System.IO.IOException ? ReadFailure.Locked : ReadFailure.NotARead;

    /// <summary>What the user is told about a read that failed - true for every case the kind covers, and no more.</summary>
    public static string ReadFailureAdvice(ReadFailure kind) => kind == ReadFailure.AccessDenied
        ? "Windows refuses read access to it: either its permissions, or it is being deleted. If a program is replacing it, this clears on the next refresh; if it persists, check the file's permissions - that will not clear by itself."
        : "Another program has it open or is replacing it (an editor saving, git, a sync tool); the next refresh tries again by itself.";

    /// <summary>
    /// The recovery controls ("Restore last deploy", "Restore last commit" - a git checkout) only for a source that was
    /// READ and found broken, never while it cannot be read at all: an earlier corrupt verdict is about bytes nobody can
    /// see right now, and the file may have been repaired since - its fix uncommitted, one click from being checked out
    /// away (outside review of PR #100, second round). A lock takes precedence until the file can be read again.
    /// </summary>
    public static bool ShowRecoveryControls(bool corrupt, bool locked) => corrupt && !locked;

    /// <summary>
    /// What a registry save did (review of PR #102, second round). Refused = NOTHING was written: the file is as it was.
    /// Unknown = a contested write could not be settled, so the file may hold this save or another version - a caller
    /// may not describe the disk then. `false` from the bool API is either.
    /// </summary>
    public enum SaveOutcome { Saved, Refused, Unknown }

    /// <summary>
    /// What a Remove did (review of PR #102): "it wasn't there" and "the read or the save failed" were one `false`.
    /// Failed = nothing was written; Unknown = the save could not be settled (SaveOutcome.Unknown).
    /// </summary>
    public enum RemoveResult { Removed, NotPresent, Failed, Unknown }

    /// <summary>
    /// The verdict of a Remove. A read that FAILED returns an empty list, so "not found" in it proves nothing: that is
    /// Failed, and nothing is saved. Only a read that worked may say NotPresent; a found entry is Removed only if the
    /// save that drops it went through, and Unknown if it could not be settled. <paramref name="save"/> is called only
    /// when there is something to save.
    /// </summary>
    public static RemoveResult JudgeRemove(bool readFailed, bool found, Func<SaveOutcome> save)
    {
        if (readFailed) return RemoveResult.Failed;
        if (!found) return RemoveResult.NotPresent;
        switch (save())
        {
            case SaveOutcome.Saved: return RemoveResult.Removed;
            case SaveOutcome.Unknown: return RemoveResult.Unknown;
            default: return RemoveResult.Failed;
        }
    }
}

/// <summary>
/// A WINDOW'S CACHE OF A SLOW READ THAT CAN FAIL (review of PR #102). The windows cache the registry because reading it
/// is slow - but a read that failed returns an empty list, and caching THAT showed "no entries" until the window
/// regained focus, however long ago the file became readable again. Only a read that worked is kept. A failed one is
/// returned for now, with ReadFailed set so the window can say why its list is empty, and read again once
/// <c>retryAfter</c> seconds have passed (a failing read can be slow too: the registry's sleeps on a missing file).
/// </summary>
public sealed class ReadCache<T> where T : class
{
    readonly Func<T> read;
    readonly Func<bool> readFailed;
    readonly double retryAfter;
    T kept, lastFailed;
    double failedAt;

    /// <param name="read">the read</param><param name="readFailed">asked right after it: did that read fail?</param>
    public ReadCache(Func<T> read, Func<bool> readFailed, double retryAfter) { this.read = read; this.readFailed = readFailed; this.retryAfter = retryAfter; }

    public bool ReadFailed { get; private set; }

    public T Get(double now)
    {
        if (kept != null) { ReadFailed = false; return kept; }
        if (lastFailed != null && now - failedAt < retryAfter) return lastFailed;   // ReadFailed stays true
        var value = read();
        ReadFailed = readFailed();
        if (ReadFailed) { lastFailed = value; failedAt = now; }
        else { kept = value; lastFailed = null; }
        return value;
    }

    /// <summary>Read again on the next Get (after a save, or when the window regains focus).</summary>
    public void Drop() { kept = null; lastFailed = null; }
}

/// <summary>
/// WHICH VERSION OF THE ERA SETTINGS A WINDOW HOLDS (outside review of PR #100, third and fourth rounds). SaveStatics is
/// the one save not fed by a fresh Load(): it writes the grid the Era Lab shows over whatever the file holds now. A Lab
/// loads version A; another window, git or a hand edit replaces the file with B; the Lab's refresh is caught by a lock
/// and changes nothing - and SaveStatics wrote A's grid over B. So the WINDOW keeps the print of the settings it copied
/// (or last wrote), and SaveStatics may write only over a file whose settings still carry that print. One per window,
/// never one per session: a session-wide token was advanced by ANY window's Load() while the Era Lab still showed A,
/// and then passed A over B. A print of the era settings alone, not of the whole file: a model baked in the Factory
/// changes the file without touching the grid, and must not lock the Era Lab out.
/// </summary>
public sealed class StaticsVersion
{
    string held = "";
    /// <summary>A Load() that really read the statics from a file: the session now holds that version.</summary>
    public void Loaded(string print) => held = print ?? "";
    /// <summary>A save that wrote the session's statics: the file now holds what the session holds.</summary>
    public void Saved(string print) => held = print ?? "";
    /// <summary>May the session's statics be written over a file whose statics carry <paramref name="diskPrint"/>?</summary>
    public bool MaySaveOver(string diskPrint) => held.Length > 0 && held == (diskPrint ?? "");
    public bool Held => held.Length > 0;
}

/// <summary>
/// A YES/NO CHECK TOO SLOW FOR A REPAINT (git: up to its 5 s timeout), run off the calling thread (review of PR #101,
/// fifth round). The Prop Lab asked git synchronously on repaint, and stamped its cache BEFORE the call, so a call
/// that timed out left the cache already expired and the next repaint blocked again. Here a caller never waits: it
/// gets the latest answer that has ARRIVED, a new check starts only when none is running, and the age that decides a
/// re-check is counted from when the answer arrived, not from when it was asked.
/// THREE answers (sixth round): true, false, and null = NOT KNOWN — no answer has arrived yet, or the check couldn't
/// tell (returned null, threw). "Not known" is never reported as "no": the window showed a tracked registry as an
/// empty one while the first git lookup was running or had timed out.
/// </summary>
public sealed class BackgroundCheck
{
    readonly Func<bool?> check;
    readonly double maxAge;
    System.Threading.Tasks.Task<bool?> running;
    bool? answer;
    double answeredAt = double.NaN;

    public BackgroundCheck(Func<bool?> check, double maxAgeSeconds) { this.check = check; maxAge = maxAgeSeconds; }

    /// <summary>
    /// The latest answer, without waiting; null when none is known. <paramref name="now"/> is the caller's clock in
    /// seconds. Starts a check when none is running and there is no answer yet, or the last one arrived more than
    /// maxAge ago; <paramref name="started"/> says so (the caller may want to repaint once it lands).
    /// </summary>
    public bool? Latest(double now, out bool started)
    {
        started = false;
        if (running != null)
        {
            if (!running.IsCompleted) return answer;
            answer = running.Status == System.Threading.Tasks.TaskStatus.RanToCompletion ? running.Result : null;   // threw: not known
            answeredAt = now;   // it has arrived: the age counts from here
            running = null;
        }
        if (double.IsNaN(answeredAt) || now - answeredAt > maxAge)
        {
            running = System.Threading.Tasks.Task.Run(check);
            started = true;
        }
        return answer;
    }

    /// <summary>A check is running and its answer hasn't been taken yet.</summary>
    public bool Pending => running != null && !running.IsCompleted;

    /// <summary>Drop the answer: the next Latest asks afresh (a running check still lands).</summary>
    public void Forget() { answer = null; answeredAt = double.NaN; }
}

/// <summary>
/// THE FACTORY'S REMOVE SNAPSHOT: where it may live and what it may be called (outside review of PR #102, fourth round).
/// The snapshot folder was `&lt;backup root&gt;/_removed_&lt;stamp&gt;_&lt;resource name&gt;`, with the name straight from the
/// registry's JSON — nothing at bake time keeps path separators or `..` out of it — and the cleanup after a remove that
/// didn't happen deleted that folder recursively. A name built to escape the root resolved from `D:\HAF_Backups` to
/// `D:\target`. So the folder name is SANITISED here (no separators, no invalid characters, never empty), and nothing is
/// ever deleted unless the resolved path is a direct child of the resolved root that carries the snapshot prefix.
/// Pure: paths in, verdicts out; no I/O.
/// </summary>
public static class BackupRules
{
    public const string RemovedPrefix = "_removed_";
    /// <summary>The marker a snapshot carries while its removal is NOT proven to have happened (see the Factory).</summary>
    public const string AttemptedMarker = "removal-not-done.txt";

    /// <summary>The snapshot folder's name: the prefix, the stamp, and the resource name made safe as ONE path segment.</summary>
    public static string SnapshotFolderName(string stamp, string resourceName) => RemovedPrefix + stamp + "_" + SafeSegment(resourceName);

    public const string DeletedPrefix = "_deleted_";

    static readonly HashSet<string> RigRoleFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        { "anim", "anim_move", "anim_after", "anim_attack", "anim_combat", "anim_premove", "anim_idle", "anim_idlealt", "anim_idlealt2" };

    /// <summary>
    /// The animated bake's REGENERATED rig assets: what the rig import writes under <c>Assets/FactorySource/&lt;name&gt;/anim/</c>
    /// (or a role folder <c>anim_&lt;role&gt;/</c>) and deletes first on every bake - the rig prefab, the rig meshes, a material
    /// per source material, the clip containers. Match the producer's resource-specific filenames, not all files with
    /// a prefab/asset/material extension: hand-authored assets in these folders are not regenerated. Directories are
    /// never exempt; callers supply the AssetDatabase's folder fact. The delete guard skips these generated files
    /// for the reason it skips preview scratch and test fixtures: they rebuild from the source on the next bake, and the
    /// T-62's hundred materials cost a bake 105 guard snapshots, each a folder, a copy, a manifest and a stack-traced
    /// Console line (2026-11-09). ONE rule for the guard and for the bake's own delete loop, so neither can drift from the
    /// other: what the bake deletes here is exactly what the guard lets go. The source (.glb/.fbx/.obj, the albedos, the
    /// recorded arguments) sits beside <c>anim/</c>, not in it, and stays guarded.
    /// </summary>
    public static bool IsRegeneratedRigAsset(string assetPath, bool isFolder)
    {
        if (isFolder || string.IsNullOrEmpty(assetPath)) return false;
        string p = assetPath.Replace('\\', '/');
        var seg = p.Split('/');
        // Assets / FactorySource / <name> / anim[_role] / <leaf> - exactly five segments, nothing deeper
        if (seg.Length != 5 || seg[0] != "Assets" || !seg[1].Equals("FactorySource", StringComparison.OrdinalIgnoreCase)) return false;
        string resource = seg[2];
        if (resource.Length == 0 || resource.Any(c => !(char.IsLetterOrDigit(c) || c == '_' || c == '-'))) return false;
        if (!RigRoleFolders.Contains(seg[3])) return false;
        string leaf = seg[4];
        if (leaf.Equals(resource + "_anim.prefab", StringComparison.OrdinalIgnoreCase)) return true;
        bool Numbered(string kind, string extension)
        {
            string prefix = resource + kind;
            if (!leaf.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !leaf.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return false;
            int end = leaf.Length - extension.Length;
            if (end <= prefix.Length) return false;
            for (int i = prefix.Length; i < end; i++) if (leaf[i] < '0' || leaf[i] > '9') return false;
            return true;
        }
        if (Numbered("_rigmesh", ".asset") || Numbered("_rigmesh_atlas", ".asset") || Numbered("_rigmat", ".mat")) return true;
        // The roles sidecar may carry custom role identifiers; ImportGlbRig writes a container for every one.
        string clip = "_" + resource + "_Clip_";
        return leaf.StartsWith(clip, StringComparison.OrdinalIgnoreCase) && leaf.EndsWith(".asset", StringComparison.OrdinalIgnoreCase)
            && leaf.Length > clip.Length + ".asset".Length;
    }

    /// <summary>
    /// The folder for a name's baked outputs snapshotted ON REQUEST before a sweep (Ship Status' Delete selected, 2026-09-30):
    /// the delete guard's own shape, so the Backup window lists and ages it with the guard's, and a suffix that says it
    /// holds a name's outputs, not one asset.
    /// </summary>
    public static string OutputsSnapshotFolderName(string stamp, string resourceName) => DeletedPrefix + stamp + "_" + SafeSegment(resourceName) + "_outputs";

    /// <summary>
    /// A manifest's one source line: <c>SRC&lt;tab&gt;rel&lt;tab&gt;original&lt;tab&gt;files&lt;tab&gt;bytes</c>, separators
    /// as `/`. Every snapshot writer (the window, the delete guard, the outputs snapshot) builds its lines here and the
    /// window's restore reads them with <see cref="TryParseManifestLine"/>: one format, pinned by one test. A path with a
    /// tab in it cannot be carried and is refused.
    /// </summary>
    public static string ManifestLine(string rel, string original, int files, long bytes)
    {
        if (rel == null || original == null) throw new ArgumentNullException(rel == null ? nameof(rel) : nameof(original));
        if (rel.IndexOf('\t') >= 0 || original.IndexOf('\t') >= 0) throw new ArgumentException("a manifest path cannot contain a tab");
        return $"SRC\t{rel.Replace('\\', '/')}\t{original.Replace('\\', '/')}\t{files}\t{bytes}";
    }

    /// <summary>
    /// The content key a snapshot records per file: <c>&lt;length&gt;|&lt;sha1 hex&gt;</c> of the bytes as streamed. Two
    /// files with the same key hold the same bytes; a file that can't be read has none (null). This is what "unchanged"
    /// means to the dedup (review of PR #105, round 6): no rule over sizes and last-write times survives a tool that
    /// writes new bytes under a preserved timestamp, so the bytes are what is recorded and compared. Measured on Unity's
    /// Mono: 237 MB/s per core, 1.4 GB/s over 8 — the 3 GB live tree in about 2 s warm, 5 s cold.
    /// </summary>
    public static string ContentKey(string path)
    {
        try
        {
            using (var s = System.IO.File.OpenRead(path))
            using (var sha = System.Security.Cryptography.SHA1.Create())
            {
                long len = 0; var buf = new byte[64 * 1024]; int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { sha.TransformBlock(buf, 0, n, null, 0); len += n; }
                sha.TransformFinalBlock(buf, 0, 0);
                return len + "|" + BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
            }
        }
        catch { return null; }
    }

    /// <summary>One line of a snapshot's content index (haf_hashes.txt): <c>H&lt;tab&gt;rel&lt;tab&gt;key</c>, separators as `/`.</summary>
    public static string HashLine(string rel, string key)
    {
        if (rel == null || key == null) throw new ArgumentNullException(rel == null ? nameof(rel) : nameof(key));
        if (rel.IndexOf('\t') >= 0 || key.IndexOf('\t') >= 0) throw new ArgumentException("an index path cannot contain a tab");
        return "H\t" + rel.Replace('\\', '/') + "\t" + key;
    }

    /// <summary>The reader of <see cref="HashLine"/>: false for a comment, a blank, or a line that is not one.</summary>
    public static bool TryParseHashLine(string line, out string rel, out string key)
    {
        rel = key = null;
        if (line == null || !line.StartsWith("H\t", StringComparison.Ordinal)) return false;
        var p = line.Split('\t');
        if (p.Length != 3 || p[1].Length == 0 || p[2].Length == 0) return false;
        rel = p[1]; key = p[2];
        return true;
    }

    /// <summary>Are two files byte-for-byte the same? Streams them; a file that can't be read is not the same as anything.</summary>
    public static bool SameBytes(string a, string b)
    {
        try
        {
            var fa = new System.IO.FileInfo(a); var fb = new System.IO.FileInfo(b);
            if (fa.Length != fb.Length) return false;
            using (var sa = fa.OpenRead()) using (var sb = fb.OpenRead())
            {
                var ba = new byte[64 * 1024]; var bb = new byte[64 * 1024];
                for (;;)
                {
                    int na = Fill(sa, ba), nb = Fill(sb, bb);
                    if (na != nb) return false;
                    if (na == 0) return true;
                    for (int i = 0; i < na; i++) if (ba[i] != bb[i]) return false;
                }
            }
        }
        catch { return false; }
    }

    static int Fill(System.IO.Stream s, byte[] buf)
    {
        int total = 0;
        while (total < buf.Length) { int n = s.Read(buf, total, buf.Length - total); if (n <= 0) break; total += n; }
        return total;
    }

    /// <summary>
    /// The registry files a snapshot MUST hold, BYTE FOR BYTE: every pack.json under a "pack" group's roots (the SOURCE,
    /// Assets/Pack) and under a "config" group's haf_packs root (the deployed copy), each at
    /// <c>&lt;snapshot&gt;/&lt;group&gt;/&lt;root leaf&gt;/&lt;relative path&gt;</c> and compared with the live file it was
    /// taken from (review of PR #105 by ChatGPT: an existence check called a linked OLD version "verified"). Null when every
    /// one is present and identical; else the message the backup is marked NOT ok with - also when the walk itself fails,
    /// never "clean" for want of an answer. Pure file IO: it runs on the auto-version's worker thread.
    /// </summary>
    public static string VerifyRegistryCopies(string snapshotDir, IEnumerable<KeyValuePair<string, IEnumerable<string>>> groups, out int sourcePacks, out int deployedPacks)
    {
        sourcePacks = deployedPacks = 0;
        try
        {
            var missing = new List<string>(); var differ = new List<string>();
            foreach (var g in groups)
                foreach (var root in g.Value)
                {
                    string leaf = System.IO.Path.GetFileName(root.TrimEnd('/', '\\'));
                    bool source = g.Key == "pack", deployed = g.Key == "config" && leaf == "haf_packs";
                    if (!(source || deployed) || !System.IO.Directory.Exists(root)) continue;
                    foreach (var p in System.IO.Directory.GetFiles(root, "pack.json", System.IO.SearchOption.AllDirectories))
                    {
                        string rel = p.Substring(root.Length).TrimStart('/', '\\');   // <mod>/pack.json
                        string shown = (source ? "Assets/Pack/" : "haf_packs/") + rel.Replace('\\', '/');
                        if (source) sourcePacks++; else deployedPacks++;
                        string copy = System.IO.Path.Combine(snapshotDir, g.Key, leaf, rel);
                        if (!System.IO.File.Exists(copy)) missing.Add(shown);
                        else if (!SameBytes(copy, p)) differ.Add(shown);
                    }
                }
            if (missing.Count == 0 && differ.Count == 0) return null;
            return "⚠ CRITICAL: this backup "
                 + (missing.Count > 0 ? "is MISSING the model registry file(s): " + string.Join(", ", missing) : "")
                 + (missing.Count > 0 && differ.Count > 0 ? "; and it " : "")
                 + (differ.Count > 0 ? "holds a DIFFERENT version of " + string.Join(", ", differ) + " than the live file" : "")
                 + " — it CANNOT fully recover a removed model. Do not trust it; back up again.";
        }
        catch (Exception e) { return $"⚠ CRITICAL: the registry in this backup could NOT be verified ({e.Message}) — do not trust it; back up again."; }
    }

    /// <summary>The reader of <see cref="ManifestLine"/>: false for a comment, a blank, or a line too short; a file count that does not parse reads as 0.</summary>
    public static bool TryParseManifestLine(string line, out string rel, out string original, out int files)
    {
        rel = original = null; files = 0;
        if (line == null || !line.StartsWith("SRC\t", StringComparison.Ordinal)) return false;
        var p = line.Split('\t');
        if (p.Length < 4) return false;
        rel = p[1]; original = p[2]; files = int.TryParse(p[3], out var n) ? n : 0;
        return true;
    }

    /// <summary>
    /// Is <paramref name="name"/> usable in a file path AS IT IS — one segment, never a parent, never empty (sixth
    /// round)? The Factory's Remove passed the registry's raw name to the output copy, which uses it in the source
    /// AND the destination path: `..\..\target` resolved the copy's destination outside the backup root and could
    /// overwrite a file there. Sanitising the snapshot's folder name protected nothing on that path; the name itself
    /// must be plain, or nothing is done by it.
    /// </summary>
    public static bool IsPlainName(string name) => !string.IsNullOrEmpty(name) && SafeSegment(name) == name;

    /// <summary>
    /// THE DELETE-GUARD PRUNE (2026-08-23, pure since 2026-10-31): a <c>_deleted_</c> folder (the guard's, and the outputs
    /// snapshot that shares its shape) is expired when it was created <paramref name="keepDays"/> or more days before
    /// <paramref name="now"/>; 0 keeps forever; nothing else is ever expired, whatever its age. AGE, not count: a burst of
    /// thirty deletions in one afternoon must not evict the single guard from yesterday somebody needs. The daily worker
    /// applies this with a keepDays read on the MAIN thread - the read on the worker is why the prune never ran once in
    /// two months (the 2026-10-31 review).
    /// </summary>
    public static bool GuardIsExpired(string folderName, DateTime created, int keepDays, DateTime now)
    {
        if (keepDays <= 0 || string.IsNullOrEmpty(folderName) || !folderName.StartsWith(DeletedPrefix, StringComparison.Ordinal)) return false;
        return created <= now.AddDays(-keepDays);
    }

    /// <summary>
    /// A folder under <paramref name="root"/> RESERVED for this caller alone (fifth and sixth rounds): the stamp is to
    /// the second and safe names collide ("a/b", "a_b"), so two removes could share one folder — and the cleanup after
    /// the second, refused, one deleted the first one's undo. "Exists, then create" was not enough either: two editors
    /// could both find the same name free. <paramref name="reserve"/> is the caller's ATOMIC create-if-absent
    /// (CheckedReplace.TryReserveFolder): true = that path is now the caller's. The first candidate won is returned:
    /// the plain name, then -2, -3, … Pure: the I/O is the callback's.
    /// </summary>
    public static string ReserveFolder(string root, string folderName, Func<string, bool> reserve)
    {
        string candidate = System.IO.Path.Combine(root, folderName);
        for (int n = 2; !reserve(candidate); n++)
        {
            if (n > 1000) throw new System.IO.IOException($"could not reserve a folder named '{folderName}' under '{root}' in 1000 attempts");
            candidate = System.IO.Path.Combine(root, folderName + "-" + n);
        }
        return candidate;
    }

    /// <summary>
    /// A file in a remove snapshot that is the snapshot's OWN bookkeeping, never a baked output to copy back (fifth
    /// round: the attempt marker was copied into Assets/Resources by a restore).
    /// </summary>
    public static bool IsSnapshotMetadata(string fileName) =>
        string.Equals(fileName, "entry.json", StringComparison.OrdinalIgnoreCase)
     || string.Equals(fileName, "manifest.txt", StringComparison.OrdinalIgnoreCase)
     || string.Equals(fileName, AttemptedMarker, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// <paramref name="name"/> as a single path segment: separators and the characters no file system accepts become
    /// `_`; leading and trailing dots and spaces go (Windows drops them, and `..` is a parent); empty becomes `_`.
    /// </summary>
    public static string SafeSegment(string name)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in name ?? "")
            sb.Append(c == '/' || c == '\\' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|' || c < ' ' ? '_' : c);
        string s = sb.ToString().Trim(' ', '.');
        return s.Length == 0 ? "_" : s;
    }

    /// <summary>
    /// May <paramref name="dir"/> be deleted as a remove snapshot of <paramref name="root"/>? Only when, RESOLVED (so
    /// `..` and separators in either have been applied), it is a direct child of the root and its name carries the
    /// snapshot prefix. Anything else — the root itself, a parent, a sibling, a grandchild — is not this Factory's to delete.
    /// </summary>
    public static bool IsRemovedSnapshotInside(string root, string dir)
    {
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(dir)) return false;
        string fullRoot, fullDir;
        try { fullRoot = Full(root); fullDir = Full(dir); } catch { return false; }
        string parent = System.IO.Path.GetDirectoryName(fullDir);
        if (parent == null) return false;
        return string.Equals(Trim(parent), fullRoot, StringComparison.OrdinalIgnoreCase)
            && System.IO.Path.GetFileName(fullDir).StartsWith(RemovedPrefix, StringComparison.Ordinal);
    }

    static string Full(string p) => Trim(System.IO.Path.GetFullPath(p));
    static string Trim(string p) => p.TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
}

/// <summary>Bake-pipeline decisions (UniversalBaker calls these; BakerRulesTests locks them).</summary>
public static class BakerRules
{
    // A SOLID ATLAS ON REQUEST (2026-12-06, the Mk I heavy tank: "could you make this a checkbox?"). The atlas keeps its
    // alpha when more than 1% of a source albedo's sampled texels are under 250 - right for a leaf card or a glass, whose
    // alpha the game draws as coverage. But an albedo can carry alpha the model never meant as transparency: the Mk I's
    // track is glTF alphaMode MASK at cutoff 0.3 and every texel the track samples sits at 0.33-0.73, so it is solid in the
    // source and was drawn 45% see-through in the game. The registry's opaqueAlbedo (the Factory's "Solid atlas (ignore
    // texture alpha)") makes the atlas opaque whatever the sources carry.
    /// <summary>Does the atlas keep the sources' alpha? `transparent` of `seen` sampled texels are under 250.</summary>
    public static bool KeepsAlpha(bool opaqueAlbedo, int transparent, int seen) => !opaqueAlbedo && transparent > seen / 100;

    // AMBIENT OCCLUSION BAKED INTO THE ALBEDO (2026-12-07, the Mk I heavy tank: "the web version looks to have more contrast" -
    // Sketchfab renders its glTF occlusion map, the game takes the albedo alone, and the grooves between the track's links went
    // flat). The Factory's "Bake ambient occlusion" multiplies each material's occlusion (the glTF map's RED channel) into its
    // albedo before packing: colour x (1 - s + s x ao).
    /// <summary>The glTF material index of an extracted albedo's key: glbconv names a material "mat&lt;index&gt;_&lt;name&gt;"
    /// (its MTL newmtl and the albedo file); -1 for any other key.</summary>
    public static int MaterialIndexOfKey(string key)
    {
        if (string.IsNullOrEmpty(key)) return -1;
        var m = System.Text.RegularExpressions.Regex.Match(key, @"^mat(\d+)_");
        return m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int i) ? i : -1;
    }

    /// <summary>One colour channel with the occlusion multiplied in: c x (1 - s + s x ao/255), rounded, s clamped to 0..1.</summary>
    public static byte Occlude(byte channel, byte ao, float strength)
    {
        double s = Clamp01(strength);
        int v = (int)Math.Round(channel * (1.0 - s + s * (ao / 255.0)), MidpointRounding.AwayFromZero);
        return (byte)(v < 0 ? 0 : v > 255 ? 255 : v);
    }

    static double Clamp01(float x) => x < 0f ? 0.0 : x > 1f ? 1.0 : x;
    static byte Byte(double v) { int i = (int)Math.Round(v, MidpointRounding.AwayFromZero); return (byte)(i < 0 ? 0 : i > 255 ? 255 : i); }

    // RELIEF (2026-12-07, "make it look more like" Sketchfab): the tangent-space normal map lit from the upper front - the edge
    // of a rivet or a plate facing the light brightens, the one facing away darkens - and a flat normal is left as it is.
    static readonly double ReliefLx = 0.35 / Math.Sqrt(0.35 * 0.35 + 0.45 * 0.45 + 0.82 * 0.82), ReliefLy = 0.45 / Math.Sqrt(0.35 * 0.35 + 0.45 * 0.45 + 0.82 * 0.82), ReliefLz = 0.82 / Math.Sqrt(0.35 * 0.35 + 0.45 * 0.45 + 0.82 * 0.82);
    /// <summary>The relief factor of one normal-map texel (bytes as stored: x, y, z mapped from -1..1; glTF's +Y up), with the map's
    /// scale on x and y: 1 + s x 0.6 x (n.L - flat.L), L the upper-front light, clamped n.L &gt;= 0. A flat normal gives 1.</summary>
    public static double ReliefFactor(byte nr, byte ng, byte nb, float normalScale, float strength)
    {
        double x = (nr / 255.0 * 2 - 1) * normalScale, y = (ng / 255.0 * 2 - 1) * normalScale, z = nb / 255.0 * 2 - 1;
        double len = Math.Sqrt(x * x + y * y + z * z);
        double ndl = len > 1e-9 ? Math.Max(0.0, (x * ReliefLx + y * ReliefLy + z * ReliefLz) / len) : ReliefLz;
        return 1.0 + Clamp01(strength) * 0.6 * (ndl - ReliefLz);
    }

    /// <summary>One colour channel times a factor, rounded and clamped.</summary>
    public static byte Scale(byte channel, double factor) => Byte(channel * factor);

    // METAL SHEEN: where the metallic-roughness map says shiny metal (metallic x (1 - roughness), glTF's B and G), the colour is
    // pulled toward a light silver grey - the environment reflection a viewer draws on bare steel and the game's flat albedo loses.
    /// <summary>One colour channel with the sheen blended in: c x (1 - k) + k x 217, k = 0.35 x s x metallic x (1 - roughness).</summary>
    public static byte Sheen(byte channel, byte metallic, byte roughness, float strength)
    {
        double k = 0.35 * Clamp01(strength) * (metallic / 255.0) * (1.0 - roughness / 255.0);
        return Byte(channel * (1.0 - k) + k * 217.0);
    }

    // THE GAPS OF A PACKED ATLAS ARE OPAQUE (2026-11-28, the SchnellBoat in game: "the forward deck seemed to look as if it
    // is made from water"). PackTextures leaves the space between cells at alpha 0; with one transparent source (a glass
    // at alpha 0.46) the atlas keeps its alpha, and those gaps stayed transparent - 43.7% of that boat's 1024 atlas. At full
    // size only 0.5% of its vertices sample them, but every mip level blurs a small cell into the gaps around it: from mip 2
    // on, 61-66% of its vertices read alpha below 200 and the game drew most of the ship see-through (the tiled deck,
    // squeezed 5 x 5 into its cell, the most). A texel that belongs to no cell is no material's pixel: it is made opaque,
    // so only a material's own transparency (the glass, a cutout leaf) reaches the game.
    /// <summary>Per texel (rows bottom-up, as GetPixels32 and PackTextures' rects count them): inside some packed cell.
    /// `rects` are normalized (x, y, width, height); a cell covers every texel whose centre lies in it.</summary>
    public static bool[] InsideCells(int width, int height, IList<double[]> rects)
    {
        var inside = new bool[width * height];
        foreach (var r in rects ?? new double[0][])
        {
            if (r == null || r.Length < 4) continue;
            int x0 = Math.Max(0, (int)Math.Ceiling(r[0] * width - 0.5)), x1 = Math.Min(width - 1, (int)Math.Floor((r[0] + r[2]) * width - 0.5));
            int y0 = Math.Max(0, (int)Math.Ceiling(r[1] * height - 0.5)), y1 = Math.Min(height - 1, (int)Math.Floor((r[1] + r[3]) * height - 0.5));
            for (int y = y0; y <= y1; y++) for (int x = x0; x <= x1; x++) inside[y * width + x] = true;
        }
        return inside;
    }

    // THE REGISTRY WRITE INSIDE THE BAKE (review 2026-09-27, landed 2026-10-31): what UniversalBaker.Transact does with
    // the outcome of the caller's registry save. Refused = nothing was written: the previous outputs go back. Unknown =
    // the save could not be settled and the source MAY hold it (ModelRegistry.Save's Unresolved replace): rolling the
    // outputs back could strand an entry that names them, so they stay, and the bake reports itself unsettled.
    public enum CommitVerdict { Committed, RolledBack, Unsettled }
    public static CommitVerdict AfterCommit(RegistryRules.SaveOutcome outcome) =>
        outcome == RegistryRules.SaveOutcome.Saved ? CommitVerdict.Committed
        : outcome == RegistryRules.SaveOutcome.Unknown ? CommitVerdict.Unsettled
        : CommitVerdict.RolledBack;
    public static string CommitError(CommitVerdict verdict) =>
        verdict == CommitVerdict.RolledBack ? "the REGISTRY SAVE FAILED (see Console), so the bake was rolled back and the previous model is untouched"
        : verdict == CommitVerdict.Unsettled ? "the REGISTRY SAVE COULD NOT BE SETTLED (see Console): the new assets are kept because the entry may already name them - inspect the registry source, reload, then re-bake"
        : null;

    /// <summary>A named rig fallback can be reused only with reuse requested and the same settings, source and tool.
    /// A forced rebuild or a changed source must ask the C# port again: its earlier unsupported shape may be gone.</summary>
    public static bool CanReuseRigFallback(bool reuse, bool fbxExists, bool keyMatches, bool toolChanged, bool sourceChanged)
        => reuse && fbxExists && keyMatches && !toolChanged && !sourceChanged;

    // Process facts kept separately from the successful-write verdict: SystemExit(1), a Python exception and a
    // timeout all fail to write, but only the first can agree with the port's intentional script exit.
    public sealed class DeployBlenderRun
    {
        public bool Completed, Written;
        public int ExitCode = -1;
        public string Stdout = "", Stderr = "", Error = "";
    }

    public static bool DeployScriptExitMatches(IEnumerable<string> portLog, DeployBlenderRun run, bool outputExists, out string error)
    {
        error = null;
        if (!run.Completed) { error = "Blender did not complete: " + run.Error; return false; }
        if (run.ExitCode != 1) { error = "Blender exited " + run.ExitCode + ", expected the script's SystemExit(1)"; return false; }
        if (run.Written || outputExists) { error = "Blender wrote a file after the port stopped"; return false; }
        if ((run.Stdout + "\n" + run.Stderr).Contains("Traceback (most recent call last):"))
        { error = "Blender raised a Python exception instead of the script's own exit"; return false; }
        string[] expected = portLog.Where(l => l.StartsWith("DEPLOY", StringComparison.Ordinal)).ToArray();
        string[] actual = run.Stdout.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith("DEPLOY", StringComparison.Ordinal)).ToArray();
        if (expected.Length == 0 || !expected.Last().StartsWith("DEPLOY ERROR:", StringComparison.Ordinal))
        { error = "the port's script exit has no final DEPLOY ERROR diagnostic"; return false; }
        if (actual.Length == 0 || actual.Last() != expected.Last() ||
            !actual.Where(l => l.StartsWith("DEPLOY ERROR:", StringComparison.Ordinal)).SequenceEqual(expected.Where(l => l.StartsWith("DEPLOY ERROR:", StringComparison.Ordinal))))
        { error = "Blender did not report the port's script-exit diagnostic: " + expected.Last(); return false; }
        return true;
    }

    public enum ExtractionAction
    {
        UseExisting = 0,    // extraction on disk matches the current source — skip hygiene and glbconv
        ReExtract = 1,      // stale or missing — delete every derived artifact, run glbconv, restamp
        KeepProtected = 2,  // stale/unstamped BUT keepTexture is on and files exist — keep them, warn (hand-edit protection)
    }

    // The extraction-freshness decision for the animated path's glbconv step (review finding 2, 2026-09-07).
    // `extractedExists` = EITHER extraction shape is on disk (the multi-material MTL or the single
    // `<name>_albedo.png`) — the historic bug was requiring the MTL specifically, which a 1-material source
    // never has, making it permanently "stale": re-extracted every bake, hand-edits deleted, checkbox dead.
    // `stampMatches` = the `.src` stamp exists and equals the current source path + mtime.
    /// <summary>
    /// The head of every headless Blender run: background mode and a script that FAILS THE PROCESS when it throws.
    /// Measured on Blender 5.1 (2026-09-30): a script that raises exits 0 - so every `ExitCode != 0` check in the
    /// editor was dead for a crashed script, and a crash after a partial output (rig_anim writes its role clips
    /// LAST) looked exactly like a finished bake; with `--python-exit-code 1` placed BEFORE `--python` it exits 1,
    /// and placed after it exits 0 again, because Blender applies its arguments in order. The caller appends its
    /// `-- args`; a .blend to open goes in front of this.
    /// </summary>
    public static string BlenderScript(string scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath)) throw new ArgumentException("a Blender run needs a script path");
        if (scriptPath.IndexOf('"') >= 0) throw new ArgumentException("a script path cannot contain a quote");
        return $"--background --python-exit-code 1 --python \"{scriptPath}\"";
    }

    /// The deploy conversion's recoil field, "start..end" per window with an optional "/N" speed step, several
    /// windows comma-separated ("443..530,305..441/2"), as deploy_convert.py takes them: CSV starts and CSV ends (the
    /// step rides on the end, "441/2"). An empty field is no recoil (both empty, true). False with the Factory's own
    /// error text for a malformed or reversed window. Pure (2026-10-13: lifted out of EnsureDeployConverted so the
    /// Bake Tests' deploy row builds the SAME argv the Factory hands both the port and the script).
    public static bool DeployRecoilRanges(string recoil, out string starts, out string ends, out string error)
    {
        starts = ""; ends = ""; error = null;
        string field = (recoil ?? "").Trim();
        if (field.Length == 0) return true;
        var ss = new List<string>(); var es = new List<string>();
        foreach (string seg in field.Split(','))
        {
            var m = System.Text.RegularExpressions.Regex.Match(seg.Trim(), @"^(\d+)\s*\.\.\s*(\d+)(?:\s*/\s*(\d+))?$");
            if (!m.Success) { error = "deploy conversion: recoil range must look like 440..510 (or several with speed: 443..530,305..441/2), got '" + seg.Trim() + "'."; return false; }
            if (int.Parse(m.Groups[1].Value) >= int.Parse(m.Groups[2].Value))
            { error = $"deploy conversion: recoil range start must be BEFORE end — got {seg.Trim()} (reversed). Each window runs forward in source frames."; return false; }
            ss.Add(m.Groups[1].Value);
            es.Add(m.Groups[2].Value + (m.Groups[3].Success ? "/" + m.Groups[3].Value : ""));
        }
        starts = string.Join(",", ss); ends = string.Join(",", es);
        return true;
    }

    /// <summary>The state-driven roles: the folder rig_anim exports each to, and the clip collection the bake mints for it.</summary>
    public static readonly string[][] Roles =
    {
        new[] { "move", "_ClipsMove" }, new[] { "after", "_ClipsAfter" }, new[] { "attack", "_ClipsAttack" }, new[] { "combat", "_ClipsCombat" },
        new[] { "premove", "_ClipsPreMove" }, new[] { "idle", "_ClipsIdle" }, new[] { "idlealt", "_ClipsIdleAlt" }, new[] { "idlealt2", "_ClipsIdleAlt2" },
    };

    /// <summary>
    /// The FBX intermediates of the roles a recipe NO LONGER wants (review of PR #107): a role dropped from the recipe -
    /// or the whole state-driven mode - left its <c>anim_&lt;role&gt;/&lt;name&gt;_anim.fbx</c> under FactorySource,
    /// referenced by nothing. Measured 2026-09-30: six such files (5.1 MB) on the project. ONLY the FBX: the role's
    /// <c>_Clips&lt;Role&gt;</c> collection under Resources is still referenced by the registry entry ON DISK until the
    /// bake's save succeeds, is not in the rollback whitelist, and Resources is no delete-guard root - sweeping it before
    /// the save turned a failed bake's "the old clip still plays" into "clip missing" (third review; and no stale
    /// collection was measured). Relative asset paths; the caller deletes what exists.
    /// </summary>
    public static IEnumerable<string> StaleRoleFbx(string resDir, string name, IEnumerable<string> wantedRoles)
    {
        var wanted = new HashSet<string>(wantedRoles ?? new string[0], StringComparer.OrdinalIgnoreCase);
        foreach (var r in Roles)
            if (!wanted.Contains(r[0])) yield return resDir + "/anim_" + r[0] + "/" + name + "_anim.fbx";
    }

    public static ExtractionAction DecideExtraction(bool extractedExists, bool stampMatches, bool keepTexture)
    {
        if (extractedExists && stampMatches) return ExtractionAction.UseExisting;
        if (keepTexture && extractedExists) return ExtractionAction.KeepProtected;
        return ExtractionAction.ReExtract;   // keepTexture cannot protect files that do not exist
    }

    // TILED MATERIALS (2026-09-17, the Teutonic's decks, hull skin, funnels and masts): a SketchUp-style material
    // repeats a small texture 13 to 1,000 times across a part, relying on texture wrap. An atlas cell cannot wrap,
    // and the fold-into-[0,1) that serves islands parked in one tile smears every triangle that spans several — the
    // deck grain read as a dense hatch. An axis counts as TILED when the material's UV span on it exceeds
    // `TiledSpan` tiles; the cell image was then the texture repeated `repeats` times along that axis (as many as
    // the authored span asks for, capped so each repeat keeps `minRepeatPx` of the texture's own pixels), and the
    // UVs map the part's whole span linearly across the cell — continuous, correctly oriented grain at a coarser
    // repeat ("believable from a distance"). An axis that is not tiled keeps the fold exactly as before.
    // Since 2026-12-29 the whole repeats are what a run TOO LONG for the picture gets (more tiles than the cap);
    // a shorter run's cell holds the range of the picture the run covers (AtlasTileRules.Window).
    public const double TiledSpan = 1.5;

    public static int TileRepeats(double span, int texPixels, int minRepeatPx)
    {
        if (!(span > TiledSpan)) return 1;
        int cap = Math.Max(1, texPixels / Math.Max(1, minRepeatPx));
        return Math.Max(1, Math.Min((int)Math.Round(span), cap));
    }

    // SPAN OUTLIERS (2026-11-22, the F100's wings, fin and tailplanes): a converted model (VRML -> Sketchfab) paints
    // each wing with one texture inside U 0..1, but the thin leading/trailing-edge strips carry a broken projection
    // whose U runs to +-150 within a single triangle. Measured min-to-max, those few strips made the wing a 308-tile
    // TILED material: the whole span mapped across the cell, so the camo inside 0..1 got 1/308 of it — one pale stripe
    // of the texture, stretched over the wing. A tiled material has an even texel density (that is what tiling is);
    // a broken strip stretches the texture hundreds of times harder than its material's median (the F100's strips
    // are >= 54x, every other triangle <= 1x). A triangle is left out of the span on an axis when its stretch exceeds
    // `SpanOutlierStretch` x the material's (lower, per-triangle) median stretch — but only while the left-out
    // triangles together hold at most `SpanOutlierAreaShare` of the material's surface area (the F100's strips:
    // 0.25 .. 6.35%). Past that the "outliers" are a real part of the material, not broken strips: dense small
    // triangles at a low density (rivets) outvoting the large faces that carry the real tiling, or a median sitting
    // at float noise because most triangles carry no texture motion on the axis (the Steam Frigate's and Bremen's
    // planks: ~40% of the area) — every triangle counts then, as before the rule. So it does for a median of 0 or a
    // non-finite one. When the axis ends up untiled the strips keep the fold (they smear, as they did in the source
    // viewer); on an axis that stays tiled they clamp to the cell's edge (TileSpan.Cell). The point-UV test reads the
    // UNFILTERED span (a jittered colour-picker majority must never drop the faces that carry a real texture).
    // Stretch = UV units per model unit, the largest over a triangle's three edges.
    public const double SpanOutlierStretch = 50.0;
    public const double SpanOutlierAreaShare = 0.15;

    public static double EdgeStretch(double duv, double length)
    {
        duv = Math.Abs(duv);
        if (double.IsNaN(duv) || double.IsNaN(length)) return double.PositiveInfinity;
        if (duv == 0.0) return 0.0;
        return length > 0.0 ? duv / length : double.PositiveInfinity;   // a zero-length edge carrying UV motion is the worst stretch
    }

    public static bool[] SpanCounts(IReadOnlyList<double> stretch, IReadOnlyList<double> area)
    {
        int n = stretch?.Count ?? 0;
        var counts = new bool[n];
        for (int i = 0; i < n; i++) counts[i] = true;
        if (n == 0 || area == null || area.Count != n) return counts;
        var sorted = new double[n];
        for (int i = 0; i < n; i++) sorted[i] = double.IsNaN(stretch[i]) ? double.PositiveInfinity : stretch[i];
        Array.Sort(sorted);
        double median = sorted[(n - 1) / 2];   // the lower median: an even split between sane and broken keeps the sane one
        if (!(median > 0.0) || double.IsInfinity(median)) return counts;
        double limit = median * SpanOutlierStretch, total = 0.0, left = 0.0;
        var cand = new bool[n];
        for (int i = 0; i < n; i++)
        {
            double a = area[i] > 0.0 && !double.IsInfinity(area[i]) ? area[i] : 0.0;
            total += a;
            cand[i] = !(stretch[i] <= limit);   // a NaN stretch is past the limit
            if (cand[i]) left += a;
        }
        if (!(total > 0.0) || left > total * SpanOutlierAreaShare) return counts;   // no area to judge by, or too much of the part
        for (int i = 0; i < n; i++) counts[i] = !cand[i];
        return counts;
    }

    // POINT-UV MATERIALS (2026-09-19, the Romanic's deck): a ripped model often paints a part with a textured
    // material whose every face carries the SAME single UV — the texture is used as a colour picker, one texel.
    // Packed as a texture, that point lands on one edge of its atlas cell (the fold maps v = 1 to 0), where the
    // bilinear tap blends the neighbouring cell in and every coarser mip averages the whole image: a tan plank
    // texel read as the image's dark-brown mean (0.61, 0.52, 0.36 for a 0.77, 0.68, 0.52 texel) while the web
    // preview, sampling the wrapped texture at the point, showed the tan. Such a material IS a flat colour — the
    // texel at its point — and packs as an 8 px swatch pinned to its cell centre like any factor-only material.
    // The test is the material's whole UV span fitting inside ONE texel of its own texture on both axes.
    public static bool PointUv(double spanU, double spanV, int texW, int texH)
    {
        if (double.IsNaN(spanU) || double.IsNaN(spanV) || double.IsInfinity(spanU) || double.IsInfinity(spanV)) return false;
        if (spanU < 0 || spanV < 0 || texW < 1 || texH < 1) return false;
        return spanU * texW <= 1.0 && spanV * texH <= 1.0;
    }
    // THE PLACEMENT RULE — one definition, both bake paths (2026-09-20; user: "switching between static and
    // animated should give the same result in both facing and offset"). Given the model's box AFTER the bake's
    // rotation, this is where the model has to move: its footprint centred on the origin, its lowest point on the
    // ground. UniversalBaker applies it to the static mesh; rig_anim.py applies the identical arithmetic to the
    // rigged mesh and its bone rests (its "PLACEMENT" block) — the two were written apart and drifted apart, which
    // is exactly the failure this file exists to catch: an off-centre animated bake looks perfectly fine until you
    // bake the same model the other way and it jumps (the steam frigate, 0.97 x 1.84 game units at size 5).
    // SELF-CORRECTING by construction: feed it the box of an already-placed model and every result is 0.
    public static void Placement(double minX, double maxX, double minY, double maxY, double minZ,
                                 out double sway, out double fore, out double raise)
    {
        sway = -(minX + maxX) / 2.0;   // x: sway, centred
        fore = -(minY + maxY) / 2.0;   // y: fore/aft, centred
        raise = -minZ;                 // z: keel/tyre contact to the ground
    }

    // ---- DISTRICT bake outputs (2026-09-21 review) -------------------------------------------------------------
    // The district path writes these four assets into Assets/Resources and, like the unit paths, DELETES them before
    // its fallible steps (DistrictBaker.BakeFxMesh deletes _DistrictMesh and _FxMesh up front, so CreateAsset cannot
    // keep a stale serialized ref). Nothing restored them: a district re-bake that threw left the previous building
    // gone while haf_districts.json still pointed at its guids.
    //
    // They are deliberately NOT added to UniversalBaker.OutputSuffixes, even though that array is described as "the
    // rollback whitelist". It also drives SweepAllOutputs, which DELETES, and which the UNIT bake paths and the
    // Factory's Remove both call — and a unit and a district may legitimately share a resourceName. The sweep
    // already warns about exactly that layering. Folding these in would make baking or removing a unit destroy a
    // same-named district's assets: a worse bug than the one being fixed.
    //
    // CityMapSelector_<name> is also the reason this is a list of BASENAMES rather than suffixes: it is a PREFIX,
    // which a `name + suffix` array cannot express at all.
    public static readonly string[] DistrictOutputSuffixes = { "_DistrictMesh.asset", "_FxMesh.asset", "_Element.asset" };

    /// <summary>Every file a district bake of `name` writes under Assets/Resources, as basenames (no directory).</summary>
    // An empty/whitespace name returns NOTHING rather than the bare suffixes: these basenames are fed to a delete
    // loop, and "" would turn "_FxMesh.asset" and "CityMapSelector_.asset" into real deletion targets.
    public static List<string> DistrictOutputBasenames(string name)
    {
        var outp = new List<string>();
        string n = (name ?? "").Trim();
        if (n.Length == 0) return outp;
        foreach (var s in DistrictOutputSuffixes) outp.Add(n + s);
        outp.Add("CityMapSelector_" + n + ".asset");
        return outp;
    }

    /// <summary>Everything ONE district bake can disturb: the unit outputs its base bake re-creates, plus its own.</summary>
    // THE SCOPE FIX (PR #77 review). A district bake is not only its four assets: step 1 runs the unit baker, which
    // sweeps and re-mints the SHARED outputs for the same resourceName — the atlases among them — and a district
    // entry references those by guid (atlasGuid / normalAtlasGuid / roughAtlasGuid). Backing up only the district's
    // own four therefore restored the previous BUILDING while leaving the registry's atlas guids dangling: the old
    // model back in place, untextured. The rollback set is the union, and the caller passes the unit suffixes in
    // rather than this kernel naming them, so there is exactly one declaration of that list (UniversalBaker's).
    public static List<string> DistrictBakeBasenames(string name, IEnumerable<string> unitSuffixes)
    {
        var outp = DistrictOutputBasenames(name);
        if (outp.Count == 0) return outp;   // blank name: nothing, as above
        string n = (name ?? "").Trim();
        var seen = new HashSet<string>(outp, StringComparer.OrdinalIgnoreCase);
        foreach (var s in unitSuffixes ?? new string[0])
        {
            if (string.IsNullOrEmpty(s)) continue;
            string bn = n + s;
            if (seen.Add(bn)) outp.Add(bn);   // de-duped: the two lists are disjoint today, and stay correct if not
        }
        return outp;
    }

}

/// <summary>Natural name ordering — "Object_2" before "Object_10" (Model Workshop part list; NaturalOrderTests).</summary>
public static class NaturalOrder
{
    // "Object_12" -> "Object_": the name with its trailing digits removed. Sort by this first (ordinal,
    // case-insensitive at the call site), then by the trailing number as a NUMBER, then by the full name.
    public static string Prefix(string s)
    {
        int i = s.Length; while (i > 0 && char.IsDigit(s[i - 1])) i--;
        return s.Substring(0, i);
    }

    // "Object_12" -> 12. No trailing digits — or a run too long for long.TryParse (>19 digits) — sorts as -1,
    // i.e. before every numbered sibling of the same prefix.
    public static long Number(string s)
    {
        int i = s.Length; while (i > 0 && char.IsDigit(s[i - 1])) i--;
        return i < s.Length && long.TryParse(s.Substring(i), out long n) ? n : -1;
    }
}

/// <summary>Vehicle Lab decisions over the Blender probe's stdout contract (VehicleLabWindow calls these; VehicleLabRulesTests locks them).</summary>
public static class VehicleLabRules
{
    /// <summary>The folder each recipe's source model lives in, as shown in the "Edit existing" list: the first folder below
    /// the part of the path all sources share (D:/3DModels/Bradley/FBX/x.fbx among D:/3DModels/... gives "Bradley", not
    /// "FBX"). A source directly in the shared folder, or the only source, gives its own folder's name; no source gives "".</summary>
    public static string[] SourceFolders(System.Collections.Generic.IReadOnlyList<string> srcFiles)
    {
        var dirs = new string[srcFiles.Count][];
        string[] common = null;
        for (int i = 0; i < srcFiles.Count; i++)
        {
            string f = (srcFiles[i] ?? "").Trim().Replace((char)92, '/');
            int cut = f.LastIndexOf('/');
            dirs[i] = cut <= 0 ? new string[0] : f.Substring(0, cut).Split(new[] { '/' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (dirs[i].Length == 0) continue;
            if (common == null) { common = dirs[i]; continue; }
            int n = 0;
            while (n < common.Length && n < dirs[i].Length && string.Equals(common[n], dirs[i][n], System.StringComparison.OrdinalIgnoreCase)) n++;
            if (n < common.Length) System.Array.Resize(ref common, n);
        }
        int shared = common == null ? 0 : common.Length;
        var o = new string[srcFiles.Count];
        for (int i = 0; i < o.Length; i++)
            o[i] = dirs[i].Length == 0 ? "" : dirs[i].Length > shared ? dirs[i][shared] : dirs[i][dirs[i].Length - 1];
        return o;
    }

    /// <summary>Does a reduce dial make its tier run at Generate? Judged on the value as the argument line SENDS it (one
    /// decimal, VehicleRigArgLine's F1): above 0.5 the tier reduces; below -0.5 it adds vertices, on a weld tier only - the
    /// four rope tiers (Rigging, Shroud, Railing, Chain) stop at 0 (2026-12-02, the ADD pass). A dial of 0.54 is sent as 0.5
    /// and skipped by both backends, so it is not active here either.</summary>
    public static bool ReduceDialActive(bool ropeTier, float pct)
    {
        double sent = SentReduceDial(pct);
        return sent > 0.5 || (sent < -0.5 && !ropeTier);
    }

    /// <summary>The Caterpillar dial's range in recipes and Generate arguments.</summary>
    internal static float CaterpillarReducePercent(float pct)
        => float.IsNaN(pct) || float.IsInfinity(pct) ? 0f : Math.Max(0f, Math.Min(95f, pct));

    // THE TREAD'S STATES, ONE RULE EACH (2026-12-26, review 9). The Lab window and the argument line each spelled these
    // conditions out for themselves; a one-character slip in the window's copy (`&&` for `||`, `<` for `>`) passed every
    // test, because only the argument line's copy was run. The conditions are these rules now, with tests of their own
    // (VehicleLabTreadRulesTests): TreadsStatic, TreadLinksSent and TreadPaceSent are asked by the window and the
    // argument line, RigidLinksRun by the argument line alone (the window reaches it through the two after it), the two
    // Caterpillar rules by the window alone. What no test runs is the
    // window's own CALL of a rule - two bools swapped at a call compile and pass - so those lines are held by reading.

    /// <summary>Are the tracks hull geometry for this Generate? The Static tracks box, or Spin switched off - the rig is told
    /// "static" either way (the argument line's 17th value).</summary>
    public static bool TreadsStatic(bool tracksStatic, bool spinEnabled) => tracksStatic || !spinEnabled;

    /// <summary>Do rigid links run? Tread type Rigid links (1) on tracks that move: the treadmode=links tag.</summary>
    public static bool RigidLinksRun(int treadMode, bool tracksStatic, bool spinEnabled)
        => treadMode == 1 && !TreadsStatic(tracksStatic, spinEnabled);

    /// <summary>Is "Links per track" sent (treadlinks=)? A count above 0, and only beside rigid links that run.</summary>
    public static bool TreadLinksSent(int treadMode, int treadLinkCount, bool tracksStatic, bool spinEnabled)
        => treadLinkCount > 0 && RigidLinksRun(treadMode, tracksStatic, spinEnabled);

    /// <summary>Is "Follow the wheels" sent (treadpace=wheels)? The box, and only beside rigid links that run.</summary>
    public static bool TreadPaceSent(int treadMode, bool treadFollowWheels, bool tracksStatic, bool spinEnabled)
        => treadFollowWheels && RigidLinksRun(treadMode, tracksStatic, spinEnabled);

    /// <summary>Does the Caterpillar dial do anything? Never on the fast path, which rebuilds no tread; on static tracks (a
    /// weld tier like any other) and on rigid links (the template link is cut); not on the conveyor.</summary>
    public static bool CaterpillarDialApplies(bool fastPath, bool tracksStatic, bool spinEnabled, int treadMode)
        => !fastPath && (TreadsStatic(tracksStatic, spinEnabled) || treadMode == 1);

    /// <summary>The Caterpillar dial as a TIER of the part list (its projected vertices, the Generate gate): the dial as it
    /// is sent, on static tracks alone - on rigid links the tread step's own count has it, and a tier would count it twice.</summary>
    public static float CaterpillarTierPercent(bool fastPath, bool tracksStatic, bool spinEnabled, float pct)
        => !fastPath && TreadsStatic(tracksStatic, spinEnabled) ? CaterpillarReducePercent(pct) : 0f;

    // Keep the parsed value a double, as in Generate: converting back to float can change the integer vertex target.
    static double SentReduceDial(float pct)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return double.TryParse(pct.ToString("0.#", inv), System.Globalization.NumberStyles.Float, inv, out double sent) ? sent : double.NaN;
    }

    /// <summary>Verify's projection of a role's probe vertices under its dial: fewer for a reduction; for a weld tier below zero
    /// AT MOST this many (the tier counts welded vertices, the probe raw ones, and the dial is a ceiling). The dial is read as
    /// the backends clamp it: -100..95, a rope tier 0..95.</summary>
    public static long ProjectedVerts(long verts, bool ropeTier, float pct)
    {
        double sent = SentReduceDial(pct);
        double dial = sent > 95.0 ? 95.0 : sent < (ropeTier ? 0.0 : -100.0) ? (ropeTier ? 0.0 : -100.0) : sent;
        return dial > 0.5 || (dial < -0.5 && !ropeTier) ? (long)(verts * (1.0 - dial / 100.0)) : verts;
    }

    // THE TREAD'S OWN COUNT (2026-12-07, user: "the verify step doesn't seem to correctly estimate" - Verify projected ~5,493
    // vertices for a Mk I that exported 79,444 quads). The tread step rebuilds the Caterpillar band after the dials: the conveyor
    // subdivides it for its wrap arcs, rigid links copy one link round the loop. Only a Generate knows that count, so Verify reads
    // the rig's own lines from the last one: per tread, the band's vertices going in and the tread's coming out.
    static readonly System.Text.RegularExpressions.Regex TreadSubdividedLine =
        new System.Text.RegularExpressions.Regex(@"VEHICLE tread '(.+?)' subdivided: (\d+) -> (\d+) verts");
    static readonly System.Text.RegularExpressions.Regex TreadInstancedLine =
        new System.Text.RegularExpressions.Regex(@"VEHICLE tread '(.+?)' RIGID LINKS instanced: .*?; (?:the band as modelled )?\d+ -> (\d+) verts");

    /// <summary>A Generate log's treads: the band's vertices into the tread step, the tread's out of it (a rigid-links tread's
    /// instanced band, else its subdivided one), summed over the treads, and the number rebuilt as rigid links.
    /// Null when the log has no tread step.</summary>
    public static (long inVerts, long outVerts, int treads, int rigidTreads)? TreadVertsOfLog(string log)
    {
        var inOf = new Dictionary<string, long>(); var outOf = new Dictionary<string, long>();
        var rigidTreads = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in (log ?? "").Split('\n'))
        {
            var m = TreadSubdividedLine.Match(line);
            if (m.Success && int.TryParse(m.Groups[2].Value, out int before) && int.TryParse(m.Groups[3].Value, out int after))
            {
                inOf[m.Groups[1].Value] = before;
                outOf[m.Groups[1].Value] = after;
                continue;
            }
            m = TreadInstancedLine.Match(line);
            if (m.Success && inOf.ContainsKey(m.Groups[1].Value) && int.TryParse(m.Groups[2].Value, out int instanced))
            {
                string name = m.Groups[1].Value;
                outOf[name] = instanced;
                rigidTreads.Add(name);
            }
        }
        if (inOf.Count == 0) return null;
        return (inOf.Values.Sum(), inOf.Keys.Sum(k => outOf[k]), inOf.Count, rigidTreads.Count);
    }

    /// <summary>The Blender backend with a dial below zero needs a vehicle_rig.py that has the ADD pass. A project keeps its own
    /// copy of the script (Tools/, found before the package's), and an older copy clamps a negative dial to 0 without a word.
    /// The source-skeleton fast path skips geometry work, so it needs no ADD pass even with saved negative dials.
    /// Null when the script is fine or cannot be read (a missing script is the run's own error).</summary>
    public static string AddPassScriptRefusal(string scriptPath, string scriptText, bool fastPath = false)
        => !fastPath && scriptText != null && !scriptText.Contains("def _add_vertices(")
            ? "A reduce dial is below zero (add vertices), but the Blender script at " + scriptPath + " is older than that feature and would ignore the dial. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with Secondaries parts on an active dial needs a vehicle_rig.py that reads the
    /// secondariesreduce= tag (2026-12-03). A project keeps its own copy of the script (Tools/, found before the package's),
    /// and an older copy ignores a tag it does not know: the parts would ship uncut without a word. The source-skeleton
    /// fast path reduces nothing. Null when the script is fine or cannot be read (a missing script is the run's own error).</summary>
    public static string SecondariesScriptRefusal(string scriptPath, string scriptText, bool fastPath = false)
        => !fastPath && scriptText != null && !scriptText.Contains("\"secondariesreduce\"")
            ? "Parts are marked Secondaries and their reduce dial is set, but the Blender script at " + scriptPath + " is older than that group and would leave them uncut. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with the Caterpillar reduce dial set (2026-12-24) needs a vehicle_rig.py that reads the
    /// caterpillarreduce= tag. A project keeps its own copy of the script (Tools/, found before the package's): one from before
    /// the dial ignores the tag, leaves the tracks uncut and still prints DONE. Null when the script has the dial.</summary>
    public static string CaterpillarScriptRefusal(string scriptPath, string scriptText, bool fastPath = false)
        => !fastPath && scriptText != null && !scriptText.Contains("\"caterpillarreduce\"")
            ? "The Caterpillar reduce dial is set, but the Blender script at " + scriptPath + " is older than that dial and would leave the tracks uncut. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with parts marked Secondary wheel needs a vehicle_rig.py that reads the secwheels= tag
    /// (2026-12-06). An older project copy ignores it: the wheels would stand still, and a tail or front wheel beside a tread
    /// would still become its idler or sprocket. Null when the script is fine or cannot be read.</summary>
    public static string SecWheelsScriptRefusal(string scriptPath, string scriptText)
        => scriptText != null && !scriptText.Contains("secwheels=")
            ? "Parts are marked Secondary wheel, but the Blender script at " + scriptPath + " is older than that role: they would not spin and a tread could still wrap them. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with parts marked Banner needs a vehicle_rig.py that reads the banners= tag
    /// (2026-12-15). An older project copy ignores it: the banners would not be flags at all - no bone, never struck or
    /// folded, single-sided - and the bake would find nothing to tint. It must also know bannerhide=on (2026-12-26, the
    /// Deploy section's "Hide banners while moving"): a copy from between the two dates hangs the Banner bone under the
    /// Flag bone ALWAYS, so the banners would be struck while moving with the box unticked - the very thing the box is
    /// off against - while Generate reports DONE. Asked whenever a part is marked Banner, whatever the box says.
    /// Null when the script is fine or cannot be read.</summary>
    public static string BannersScriptRefusal(string scriptPath, string scriptText)
        => scriptText == null ? null
            : !scriptText.Contains("banners=")
                ? "Parts are marked Banner, but the Blender script at " + scriptPath + " is older than that role: they would be left out of the flags, with no bone and no doubling. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : !scriptText.Contains("banner_hide = any(a.strip() == \"bannerhide=on\" for a in argv)")
                ? "Parts are marked Banner, but the Blender script at " + scriptPath + " is older than the Deploy section's 'Hide banners while moving' box: it would strike or fold the banners with the flags whether the box is ticked or not. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with Wheel parts = Every part its own wheel needs a vehicle_rig.py that knows the tagged
    /// argument wheelgroup=part (2026-12-14). An older project copy ignores it: the wheel parts group by distance again -
    /// one wheel orbiting another, the very thing the setting was picked against - while Generate reports DONE and Verify
    /// counts a wheel per part. A copy that knows the tag but not the diameter across a forced axle (the first version of
    /// the setting, one evening old on the machine it was written on) is refused too: it would give the wheels the
    /// speeds of their axles' lengths where the C# backend gives them their wheels'. Null when the script is fine or
    /// cannot be read.</summary>
    public static string WheelGroupScriptRefusal(string scriptPath, string scriptText, bool forcedAxle)
    {
        if (scriptText == null) return null;
        string reason;
        if (!scriptText.Contains("wheelgroup=part"))
            reason = "it would group wheel parts by distance";
        else if (forcedAxle && !scriptText.Contains("_wg_across"))
            reason = "it would use the largest extent as the diameter even when that extent runs along the forced axle";
        else
            return null;

        return "Wheel parts = Every part its own wheel is set, but the Blender script at " + scriptPath
            + " is out of date: " + reason + ". Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend.";
    }

    /// <summary>Unticked roles need the doubling tags. When the reduce dial welds them, they also need the coincident-face warning.</summary>
    public static string RoleSingleSidedScriptRefusal(string scriptPath, string scriptText, bool weld = false)
    {
        if (scriptText == null) return null;
        string reason;
        if (!scriptText.Contains("saildouble=off") || !scriptText.Contains("rudderdouble=off"))
            reason = "it would still double those parts";
        else if (weld && !scriptText.Contains(" face(s) that lay exactly on another face."))
            reason = "it cannot warn when the reduce dial weld removes coincident faces";
        else return null;

        return "The Sail or Rudder row's 2-sided box is unticked, but the Blender script at " + scriptPath
            + " is out of date and " + reason + ". Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend.";
    }

    /// <summary>"Links per track" as the window, a recipe and the Generate arguments hold it: 0 (the measured link), else 4
    /// to 126 - a loop needs at least four links (the script makes four of a smaller count), and 126 bones are the whole
    /// rig's wall, so no track can hold more (the script still merges what the other bones leave no room for).</summary>
    public static int TreadLinkCount(int count) => count <= 0 ? 0 : Math.Max(4, Math.Min(126, count));

    /// <summary>"Roll back (fraction of tube)" as the Generate arguments hold it: whole permille of the tube's length, 0 (no
    /// roll-back) to 3000 - three tube lengths. The script reads one to four digits; a fraction that is not a number is 0.</summary>
    public static int RollBackPermille(float fraction) => float.IsNaN(fraction) || fraction <= 0f ? 0 : (int)Math.Min(3000.0, Math.Round(fraction * 1000.0));
    /// <summary>The roll-back's dial ends: 3 tube lengths, and 8 to 400 frames (the script reads one to three digits and needs
    /// four frames; under eight the travel curve is a zigzag).</summary>
    public const float RollBackMax = 3f;
    public const int RollFramesDefault = 96;
    public static int RollFrames(int frames) => Math.Max(8, Math.Min(400, frames));
    /// <summary>The Blender backend with "Roll back" set needs a vehicle_rig.py that knows the tagged argument rollback=
    /// (2026-12-28). An older project copy ignores it: the gun would stand still when it fires while the Lab shows a
    /// distance, and Generate would report DONE. Null when the script is fine or cannot be read.</summary>
    public static string RollBackScriptRefusal(string scriptPath, string scriptText)
        => scriptText != null && !scriptText.Contains("rollback=")
            ? "'Roll back (fraction of tube)' is set, but the Blender script at " + scriptPath + " is older than that setting: the gun would not roll back at all. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with "Links per track" set needs a vehicle_rig.py that knows the tagged argument
    /// treadlinks= (2026-12-25). An older project copy ignores it: the track is cut by the measured link, or - a band
    /// without one - stays on the carriers, and the Lab shows a count that did nothing. Null when the script is fine or
    /// cannot be read.</summary>
    public static string TreadLinksScriptRefusal(string scriptPath, string scriptText)
        => scriptText != null && !scriptText.Contains("treadlinks=")
            ? "'Links per track' is set, but the Blender script at " + scriptPath + " is older than that setting: the track would be cut by its measured link, or not at all. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend on a model whose moving track runs along Y needs a vehicle_rig.py that refuses such a
    /// track (_tread_runs_along_y, 2026-12-26). An older project copy writes the rig all the same, the belt's path laid
    /// round the band's own cross-section, while the Lab says that Generate stops. Null when the script is fine or
    /// cannot be read.</summary>
    public static string TreadAlongYScriptRefusal(string scriptPath, string scriptText, string track)
        => scriptText != null && !scriptText.Contains("_tread_runs_along_y")
            ? "Track '" + track + "' runs along Y, and the Blender script at " + scriptPath + " is older than the check that stops such a rig: it would lay the track round its own cross-section. Turn the model a quarter turn (Orientation, Yaw Z 90) or enable Static tracks. To have the script itself stop it, copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with "Tracks keep pace with the wheels" needs a vehicle_rig.py that knows the tagged
    /// argument treadpace=wheels (2026-12-07). An older project copy ignores it: the track runs at the speed dial's pace
    /// while the Lab shows the dial greyed out. Null when the script is fine or cannot be read.</summary>
    public static string TreadPaceScriptRefusal(string scriptPath, string scriptText)
        => scriptText != null && !scriptText.Contains("treadpace=wheels")
            ? "'Tracks keep pace with the wheels' is ticked, but the Blender script at " + scriptPath + " is older than that box: the track would run at Tread speed's pace instead. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>The Blender backend with the Gun group's Two-sided box under recoil needs a vehicle_rig.py whose breech
    /// clearance counts a two-sided tube as the barrel (2026-12-03). An older copy in the project looks up Mesh_Barrel
    /// alone: with every tube part a mesh of its own it prints no clearance and no "will punch through the ground"
    /// warning, or measures a muzzle brake alone against a ground that includes the tube. The GLB is the same; the
    /// warning is lost without a word. Null when the script is fine or cannot be read.</summary>
    public static string GunBoxScriptRefusal(string scriptPath, string scriptText, bool fastPath = false)
        => !fastPath && scriptText != null && !scriptText.Contains("_two_on_barrel")
            ? "The Gun group's 2-sided box is checked with recoil on, but the Blender script at " + scriptPath + " is older than that box: its breech clearance would not measure a two-sided tube and could miss a barrel that punches through the ground. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>A project script predating the floor would silently skip it on two-sided Turret parts (asked only when the
    /// Turret group's 2-sided box is checked: the floor comes with that box).</summary>
    public static string TurretFloorScriptRefusal(string scriptPath, string scriptText)
        => scriptText != null && !scriptText.Contains("def _turret_floor(o):")
            ? "The Blender script at " + scriptPath + " is older than the Turret floor (which comes with the Turret group's 2-sided box) and would leave open Turret parts unclosed. Copy the package's Tools~/vehicle_rig.py over it, or pick the C# Generate backend."
            : null;

    /// <summary>Geometry-only Generate work, which is unavailable on the source-skeleton fast path.</summary>
    public static bool HasGeometryWork(bool fastPath, bool facingRequested, bool flipMarked, bool twoSidedMarked, bool reductionRequested)
        => !fastPath && (facingRequested || flipMarked || twoSidedMarked || reductionRequested);

    public static string TwoSidedFastPathRefusal(bool fastPath, bool marked)
        => fastPath && marked ? "Two-sided needs mesh parts. Disable Use source skeleton to repair the marked faces." : null;

    // THE SOURCE GUARD (review 2026-09-27): Generate's Output GLB is never one of its source models - the raw one or the
    // second (merged) one. The comparison is GlbDisconnectedParts.GuardPaths' (full paths, case-insensitive), repeated
    // here because the drills compile these rules without the GLB core. Returns the Lab's refusal, or null. A malformed
    // path is not this guard's verdict: the run reports it.
    public static string SourceGuardRefusal(string raw, string second, string outGlb, string outputLabel = "Output GLB")
    {
        if (string.IsNullOrWhiteSpace(outGlb)) return null;
        foreach (string source in new[] { raw, second })
        {
            if (string.IsNullOrWhiteSpace(source)) continue;
            bool same;
            try { same = string.Equals(System.IO.Path.GetFullPath(source), System.IO.Path.GetFullPath(outGlb), StringComparison.OrdinalIgnoreCase); }
            catch (Exception) { continue; }
            if (same)
                return $"Refused — the {outputLabel} is the {(source == raw ? "raw" : "second")} model itself ('{source}'). " +
                       "Pick a new output path; a source model is never overwritten.";
        }
        return null;
    }

    // THE PARENT NAMES OF A CUT PART (2026-09-25): the Cutter names what it makes after what it cut - X_Part_001
    // (Split, Tear), X_CutA / X_CutB (the plane cut) - so a part's ancestors are found by peeling those tails, one
    // at a time, nearest first: Material2_3_Part_001 -> Material2_3. A role kept under any of them is the part's to
    // inherit. A bare _<number> tail is NOT ancestry (review of PR #85, third round): the Cutter's unique renaming
    // makes one, but so does an author who names two parts Hull and Hull_2, and a suffix alone cannot tell them
    // apart - Hull_2 would have taken Hull's role, an Ignore among them, and vanished from the output.
    // The Split numbers its children with ToString("D3"): at least three digits, more past 999 (2026-11-15: the
    // Sirius bow, 4,471 islands at no merge, made _Part_1000.._Part_4471, which a \d{3} pattern did not see -
    // the Bake Tests row failed and the Lab would have dropped the parent's role from those parts).
    public const string CutChildTail = @"_Part_\d{3,}$";

    public static IEnumerable<string> ParentNames(string name)
    {
        if (string.IsNullOrEmpty(name)) yield break;
        string cur = name;
        for (int guard = 0; guard < 16; guard++)
        {
            string next = null;   // the specific tails before the bare number: a greedy "(.*)_\d+" would peel "_001" off "_Part_001"
            foreach (string tail in new[] { "^(.+)" + CutChildTail, @"^(.+)_Cut[AB]$" })
            {
                var m1 = System.Text.RegularExpressions.Regex.Match(cur, tail);
                if (m1.Success) { next = m1.Groups[1].Value; break; }
            }
            if (string.IsNullOrEmpty(next) || next == cur) yield break;
            yield return next; cur = next;
        }
    }

    // A PROBE THAT FINDS NONE OF THE NAMES (2026-11-25, the Khelandion: "when I probe I lose everything again, now fix
    // it"). The roles are kept by part name, and a fuse renames every part it groups: the galley's recipe held 149
    // Object_* names, the re-fused source had 15 Fused_* parts, and every row came back Default - oars, sail and all.
    // Two records still knew the roles. The role lists the last Generate wrote (Assets/FactorySource/VehicleLab/
    // <output name>_oars.txt, _sails.txt, ...) name the parts exactly as they were baked; the fuse report beside the source
    // names each fused part's members, whose roles the session still holds. A part NEW to the session takes its role
    // from the first, else from its members when they all agree. A group whose members disagree is left undecided and
    // named: picking the majority put a group of five Ignored parts and three kept ones in the bin.

    /// <summary>The fused parts a Model Fuser report names, each with its members: "== group A" opens a group, "parts: a, b"
    /// lists its members, "Fused N part(s) -> 'name': ..." names the fused part. Prefer the plain split when
    /// it agrees with the reported count. Otherwise use names from <paramref name="knownNames"/> to join
    /// comma-containing members and accept the result only when it matches the count.</summary>
    public static Dictionary<string, string[]> FuseReportGroups(string reportText, ICollection<string> knownNames = null)
    {
        var groups = new Dictionary<string, string[]>(StringComparer.Ordinal);
        string members = null; bool open = false;
        foreach (string raw in (reportText ?? "").Split('\n'))
        {
            string line = raw.TrimEnd('\r');
            if (line.StartsWith("== group ", StringComparison.Ordinal)) { open = true; members = null; continue; }
            if (!open) continue;
            if (line.StartsWith("parts: ", StringComparison.Ordinal)) { members = line.Substring(7); continue; }
            // Match the vertex-count suffix so names containing a quote, colon or number survive.
            var m = System.Text.RegularExpressions.Regex.Match(line, @"^Fused ([0-9]+) part\(s\) -> '(.+)'(?:: [0-9]+ -> [0-9]+ verts\b|$)");
            if (!m.Success || members == null || !int.TryParse(m.Groups[1].Value, out int count)) continue;
            var names = SplitMembers(members, knownNames, count);
            if (names != null) groups[m.Groups[2].Value] = names;
            open = false; members = null;
        }
        return groups;
    }

    static string[] SplitMembers(string list, ICollection<string> known, int count)
    {
        var plain = list.Split(new[] { ", " }, StringSplitOptions.None);
        if (plain.Length == count && plain.All(n => !string.IsNullOrWhiteSpace(n))) return plain.Select(n => n.Trim()).ToArray();
        if (plain.Length <= count || known == null) return null;

        var got = new List<string>();
        int pos = 0;
        while (pos < list.Length)
        {
            string best = null;
            foreach (string k in known)
                if (!string.IsNullOrEmpty(k) && (best == null || k.Length > best.Length) && pos + k.Length <= list.Length &&
                    string.CompareOrdinal(list, pos, k, 0, k.Length) == 0 &&
                    (pos + k.Length == list.Length || string.CompareOrdinal(list, pos + k.Length, ", ", 0, 2) == 0)) best = k;
            if (best == null) { int c = list.IndexOf(", ", pos, StringComparison.Ordinal); best = c < 0 ? list.Substring(pos) : list.Substring(pos, c - pos); }
            if (best.Trim().Length > 0) got.Add(best.Trim());
            pos += best.Length + 2;   // past the name and its ", "
        }
        return got.Count == count ? got.ToArray() : null;
    }

    public sealed class RoleList { public int Role; public DateTime Written; public IEnumerable<string> Names; }

    /// <summary>An exact session role wins, including Default. Split children inherit only a marked role.</summary>
    public static int? ProbeSessionRole(string name, IReadOnlyDictionary<string, int> roles, int defaultRole)
        => ProbeSessionRole(name, roles, defaultRole, out _);

    public static int? ProbeSessionRole(string name, IReadOnlyDictionary<string, int> roles, int defaultRole, out string source)
    {
        if (roles.TryGetValue(name, out int exact))
        {
            source = name;
            return exact;
        }
        foreach (string parent in ParentNames(name))
            if (roles.TryGetValue(parent, out int inherited) && inherited != defaultRole)
            {
                source = parent;
                return inherited;
            }
        source = null;
        return null;
    }

    // STALE PROBE (2026-11-26, the Skarv): the Model Fuser rewrote the Raw model after the last Probe, renaming
    // Fused_P_Material2_11 to Fused_P_Material2_11_Part_001, and Generate stopped with "VEHICLE ERROR: part
    // 'Fused_P_Material2_11' not found". A re-Probe carried the Wheel over at once. Probe now records the files it
    // read; Generate compares that record with the disk and re-probes first when they differ.

    /// <summary>One source file as Probe read it. <c>Label</c> is the field's name in the window ("Raw model").</summary>
    public sealed class SourceFileState { public string Label; public string Path; public bool Exists; public long WriteTicksUtc; public long Length; }

    /// <summary>The record of the source files a probe read, one line per file: label, path, then write time and size
    /// (or "missing"). Compare two with <see cref="ProbeStaleReason"/>.</summary>
    public static string SourceStamp(IEnumerable<SourceFileState> files)
        => string.Join("\n", (files ?? Enumerable.Empty<SourceFileState>()).Where(f => f != null).Select(f =>
               f.Label + "\t" + (f.Path ?? "").Trim() + "\t" + (f.Exists ? f.WriteTicksUtc.ToString(System.Globalization.CultureInfo.InvariantCulture) + "\t" + f.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) : "missing")));

    /// <summary>Why the parts list no longer describes the source files, or null when it does. An empty
    /// <paramref name="probedStamp"/> means "not probed this session" (a loaded recipe, a new model): null, since there is
    /// no probe to be stale.</summary>
    public static string ProbeStaleReason(string probedStamp, string currentStamp)
    {
        if (string.IsNullOrEmpty(probedStamp) || probedStamp == currentStamp) return null;
        Dictionary<string, string[]> Parse(string s)
        {
            var d = new Dictionary<string, string[]>(StringComparer.Ordinal);
            foreach (string line in (s ?? "").Split('\n'))
            {
                var f = line.Split('\t');
                if (f.Length >= 3 && f[0].Length > 0) d[f[0]] = f;
            }
            return d;
        }
        string SamePath(string p) => (p ?? "").Trim().Replace('\\', '/');
        string When(string ticks) => long.TryParse(ticks, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out long t) && t > 0
            ? new DateTime(t, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture) : "?";
        var was = Parse(probedStamp); var now = Parse(currentStamp);
        var why = new List<string>();
        foreach (string label in was.Keys.Concat(now.Keys).Distinct())
        {
            was.TryGetValue(label, out var a); now.TryGetValue(label, out var b);
            if (a == null) { why.Add("a " + label + " was added"); continue; }
            if (b == null) { why.Add("the " + label + " was removed"); continue; }
            if (!string.Equals(SamePath(a[1]), SamePath(b[1]), StringComparison.OrdinalIgnoreCase)) { why.Add("the " + label + " now names another file"); continue; }
            if (b[2] == "missing") { why.Add("the " + label + " is no longer on disk"); continue; }
            if (a[2] == "missing") { why.Add("the " + label + " appeared on disk"); continue; }
            if (a.Length < 4 || b.Length < 4 || a[2] != b[2] || a[3] != b[3])
                why.Add("the " + label + " was rewritten at " + When(b[2]) + " (the parts list is from the " + When(a[2]) + " file)");
        }
        // a change that only reorders lines or trims a path is no change
        return why.Count == 0 ? null : "the source changed since Probe: " + string.Join("; ", why);
    }

    /// <summary>The markings a re-Probe could not land, as "name (Wheel)" / "name (placement)" / "name (Wheel + placement)",
    /// sorted. Probe supplies the old names whose roles were actually assigned to the final rows, including exact matches,
    /// the nearest marked ancestor of a new split child, and renamed fused groups. Placements land by exact name or by migration.
    /// </summary>
    public static List<string> MarksNotCarried(IEnumerable<KeyValuePair<string, string>> keptRoles, IEnumerable<string> keptPlacements,
                                               IEnumerable<string> roleSources, IEnumerable<string> newNames, IEnumerable<string> migratedPlacements)
    {
        var carried = new HashSet<string>(roleSources ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        var now = new HashSet<string>(newNames ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        var moved = new HashSet<string>(migratedPlacements ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
        var lost = new SortedDictionary<string, List<string>>(StringComparer.Ordinal);
        void Lose(string name, string what) { if (!lost.TryGetValue(name, out var l)) lost[name] = l = new List<string>(); if (!l.Contains(what)) l.Add(what); }
        foreach (var kv in keptRoles ?? Enumerable.Empty<KeyValuePair<string, string>>())
            if (!string.IsNullOrEmpty(kv.Key) && !carried.Contains(kv.Key)) Lose(kv.Key, kv.Value);
        foreach (string n in keptPlacements ?? Enumerable.Empty<string>())
            if (!string.IsNullOrEmpty(n) && !now.Contains(n) && !moved.Contains(n)) Lose(n, "placement");
        return lost.Select(kv => kv.Key + " (" + string.Join(" + ", kv.Value) + ")").ToList();
    }

    /// <summary>Recover role lists written before the generated GLB. A newer list indicates another attempt
    /// or a different output with the same basename. A name claimed by different roles is left undecided.
    /// Older versions wrote Default only when its dial was active. A Default list predating the other lists
    /// belongs to an earlier Generate.</summary>
    public static Dictionary<string, int> LastGenerateRoles(IEnumerable<RoleList> lists, int defaultRole, DateTime outputWritten)
    {
        var all = (lists ?? Enumerable.Empty<RoleList>()).Where(l => l != null).ToList();
        var roles = new Dictionary<string, int>(StringComparer.Ordinal);
        if (all.Any(l => l.Written > outputWritten)) return roles;
        DateTime earliestOther = all.Where(l => l.Role != defaultRole)
            .Select(l => l.Written).DefaultIfEmpty(DateTime.MinValue).Min();
        var torn = new HashSet<string>(StringComparer.Ordinal);
        foreach (var l in all)
        {
            if (l.Role == defaultRole && l.Written < earliestOther) continue;
            foreach (string n0 in l.Names ?? Enumerable.Empty<string>())
            {
                string n = (n0 ?? "").Trim();
                if (n.Length == 0 || torn.Contains(n)) continue;
                if (roles.TryGetValue(n, out int had)) { if (had != l.Role) { roles.Remove(n); torn.Add(n); } continue; }
                roles[n] = l.Role;
            }
        }
        return roles;
    }

    public sealed class RecoveredRole { public string Name; public int Role; public string From; }
    public sealed class UndecidedGroup { public string Name; public Dictionary<int, int> MemberRoles; }

    /// <summary>The roles for the parts NEW to the session (<paramref name="freshNames"/>: not in the session's last part list,
    /// no role kept or inherited). <paramref name="sessionRoles"/> is every part the session listed with its role, Default
    /// (<paramref name="defaultRole"/>) included. From the last Generate first; else, for a fused part, the one role its
    /// members carry. A member votes with its own session role or, when the session never listed it, with the role of the
    /// nearest part it was cut from (ParentNames: a split child of an Ignored part votes Ignore); a member with neither does
    /// not vote. Members that disagree: the part is in <paramref name="undecided"/> and keeps what the probe gave it. Members
    /// that all vote Default decide nothing either.</summary>
    public static List<RecoveredRole> RecoverFreshRoles(IEnumerable<string> freshNames, IReadOnlyDictionary<string, int> lastGenerate,
        IReadOnlyDictionary<string, string[]> fuseGroups, IReadOnlyDictionary<string, int> sessionRoles, int defaultRole,
        out List<UndecidedGroup> undecided)
    {
        var got = new List<RecoveredRole>();
        undecided = new List<UndecidedGroup>();
        foreach (string n in freshNames)
        {
            if (lastGenerate != null && lastGenerate.TryGetValue(n, out int lr)) { got.Add(new RecoveredRole { Name = n, Role = lr, From = "last Generate" }); continue; }
            if (fuseGroups == null || !fuseGroups.TryGetValue(n, out var members)) continue;
            var tally = new Dictionary<int, int>();
            foreach (string mem in members)
            {
                if (sessionRoles == null) break;
                int? vote = sessionRoles.TryGetValue(mem, out int r) ? r : (int?)null;
                if (vote == null) foreach (string anc in ParentNames(mem)) if (sessionRoles.TryGetValue(anc, out int ar)) { vote = ar; break; }
                if (vote != null) tally[vote.Value] = tally.TryGetValue(vote.Value, out int c) ? c + 1 : 1;
            }
            if (tally.Count == 1 && tally.Keys.First() != defaultRole) got.Add(new RecoveredRole { Name = n, Role = tally.Keys.First(), From = "fuse group" });
            else if (tally.Count > 1) undecided.Add(new UndecidedGroup { Name = n, MemberRoles = tally });
        }
        return got;
    }

    public sealed class PartRow
    {
        public string Kind;                       // "PART" or "RIGBONE"
        public string Name;
        public int Verts;
        public float[] Center = new float[3];     // probe frame (x, y, z as the script prints them)
        public float[] Size = new float[3];
        public int Vis = -1;                      // escape-ray visibility (1 external / 0 interior), -1 absent
        public string Bone = "";                  // dominant bone (rigged sources), "" absent
        public int Flip = -1;                     // inside-out flip verdict, -1 absent
    }

    // The probe prints POSITIONAL rows:  PART|name|verts|cx,cy,cz|sx,sy,sz|vis|bone|flip  (8 fields, the last three
    // optional — 6th 2026-08-xx, 7th 2026-08-20, 8th 2026-09-13)  and  RIGBONE|name|verts|c|s  (5). Two things went
    // wrong silently before 2026-09-14: a `|` inside a part name shifted every field and the row was dropped, and the
    // parser hard-capped at 8 fields, so a 9th would have emptied the Lab with no log. Now: surplus tokens fold back
    // into the NAME (the only field that can legitimately contain the separator), and a row whose numeric tail then
    // fails to parse is rejected WITH a reason — a new field in the script trips the Lab loudly instead of quietly.
    // Returns false with `reason == null` for lines that are not rows at all (timing lines, blanks): silent skip.
    // PER-PART PLACEMENT (2026-09-20, user: "address the floating objects"). The Lab hands vehicle_rig.py one line
    // per placed part — name|ox,oy,oz|sx,sy,sz — through the tagged parttx=@file argument. The NAME may contain the
    // separator (a Sketchfab name can be anything), so BOTH sides split from the RIGHT: the last two fields are the
    // numeric triples and whatever is left is the name — the rule TryParsePartLine learned the hard way. Invariant
    // culture on both sides: a comma decimal would silently corrupt a triple on a German machine.
    // ---- SECOND-MODEL SCALE, PER AXIS (2026-09-21; user: "what I meant by scale is Scale X, Scale Y, Scale Z") ----
    // The second model had ONE uniform scale — enough to reconcile units (a cm file next to a metre one), not enough
    // to fit a part borrowed from another ship: a paddle wheel cut from one hull has to match the new hull's beam AND
    // its freeboard, and those rarely differ by the same factor. Offset and Rotation were already per axis.
    //
    // The scale field of the merge2= argument: "sx,sy,sz". A component that is not a positive finite number becomes 1
    // HERE as well as at the script boundary — zero collapses the model to a plane and a negative one mirrors it,
    // which reverses every triangle's winding and the bake then renders it inside out. Five decimals, invariant:
    // "0.###" once rounded a sub-0.0005 unit factor to a literal 0, and a Dutch locale writes 0,5.
    public static string Merge2ScaleField(float sx, float sy, float sz)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string F(float v) => (v > 0f && !float.IsInfinity(v) && !float.IsNaN(v) ? v : 1f).ToString("0.#####", inv);
        return F(sx) + "," + F(sy) + "," + F(sz);
    }

    // RECIPE MIGRATION. Recipes written before this change carry the single `model2Scale` and no per-axis key, so the
    // per-axis value deserializes to its initializer (1,1,1) and the old number must not be lost: the effective scale
    // is legacy x per-axis, component-wise. A new recipe writes legacy = 1, so the product is simply the per-axis
    // value; an old recipe has per-axis = 1, so the product is the old uniform number on all three axes. Anything
    // non-positive on either side counts as 1 (a hand-edited 0 must not collapse the model).
    public static float[] Model2ScaleOnLoad(float legacyUniform, float sx, float sy, float sz)
    {
        float P(float v) => v > 0f && !float.IsInfinity(v) && !float.IsNaN(v) ? v : 1f;
        float u = P(legacyUniform);
        return new[] { u * P(sx), u * P(sy), u * P(sz) };
    }

    public static string PartPlacementLine(string name, float ox, float oy, float oz, float sx, float sy, float sz)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string F(float v) => v.ToString("0.####", inv);
        return name + "|" + F(ox) + "," + F(oy) + "," + F(oz) + "|" + F(sx) + "," + F(sy) + "," + F(sz);
    }

    public static bool TryParsePartPlacementLine(string line, out string name, out float[] offset, out float[] scale)
    {
        name = null; offset = null; scale = null;
        if (string.IsNullOrWhiteSpace(line)) return false;
        int cut2 = line.LastIndexOf('|'); if (cut2 <= 0) return false;
        int cut1 = line.LastIndexOf('|', cut2 - 1); if (cut1 <= 0) return false;
        if (!Triple(line.Substring(cut1 + 1, cut2 - cut1 - 1), out offset) || !Triple(line.Substring(cut2 + 1), out scale)) return false;
        name = line.Substring(0, cut1);
        return name.Length > 0;
    }

    static bool Triple(string s, out float[] v)
    {
        v = null; var f = s.Split(',');
        if (f.Length != 3) return false;
        var r = new float[3];
        for (int i = 0; i < 3; i++)
            if (!float.TryParse(f[i].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r[i])) return false;
        v = r; return true;
    }

    public static bool TryParsePartLine(string line, out PartRow row, out string reason)
    {
        row = null; reason = null;
        if (string.IsNullOrEmpty(line)) return false;
        var t = line.Trim().Split('|');
        if (t.Length < 2 || (t[0] != "PART" && t[0] != "RIGBONE")) return false;
        bool part = t[0] == "PART";
        int tailMin = 3;                      // verts, centre, size
        int tailMax = part ? 6 : 3;           // + vis, bone, flip
        int given = t.Length - 2;             // tokens after the kind and the first name token
        if (given < tailMin) { reason = $"{t.Length} field(s), expected {2 + tailMin}..{2 + tailMax}"; return false; }
        int nameSpan = given <= tailMax ? 1 : given - tailMax + 1;   // surplus tokens belong to the name
        string name = string.Join("|", t, 1, nameSpan);
        int b = 1 + nameSpan;                 // index of `verts`
        if (!int.TryParse(t[b], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int verts))
        { reason = $"verts '{t[b]}' is not an integer" + (nameSpan > 1 ? " (surplus fields folded into the name — a new column in vehicle_rig.py?)" : ""); return false; }
        var c = t[b + 1].Split(','); var s = t[b + 2].Split(',');
        if (c.Length != 3) { reason = $"centre '{t[b + 1]}' is not x,y,z"; return false; }
        if (s.Length != 3) { reason = $"size '{t[b + 2]}' is not x,y,z"; return false; }
        var r = new PartRow { Kind = t[0], Name = name, Verts = verts };
        for (int i = 0; i < 3; i++) { r.Center[i] = Lenient(c[i]); r.Size[i] = Lenient(s[i]); }
        if (part)
        {
            if (t.Length > b + 3) r.Vis = int.TryParse(t[b + 3], out int vv) ? vv : -1;
            if (t.Length > b + 4) r.Bone = t[b + 4].Trim();
            if (t.Length > b + 5) r.Flip = int.TryParse(t[b + 5], out int fv) ? fv : -1;
        }
        row = r;
        return true;
    }

    // Lenient float: degenerate shards can emit "nan" (python lowercase — .NET rejects it); such a value becomes 0
    // instead of killing the whole probe on one bad line out of thousands.
    public static float Lenient(string s)
        => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var f) ? f : 0f;

    // The flat-surface filter's share for one part from the per-renderer sums: the EXACT name first; only when it is
    // absent, the digits-only aliases "<name>.<digits>" (Blender's collision suffixes) merged; -1 when nothing measured
    // (a filter must never hide what it cannot measure). Review P2 (2026-09-13): the old cache stripped ".001" while
    // lookups used the full name, so every suffixed part passed unconditionally — and the strip also ate ".abc".
    public static float FlatShare(string name, IDictionary<string, double> areaByName, IDictionary<string, double> levelByName)
    {
        if (name == null || areaByName == null || levelByName == null) return -1f;
        double a = 0, f = 0;
        if (areaByName.TryGetValue(name, out double ea)) { a = ea; levelByName.TryGetValue(name, out f); }
        else
            foreach (var kv in areaByName)
            {
                if (kv.Key.Length <= name.Length + 1 || kv.Key[name.Length] != '.' || !kv.Key.StartsWith(name, StringComparison.Ordinal)) continue;
                bool digits = true;
                for (int i = name.Length + 1; i < kv.Key.Length; i++) if (!char.IsDigit(kv.Key[i])) { digits = false; break; }
                if (!digits) continue;
                a += kv.Value;
                if (levelByName.TryGetValue(kv.Key, out double lv)) f += lv;
            }
        return a > 0 ? (float)(f / a) : -1f;
    }
}

/// <summary>Model Workshop decisions (WorkshopRulesTests locks them).</summary>
public static class WorkshopRules
{
    // Unknown counts (unsupported/compressed geometry) must not be treated as empty. Explicit group/Split/Tear
    // assignments take precedence over the automatic cleanup default.
    public static bool ShouldMarkTinyPartForDeletion(int triangles, string blocked, bool assigned, bool triangleFree = false) =>
        triangles >= 0 && triangles <= 2 && (blocked == null || triangleFree) && !assigned;

    public const int HideDeletedView = 8;
    // Deletion is visible in the normal and review modes; only the explicit cleanup view hides it.
    public static bool DeletedPartHiddenByView(bool deleted, int viewMode) => deleted && viewMode == HideDeletedView;

    // The fuse-groupings sidecar (<source>.glb.fuse.txt). Format v2 (2026-09-16): a header line, then one part per
    // line as "<letter>|<node index>|<name>" — the name is LAST, so every '|' after the second belongs to it and
    // nothing has to be guessed. Two earlier layouts still read: "<letter>|<name>|<node index>" (2026-09-15) and
    // "<letter>|<name>" (before that); both put the name in the middle, and a name that itself ends in "|<number>"
    // cannot be told from a name plus an index — the reader below tries both readings and refuses when both fit
    // a part (review of 6db9a00: "A|Hull|3" after a re-export moved Hull to node 5 while another part was called
    // "Hull|3" landed on the wrong one). Restoring by NAME alone selected every namesake (review of 82088d4), hence
    // the index; a line applies to the row at its index when that row still carries the name, otherwise by name
    // where the name is unique among the rows. Anything else is refused and named, never guessed.
    public const string SidecarHeader = "#fuse-groups v2";

    // SIDECARS WRITTEN BEFORE THE UNIQUE RENAMING (review of PR #85, P1): a v2 line names its part as the file did -
    // "B|2|Deck" - and against the renamed rows (node 2 is now Deck_3) the resolver cannot match index 2, falls back
    // to the one row still called Deck, and the B line overwrites A at node 0 while node 2 loses its mark. So before
    // resolving, every line whose index still carries the name the FILE gives it is rewritten to the row's unique
    // name; a line whose name matches neither is left for the resolver to refuse. v1 lines (no index) and comments
    // pass through. `parts`: (node index, the file's name, the unique name) per row.
    // A name the FILE gives to several nodes is settled by the line's index or not at all (review of PR #85, third
    // round): a name-only legacy line "A|Deck", or "B|9|Deck" with node 9 not a Deck, was refused as ambiguous
    // against the file's names and would be taken by the one row still called Deck after the renaming. Such lines
    // are dropped here with a reason in `refused`; a name the file gives to one node passes through untouched.
    public static string[] MigrateSidecarNames(IEnumerable<string> lines, IList<(int index, string fileName, string name)> parts, List<string> refused = null)
    {
        var fileNameAt = new Dictionary<int, string>(); var nameAt = new Dictionary<int, string>(); var fileCount = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in parts) { fileNameAt[p.index] = p.fileName; nameAt[p.index] = p.name; if (p.fileName != null) fileCount[p.fileName] = fileCount.TryGetValue(p.fileName, out int c) ? c + 1 : 1; }
        bool Shared(string name) => name != null && fileCount.TryGetValue(name, out int c) && c > 1;
        string Refuse(string name, string where) { refused?.Add("'" + name + "' names " + fileCount[name] + " parts in the file and " + where + " — mark them by hand"); return null; }
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var outLines = new List<string>(); bool v2 = false;
        bool Renamed(int index, string name, out string unique)
        {
            unique = null;
            return fileNameAt.TryGetValue(index, out string fileName) && nameAt.TryGetValue(index, out unique) && fileName == name && unique != null && unique != name;
        }
        foreach (string raw in lines ?? new string[0])
        {
            string line = raw?.Trim() ?? "";
            if (line.StartsWith("#", StringComparison.Ordinal)) { if (line == SidecarHeader) v2 = true; outLines.Add(raw); continue; }
            int firstBar = line.IndexOf('|');
            if (firstBar <= 0) { outLines.Add(raw); continue; }
            string letter = line.Substring(0, firstBar), remainder = line.Substring(firstBar + 1);
            if (v2)
            {
                // "<letter>|<index>|<name>"
                int secondBar = remainder.IndexOf('|');
                string name = secondBar > 0 ? remainder.Substring(secondBar + 1) : remainder.Trim();   // no second bar: a name-only line, which a shared name makes ambiguous
                int index = -1; bool hasIndex = secondBar > 0 && int.TryParse(remainder.Substring(0, secondBar).Trim(), System.Globalization.NumberStyles.Integer, inv, out index);
                if (hasIndex && Renamed(index, name, out string unique)) { outLines.Add(letter + "|" + remainder.Substring(0, secondBar) + "|" + unique); continue; }
                if (Shared(name) && !(hasIndex && fileNameAt.TryGetValue(index, out string at) && at == name)) { Refuse(name, hasIndex ? "node " + index.ToString(inv) + " is not one of them" : "no node index is given"); continue; }
            }
            else
            {
                // the legacy layout, "<letter>|<name>|<index>" (review of PR #85, second round: these passed through and
                // the legacy resolver then found the now unique name at the wrong node); "<letter>|<name>" has no index to go by
                int lastBar = remainder.LastIndexOf('|');
                int index = -1; bool hasIndex = lastBar > 0 && int.TryParse(remainder.Substring(lastBar + 1).Trim(), System.Globalization.NumberStyles.Integer, inv, out index);
                string name = hasIndex ? remainder.Substring(0, lastBar).Trim() : remainder.Trim();
                if (hasIndex && Renamed(index, name, out string unique))
                {
                    // BOTH readings fit (review of PR #85, fourth round): "A|Hull|3" beside two Hulls AND a part literally
                    // named "Hull|3" - the resolver has always refused that line as ambiguous, and it is left exactly as
                    // it is for the resolver to do so; settling the first reading here would hand it to node 3
                    if (fileCount.ContainsKey(remainder.Trim())) { outLines.Add(raw); continue; }
                    outLines.Add(letter + "|" + unique + "|" + remainder.Substring(lastBar + 1)); continue;
                }
                if (Shared(name) && !(hasIndex && fileNameAt.TryGetValue(index, out string at) && at == name)) { Refuse(name, hasIndex ? "node " + index.ToString(inv) + " is not one of them" : "no node index is given"); continue; }
            }
            outLines.Add(raw);
        }
        return outLines.ToArray();
    }

    // GROUP NAMES (2026-09-25, user: "when you have selected a group, it should be possible to name the group in an
    // additional field, which also gets visible in the combo list"): a fuse group's name rides in the groupings
    // sidecar as "#name|F|deck" - a comment to every reader before this one, so an old window ignores it - and names
    // the fused shell: Fused_F_deck instead of Fused_F_<first part>.
    public static string GroupNameLine(string letter, string name) => "#name|" + letter + "|" + (name ?? "").Trim();
    public static Dictionary<string, string> ParseGroupNames(IEnumerable<string> lines)
    {
        var names = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string raw in lines ?? new string[0])
        {
            string line = raw?.Trim() ?? "";
            if (!line.StartsWith("#name|", StringComparison.Ordinal)) continue;
            string rest = line.Substring("#name|".Length); int bar = rest.IndexOf('|');
            if (bar != 1) continue;
            string letter = rest.Substring(0, 1), name = rest.Substring(bar + 1).Trim();
            if (letter[0] < 'A' || letter[0] > 'Z' || name.Length == 0) continue;
            names[letter] = name;
        }
        return names;
    }
    // GROUP OPTIONS (2026-12-07, critical review: the per-group "Fix z-fighting" and unseen-faces ticks lived only in the
    // window, so a re-fuse after reopening the file silently dropped them): each ticked group rides in the groupings
    // sidecar as "#opt|A|zfight" or "#opt|A|unseen", beside its "#name" line. A comment to every reader before this one,
    // so an older window reads the letters and ignores the ticks. An option this window does not know is ignored too.
    public const string OptZfight = "zfight", OptUnseen = "unseen";
    public static string GroupOptionLine(string letter, string option) => "#opt|" + letter + "|" + option;
    public static Dictionary<string, HashSet<string>> ParseGroupOptions(IEnumerable<string> lines)
    {
        var byOption = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
            { [OptZfight] = new HashSet<string>(StringComparer.Ordinal), [OptUnseen] = new HashSet<string>(StringComparer.Ordinal) };
        foreach (string raw in lines ?? new string[0])
        {
            string line = raw?.Trim() ?? "";
            if (!line.StartsWith("#opt|", StringComparison.Ordinal)) continue;
            string[] t = line.Substring("#opt|".Length).Split('|');
            if (t.Length != 2 || t[0].Length != 1 || t[0][0] < 'A' || t[0][0] > 'Z') continue;
            if (byOption.TryGetValue(t[1].Trim(), out HashSet<string> letters)) letters.Add(t[0]);
        }
        return byOption;
    }
    // the "#opt" lines for the letters in use that are ticked, in letter order, z-fighting before unseen faces
    public static List<string> GroupOptionLines(IEnumerable<string> lettersInUse, Func<string, bool> zfight, Func<string, bool> unseen)
    {
        var outLines = new List<string>();
        foreach (string l in new SortedSet<string>((lettersInUse ?? new string[0]).Where(x => !string.IsNullOrEmpty(x)), StringComparer.Ordinal))
        {
            if (zfight != null && zfight(l)) outLines.Add(GroupOptionLine(l, OptZfight));
            if (unseen != null && unseen(l)) outLines.Add(GroupOptionLine(l, OptUnseen));
        }
        return outLines;
    }
    // the letters a set of sidecar lines carries ("<letter>|..." entries, comments skipped)
    public static List<string> SidecarLetters(IEnumerable<string> lines)
    {
        var letters = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in lines ?? new string[0])
        {
            string line = raw?.Trim() ?? ""; int bar = line.IndexOf('|');
            if (line.StartsWith("#", StringComparison.Ordinal) || bar != 1) continue;
            letters.Add(line.Substring(0, 1));
        }
        return letters.ToList();
    }

    // the fused shell's name: the group's name when it has one (spaces to underscores, no '|'), else the first part's
    public static string ShellName(string letter, string groupName, string firstPart)
    {
        string g = (groupName ?? "").Trim().Replace('|', '_');
        g = System.Text.RegularExpressions.Regex.Replace(g, @"\s+", "_");
        return "Fused_" + letter + "_" + (g.Length > 0 ? g : firstPart);
    }

    // the fuse groupings sidecar as Save groups and Fuse write it (the source's and the output's): the head, the "#name"
    // lines for the named groups among the letters the entries carry, their "#opt" ticks, then the entries. One rule for
    // both writers, in the suite: Save groups dropping the ticks (#349's defect) was a window line no test compiled
    // (review 7, 2026-12-10)
    public static List<string> GroupsSidecarLines(IEnumerable<string> head, IList<string> lines, Func<string, string> nameOf,
                                                  Func<string, bool> zfight, Func<string, bool> unseen)
        => (head ?? Enumerable.Empty<string>()).Concat(GroupNameLinesFor(lines, nameOf))
            .Concat(GroupOptionLines(SidecarLetters(lines), zfight, unseen)).Concat(lines ?? new string[0]).ToList();

    // the "#name|letter|name" lines for the letters a set of sidecar lines carries (review of PR #87: the fused
    // output's sidecar wrote the letters alone, and a named group lost its name when the fused file was reopened)
    public static List<string> GroupNameLinesFor(IEnumerable<string> lines, Func<string, string> nameOf)
    {
        var letters = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string raw in lines ?? new string[0])
        {
            string line = raw?.Trim() ?? ""; int bar = line.IndexOf('|');
            if (line.StartsWith("#", StringComparison.Ordinal) || bar != 1) continue;
            letters.Add(line.Substring(0, 1));
        }
        var outLines = new List<string>();
        foreach (string l in letters) { string nm = nameOf?.Invoke(l); if (!string.IsNullOrWhiteSpace(nm)) outLines.Add(GroupNameLine(l, nm)); }
        return outLines;
    }

    /// <summary>
    /// Two paths naming the same file (slashes and case are the OS's business, not the user's).
    /// </summary>
    public static bool SamePath(string a, string b) =>
        string.Equals((a ?? "").Replace('\\', '/').Trim(), (b ?? "").Replace('\\', '/').Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Do the rows a window is holding still describe the file it is about to probe? (2026-09-27, user: "I marked
    /// Material2_27 for split and in the Fuser the new parts were marked with the wrong group or deleted, as if it
    /// got shifted somehow".) The checks, the deletion marks and the group letters are carried across a re-probe by
    /// NODE INDEX, and a node index is an index INTO A FILE. The Splitter had just rewritten the Fuser's source in
    /// place; the path had not changed, so the Fuser laid the old file's marks over the new file's nodes - index 626
    /// had been one part and was now the first piece of another. Same path is therefore not enough: the file at it
    /// must be the same file, which a stamp of its length and write time answers for a 230 MB ship without reading a
    /// byte of it. An empty stamp (the file is gone, or could not be read) counts as changed.
    /// </summary>
    public static bool RowsStillDescribe(string probedPath, string probedStamp, string path, string stamp) =>
        SamePath(probedPath, path) && !string.IsNullOrEmpty(stamp) && string.Equals(probedStamp, stamp, StringComparison.Ordinal);

    /// <summary>
    /// What an overwrite of <paramref name="outputGlb"/> takes with it, for the confirmation dialog: the marks and
    /// the group letters saved BESIDE it are the file's, not the window's, and a new output at the same path replaces
    /// them. (2026-09-27: a re-split of the original over an existing split output replaced 508 deletion marks and
    /// 108 checks with the ones inherited from the source, and the dialog had said only "Overwrite existing file?".)
    /// <paramref name="marks"/> and <paramref name="letters"/> are the line counts of the two sidecars, or 0 for none.
    /// </summary>
    /// <param name="fuse">true for a Fuse: it writes the output's groupings from this run's groups and does not read what was there.</param>
    public static string OverwriteWarning(string outputGlb, int marks, int letters, bool fuse = false)
    {
        string s = outputGlb;
        if (marks <= 0 && letters <= 0) return s;
        var lost = new List<string>();
        if (marks > 0) lost.Add(marks + " mark(s) (Split, Tear and Delete)");
        if (letters > 0) lost.Add(letters + " group letter(s)");
        return s + "\n\nWork is saved beside this file: " + string.Join(" and ", lost) + (fuse
            ? ".\nA Fuse writes the groups beside its output from this run's groups: what is saved there now is replaced."
            : ".\nIt is carried to the new pieces by geometry: each piece keeps the group letter and Delete mark its own triangles had here, whatever it is called now (Split and Tear checks come from this source). If none of it can be found in the new output, you will be asked whether to keep it by part name or replace it.");
    }

    /// <summary>The source a sidecar was written from, stated in its own head: "#from|&lt;file name&gt;".</summary>
    public const string SidecarFromPrefix = "#from|";
    /// <summary>
    /// The source stated as "&lt;file name&gt;|&lt;identity&gt;", the identity being SHA-1 over the source's bytes
    /// (SourceIdentity). A name is not an identity - two directories can each hold a `ship.glb` - and neither is a
    /// name plus a size, which two files can share and an edit can leave unchanged (outside review of PR #99, three
    /// rounds). The bytes are the model; the cut has already read every one of them, and hashing 230 MB is a fraction
    /// of what the cut itself costs. The name rides along for the human reading the file.
    /// </summary>
    public static string SidecarFromLine(string sourceName, string identity) =>
        SidecarFromPrefix + (sourceName ?? "").Trim() + "|" + (identity ?? "").Trim();

    /// <summary>
    /// SHA-1 over the source's bytes AND the settings of the cut that made the pieces. The bytes alone are the model,
    /// not the pieces: `Hull_CutA` keeps its name when the plane moves from 30 % to 70 %, and an old delete mark
    /// would then take a substantially different piece without a word (outside review of PR #99, fourth round). So
    /// the same source cut with other settings is not "Same" - it is the question, like a re-export.
    /// </summary>
    public static string SourceIdentity(byte[] bytes, string settings)
    {
        if (bytes == null) return "";
        using (var sha = System.Security.Cryptography.SHA1.Create())
        {
            byte[] tail = System.Text.Encoding.UTF8.GetBytes("\n" + (settings ?? ""));
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
            sha.TransformFinalBlock(tail, 0, tail.Length);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }
    }

    /// <summary>
    /// What decides the pieces a Split makes: the merge distance and which parts are split or torn. Numbers are
    /// written round-trip ("R"), never as they display: a plane rounded to four decimals let two different cuts share
    /// one identity while a face lay between them, and old marks were then kept without a question for different
    /// pieces (outside review of PR #99, fifth round).
    /// </summary>
    public static string SplitSettings(double mergePct, IEnumerable<int> split, IEnumerable<int> tear)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return "split;merge=" + mergePct.ToString("R", inv)
             + ";S=" + string.Join(",", (split ?? new int[0]).OrderBy(i => i).Select(i => i.ToString(inv)))
             + ";T=" + string.Join(",", (tear ?? new int[0]).OrderBy(i => i).Select(i => i.ToString(inv)));
    }

    /// <summary>What decides the pieces a plane cut makes: the part, the rule, the axis, where the plane sits, the tilt.</summary>
    public static string CutSettings(int nodeIndex, int rule, int axis, double planeValue, double tiltDeg)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return "cut;node=" + nodeIndex.ToString(inv) + ";rule=" + rule.ToString(inv) + ";axis=" + axis.ToString(inv)
             + ";at=" + planeValue.ToString("R", inv) + ";tilt=" + tiltDeg.ToString("R", inv);   // round-trip: the exact doubles the cut used
    }

    /// <summary>
    /// A plane at any angle (2026-12-05): the cut's identity with its unit normal. A null normal (an axis cut with no
    /// lean) is the axis identity above, character for character, so outputs cut before the lean existed keep theirs.
    /// </summary>
    public static string CutSettings(int nodeIndex, int rule, int axis, double planeValue, double tiltDeg, double[] normal)
    {
        string s = CutSettings(nodeIndex, rule, axis, planeValue, tiltDeg);
        if (normal == null) return s;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        return s + ";n=" + string.Join(",", normal.Select(c => c.ToString("R", inv)));
    }

    /// <summary>
    /// LEAN (2026-12-05, user: "I can currently only cut on a X, Y or Z axis and not diagonally"): the base direction
    /// tipped by two angles toward two directions square to it, so the plane can face any way. For a world axis the two
    /// are the other world axes in order (X: toward Y, toward Z); for any other base (the part's long axis) the first is
    /// world up (Y) made square to it, Z when the base is nearly vertical, and the second is base x first. The result is
    /// a unit vector: base cos(a)cos(b) + first sin(a)cos(b) + second sin(b). <paramref name="first"/> and
    /// <paramref name="second"/> name the directions for the sliders.
    /// </summary>
    public static double[] LeanNormal(double[] baseDir, double leanDegA, double leanDegB, out string first, out string second)
    {
        double len = Math.Sqrt(baseDir[0] * baseDir[0] + baseDir[1] * baseDir[1] + baseDir[2] * baseDir[2]);
        var n0 = new[] { baseDir[0] / len, baseDir[1] / len, baseDir[2] / len };
        double[] u, w;
        int worldAxis = -1;
        for (int i = 0; i < 3; i++) if (Math.Abs(n0[i]) == 1.0) worldAxis = i;
        if (worldAxis >= 0)
        {
            int ia = (worldAxis + 1) % 3, ib = (worldAxis + 2) % 3;
            if (ia > ib) { int t = ia; ia = ib; ib = t; }
            u = new double[3]; u[ia] = 1; w = new double[3]; w[ib] = 1;
            first = "toward " + "XYZ"[ia]; second = "toward " + "XYZ"[ib];
        }
        else
        {
            var up = Math.Abs(n0[1]) < 0.9 ? new[] { 0.0, 1.0, 0.0 } : new[] { 0.0, 0.0, 1.0 };
            first = Math.Abs(n0[1]) < 0.9 ? "up / down" : "toward Z";
            double d = up[0] * n0[0] + up[1] * n0[1] + up[2] * n0[2];
            u = new[] { up[0] - d * n0[0], up[1] - d * n0[1], up[2] - d * n0[2] };
            double ul = Math.Sqrt(u[0] * u[0] + u[1] * u[1] + u[2] * u[2]);
            u = new[] { u[0] / ul, u[1] / ul, u[2] / ul };
            w = new[] { n0[1] * u[2] - n0[2] * u[1], n0[2] * u[0] - n0[0] * u[2], n0[0] * u[1] - n0[1] * u[0] };
            second = "sideways";
        }
        double a = leanDegA * Math.PI / 180.0, b = leanDegB * Math.PI / 180.0;
        double ca = Math.Cos(a) * Math.Cos(b), sa = Math.Sin(a) * Math.Cos(b), sb = Math.Sin(b);
        var n = new[] { n0[0] * ca + u[0] * sa + w[0] * sb, n0[1] * ca + u[1] * sa + w[1] * sb, n0[2] * ca + u[2] * sa + w[2] * sb };
        double nl = Math.Sqrt(n[0] * n[0] + n[1] * n[1] + n[2] * n[2]);
        return new[] { n[0] / nl, n[1] / nl, n[2] / nl };
    }

    /// <summary>The identity a stated source carries: its last field, when that is a SHA-1; else "" (older markers stated a name, or a name and a size, and those prove nothing).</summary>
    public static string StatedIdentity(string statedSource)
    {
        int bar = (statedSource ?? "").LastIndexOf('|');
        string last = bar >= 0 ? statedSource.Substring(bar + 1).Trim() : "";
        return last.Length == 40 && last.All(Uri.IsHexDigit) ? last : "";
    }

    /// <summary>
    /// The `#from` of a sidecar being REWRITTEN in place: the Fuser and the Splitter save the letters and marks of
    /// the file they have open, and neither knows what produced it — so they carry the line the file already had
    /// rather than dropping it (outside review of PR #99: an ordinary Save erased the marker, and the next re-cut
    /// fell back to the name-overlap rule). Empty when there was none, which is what a hand-made sidecar has.
    /// </summary>
    public static string SidecarFromKept(IEnumerable<string> existingLines) => ParseSidecarFrom(existingLines);
    public static string ParseSidecarFrom(IEnumerable<string> lines)
    {
        foreach (string raw in lines ?? new string[0])
        {
            string line = (raw ?? "").Trim();
            if (line.StartsWith(SidecarFromPrefix, StringComparison.Ordinal)) return line.Substring(SidecarFromPrefix.Length).Trim();
        }
        return "";
    }

    public enum SidecarFit { Nothing, Same, Unknown }

    /// <summary>
    /// May the sidecar already lying beside an output be KEPT when that output is written again? The merge that keeps
    /// it resolves it against the new file BY NAME, and a name proves nothing on its own: cut one model to out.glb,
    /// cut an unrelated one to the same path, and a part called `Object_1` inherits the first model's delete mark
    /// (outside review of PR #99). So the sidecar states the identity of the source it was written from, and:
    ///   * Same    - the source identity matches and the previous output was unavailable for geometry matching.
    ///   * Nothing - it holds no entries, or the previous output was unavailable and no names match.
    ///   * Unknown - anything else: no identity stated (written before there was one), an older marker that stated a
    ///               name or a size, or another identity - which is EITHER this model re-exported, whose pieces still
    ///               carry their names and whose work must not be lost, OR an unrelated model that happens to share
    ///               some names. Also used when the previous output was read but geometry could not place the saved
    ///               entries, even with the same source identity. A threshold on how much of it fits was tried and
    ///               threw out four valid decisions of ten in one direction while letting generic names through in
    ///               the other (the review's third round). So Unknown is a question for the user, asked once with the
    ///               real counts in front of them (KeepOrReplaceQuestion), not a guess made for them.
    /// </summary>
    public static SidecarFit JudgeSidecar(string statedSource, string identity, int entries, int resolved, bool geometryUnmatched = false)
    {
        if (entries <= 0) return SidecarFit.Nothing;
        // The source stamp alone cannot verify a name match when the previous output supplies no matching geometry.
        if (geometryUnmatched) return SidecarFit.Unknown;
        if (resolved <= 0) return SidecarFit.Nothing;
        string stated = StatedIdentity(statedSource);
        return stated.Length > 0 && !string.IsNullOrEmpty(identity) && string.Equals(stated, identity.Trim(), StringComparison.OrdinalIgnoreCase) ? SidecarFit.Same : SidecarFit.Unknown;
    }

    /// <summary>The question put to the user for an Unknown fit: what is there, where it came from, how much of it still names a part of the new output.</summary>
    public static string KeepOrReplaceQuestion(string statedSource, string sourceName, int letterEntries, int lettersResolved, int markEntries, int marksResolved)
    {
        int bar = (statedSource ?? "").IndexOf('|');
        string statedName = bar > 0 ? statedSource.Substring(0, bar).Trim() : (statedSource ?? "").Trim();
        string origin = statedName.Length > 0 ? "were written from '" + statedName + "'" : "were written before the source was recorded";
        var fits = new List<string>();
        if (letterEntries > 0) fits.Add(lettersResolved + " of " + letterEntries + " group letter(s)");
        if (markEntries > 0) fits.Add(marksResolved + " of " + markEntries + " mark(s) (Delete)");
        return "The sidecars beside this output " + origin + ", and this cut is from '" + (sourceName ?? "").Trim() + "'.\n\n"
             + "Of what is saved there, " + string.Join(" and ", fits) + " still name a part of the new output.\n\n"
             + "A new cut can reuse old names for different pieces. Keep the name matches, or replace them with what this source hands down?";
    }

    // Count candidate rows before trying to place them, including Delete marks that resolve to neither output.
    public static int CountSavedOutputEntries(IEnumerable<string> lines, bool marks) => lines.Count(raw =>
    {
        string line = raw.Trim();
        if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) return false;
        if (!marks) return true;
        int bar = line.IndexOf('|');
        return bar > 0 && line.Substring(0, bar).Trim() == "X" && line.Substring(bar + 1).Trim().Length > 0;
    });

    /// Only Delete marks travel from the previous output. Split and Tear are handed down from the current source.
    public static Dictionary<int, string> OnlyDeleteMarks(IDictionary<int, string> marks) =>
        (marks ?? new Dictionary<int, string>()).Where(kv => kv.Value == "X").ToDictionary(kv => kv.Key, kv => kv.Value);

    public static string SidecarLine(string letter, string name, int nodeIndex) =>
        letter + "|" + nodeIndex.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + name;

    /// <param name="rows">(node index, node name) per Workshop row.</param>
    /// <returns>letter by node index; lines that could not be placed are described in <paramref name="refused"/>.</returns>
    public static Dictionary<int, string> ResolveFuseSidecar(IEnumerable<string> lines, IList<KeyValuePair<int, string>> rows, List<string> refused)
    {
        var result = new Dictionary<int, string>();
        var nameAt = new Dictionary<int, string>();
        var countByName = new Dictionary<string, int>(StringComparer.Ordinal);
        var indexByName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<int, string> r in rows)
        {
            nameAt[r.Key] = r.Value;
            if (r.Value == null) continue;
            countByName[r.Value] = countByName.TryGetValue(r.Value, out int c) ? c + 1 : 1;
            indexByName[r.Value] = r.Key;
        }
        if (lines == null) return result;
        int UniqueRow(string name) => name != null && countByName.TryGetValue(name, out int n) && n == 1 ? indexByName[name] : -1;
        int RowAt(int index, string name) => index >= 0 && name != null && nameAt.TryGetValue(index, out string at) && at == name ? index : -1;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        bool v2 = false;
        foreach (string raw in lines)
        {
            string line = raw?.Trim();
            if (string.IsNullOrEmpty(line)) continue;
            if (line.StartsWith("#", StringComparison.Ordinal)) { if (line == SidecarHeader) v2 = true; continue; }
            int firstBar = line.IndexOf('|');
            if (firstBar <= 0) continue;
            string letter = line.Substring(0, firstBar).Trim();
            if (letter.Length != 1 || letter[0] < 'A' || letter[0] > 'Z') continue;   // A–Z since 2026-09-16 (was A–H)
            string remainder = line.Substring(firstBar + 1);
            if (remainder.Trim().Length == 0) continue;
            if (v2)
            {
                int secondBar = remainder.IndexOf('|');
                if (secondBar <= 0 || !int.TryParse(remainder.Substring(0, secondBar).Trim(), System.Globalization.NumberStyles.Integer, inv, out int index)) continue;
                string name = remainder.Substring(secondBar + 1).Trim();
                if (name.Length == 0) continue;
                int target = RowAt(index, name); if (target < 0) target = UniqueRow(name);
                if (target >= 0) { result[target] = letter; continue; }
                refused?.Add(countByName.TryGetValue(name, out int n) && n > 1
                    ? "'" + name + "' names " + n + " parts and node " + index.ToString(inv) + " is not one of them — mark them by hand"
                    : "'" + name + "' is not in this file");
                continue;
            }
            // legacy layouts: the name in the middle. Reading 1: "<name>|<index>" split at the last bar; reading 2:
            // the whole remainder is the name. The index settles it when the row there carries the name; otherwise
            // each reading may find a unique part, and two different parts is an ambiguity, not a choice.
            remainder = remainder.Trim();
            int lastBar = remainder.LastIndexOf('|');
            int legacyIndex = -1; string mid = null;
            if (lastBar > 0 && int.TryParse(remainder.Substring(lastBar + 1).Trim(), System.Globalization.NumberStyles.Integer, inv, out int parsed))
            { legacyIndex = parsed; mid = remainder.Substring(0, lastBar).Trim(); }
            int byIndex = RowAt(legacyIndex, mid);
            if (byIndex >= 0 && UniqueRow(remainder) < 0) { result[byIndex] = letter; continue; }
            int byMid = mid != null ? UniqueRow(mid) : -1, byWhole = UniqueRow(remainder);
            var fits = new List<int>(); foreach (int t in new[] { byIndex, byMid, byWhole }) if (t >= 0 && !fits.Contains(t)) fits.Add(t);
            if (fits.Count == 1) { result[fits[0]] = letter; continue; }
            if (fits.Count > 1) { refused?.Add("'" + line + "' fits " + fits.Count + " different parts (an old-format line whose name may end in '|<number>') — mark them by hand"); continue; }
            string shown = mid ?? remainder; int cnt = 0; countByName.TryGetValue(shown, out cnt);
            refused?.Add(cnt > 1
                ? "'" + shown + "' names " + cnt + " parts and node " + (legacyIndex < 0 ? "(none given)" : legacyIndex.ToString(inv)) + " is not one of them — mark them by hand"
                : "'" + shown + "' is not in this file");
        }
        return result;
    }

    // The FUSE REPORT (2026-09-16): the per-group evidence (summary, largest islands, warnings, every stitched
    // candidate's numbers) went into the Workshop's status box as one wall of text — 711 parts in six groups made it
    // unreadable ("some report export would be more useful"). The status keeps one line per group; this file, written
    // beside the output GLB as <output>.fuse-report.txt, holds everything, one item per line, greppable.
    public sealed class FuseGroupReport
    {
        public string Letter; public IList<string> PartNames; public IList<string> Details; public IList<string> Warnings; public bool Changed;
        public IList<string> Islands;   // EVERY island's verdict (Details carries the largest six for the status) — review of 0097bd5
    }

    /// <summary>
    /// The first lines of the Fuser's status when a non-zero weld took the detail out of groups (2026-11-24, RSS
    /// Centurion: the dial stood at 2.288‰ under the preview, three groups came out as shards or not at all, and the
    /// only trace was a "collapsed" count inside a 29 MB report). Null when no group was damaged. One entry per
    /// damaged group: its letter, the faces flattened to nothing, and the face and part counts with area at dial 0.
    /// The surface and part losses are measured against the dial-0 fuse.
    /// </summary>
    public static string WeldDamageSummary(double weldPermille, IList<(string letter, int flattened, int faces, double before, double after, int partsGone, int parts)> damaged)
    {
        if (damaged == null || damaged.Count == 0) return null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var sb = new System.Text.StringBuilder();
        sb.Append("⚠ WELD DAMAGE IN ").Append(damaged.Count).Append(damaged.Count == 1 ? " GROUP" : " GROUPS").Append(": the weld dial is at ")
          .Append(WeldText(weldPermille)).Append("‰, not 0. Unless you raised it to close gaps, set \"Fuse — weld seams closer than\" (below the preview) to 0 and Fuse again.\n");
        // The worst first, and six at most: the Centurion had twenty, and the status box is for the one thing to do next
        // (the report file carries every group's own warning line). Worst = the smaller of the surface kept and the faces
        // kept: a group stretched into shards keeps its surface (the Centurion's U: 91% kept, 87% of its faces flat) and
        // sorted LAST by surface alone (review of the first cut).
        const int shown = 6;
        double Kept((string letter, int flattened, int faces, double before, double after, int partsGone, int parts) d)
            => Math.Min(d.before > 0 ? d.after / d.before : 1.0, d.faces > 0 ? 1.0 - (double)d.flattened / d.faces : 1.0);
        foreach (var d in damaged.OrderBy(Kept).Take(shown))
        {
            sb.Append("   ⊕").Append(d.letter).Append(": ").Append(d.flattened.ToString("N0", inv)).Append(" of ").Append(d.faces.ToString("N0", inv))
              .Append(" faces flattened to nothing, ").Append((d.before > 0 ? 100.0 * d.after / d.before : 100.0).ToString("0.#", inv)).Append("% of its surface kept");
            if (d.partsGone > 0) sb.Append(", ").Append(d.partsGone.ToString("N0", inv)).Append(" of ").Append(d.parts.ToString("N0", inv)).Append(d.parts == 1 ? " part" : " parts").Append(" mostly gone");
            sb.Append('\n');
        }
        if (damaged.Count > shown) sb.Append("   … and ").Append(damaged.Count - shown).Append(" more (each group's line is in the report)\n");
        return sb.ToString();
    }

    /// <summary>
    /// The lines of the Fuser's status that say "tick Check mirrored parts" (2026-11-24, RSS Centurion: the casemate
    /// walls were solid in the Fuser's preview, which draws the source as stored, and see-through in the Vehicle Lab;
    /// the fuse had said so in the console and in the report, for two groups of the eighteen concerned). Null when no
    /// group needs it. One entry per group: its letter, and the mirrored parts and faces STILL reversed in what the fuse
    /// wrote - not the parts it reversed, many of which its winding passes turn back by themselves (review of the first
    /// cut: two closed boxes were announced as see-through in an output the box would not have changed by a byte).
    /// </summary>
    public static string MirroredCheckSummary(IList<(string letter, int parts, int faces)> groups)
    {
        if (groups == null || groups.Count == 0) return null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        int parts = groups.Sum(g => g.parts), faces = groups.Sum(g => g.faces);
        var sb = new System.Text.StringBuilder();
        sb.Append("⚠ MIRRORED PARTS STILL REVERSED IN ").Append(groups.Count).Append(groups.Count == 1 ? " GROUP" : " GROUPS").Append(" (")
          .Append(faces.ToString("N0", inv)).Append(faces == 1 ? " face" : " faces").Append(", ").Append(parts.ToString("N0", inv)).Append(parts == 1 ? " part" : " parts").Append(" mostly reversed")
          .Append("): this file stores its mirrored parts already facing outward, the fuse reversed them as glTF asks, and these were not turned back. They face inward: see-through in the Vehicle Lab and in game, ")
          .Append("while the preview here draws the source and looks right. Try \"Check mirrored parts\" and Fuse again.\n   ");
        const int shown = 12;
        sb.Append(string.Join("  ", groups.OrderByDescending(g => g.faces).ThenBy(g => g.letter, StringComparer.Ordinal).Take(shown).Select(g => "⊕" + g.letter + "×" + g.faces.ToString(inv))));
        if (groups.Count > shown) sb.Append("  … and ").Append(groups.Count - shown).Append(" more");
        return sb.Append('\n').ToString();
    }

    /// <summary>
    /// The lines of the Fuser's status for a run that fused skinned parts (2026-12-27, a WW1 anti-tank gun whose every
    /// part is bound to the model's skeleton; until then the fuse refused them). Null when no group took one. One entry
    /// per group that did: its letter, how many of its parts were skinned, and how far the skeleton holds them from
    /// where the preview draws them (0 = the same place). Not a warning: the shells are sound. The lines say what
    /// changed about them - they are static - and, when the skeleton does not stand in its bind pose, that the preview
    /// draws a skinned part somewhere else than the shell was written (GlbDisconnectedParts.Skin.cs).
    /// </summary>
    public static string SkinnedFuseSummary(IList<(string letter, int parts, double moved)> groups)
    {
        if (groups == null || groups.Count == 0) return null;
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        int parts = groups.Sum(g => g.parts); double moved = groups.Max(g => g.moved); bool one = groups.Count == 1;
        var sb = new System.Text.StringBuilder();
        sb.Append(parts.ToString("N0", inv)).Append(parts == 1 ? " skinned part" : " skinned parts").Append(" fused in ").Append(groups.Count).Append(one ? " group" : " groups")
          .Append(", in the pose the model's skeleton holds them (what a glTF viewer shows)");
        if (moved > 0)
            sb.Append(": up to ").Append(moved.ToString("0.####", inv)).Append(" from where this preview draws them. The preview draws a skinned part unposed, so after a Probe of the output a shell and a skinned part left unfused look that far apart here; they are not");
        else sb.Append(", which is where this preview draws them");
        sb.Append(". ").Append(one ? "The shell is a static part" : "The shells are static parts").Append(": the model's own skeleton and animation no longer move ").Append(one ? "it" : "them").Append(".\n   ");
        const int shown = 12;
        sb.Append(string.Join("  ", groups.OrderBy(g => g.letter, StringComparer.Ordinal).Take(shown).Select(g => "⊕" + g.letter + "×" + g.parts.ToString(inv))));
        if (groups.Count > shown) sb.Append("  … and ").Append(groups.Count - shown).Append(" more");
        return sb.Append('\n').ToString();
    }

    /// <summary>
    /// The weld dial as text: three decimals, and as many as it takes for a dial typed smaller than that — "0‰, not 0"
    /// was what 0.0004 printed (review of the first cut).
    /// </summary>
    public static string WeldText(double permille)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        string text = permille.ToString("0.###", inv);
        if (text != "0" || !(permille > 0)) return text;
        text = permille.ToString("0.############", inv);
        return text != "0" ? text : permille.ToString("G2", inv);
    }

    public static string FuseReport(string sourcePath, string outputPath, double weldPermille, IList<FuseGroupReport> groups)
    {
        var sb = new System.Text.StringBuilder();
        sb.Append("Model Workshop fuse report\n");
        sb.Append("source: ").Append(sourcePath).Append('\n');
        sb.Append("output: ").Append(outputPath).Append('\n');
        sb.Append("weld: ").Append(WeldText(weldPermille)).Append(" permille of each group's own length (parts the Cutter's Split cut from one mesh: of that mesh)\n");
        sb.Append("groups: ").Append(groups.Count).Append('\n');
        foreach (FuseGroupReport g in groups)
        {
            sb.Append('\n').Append("== group ").Append(g.Letter).Append(" — ").Append(g.PartNames.Count).Append(" part(s)").Append(g.Changed ? "" : " — NOTHING FUSED").Append('\n');
            sb.Append("parts: ").Append(string.Join(", ", g.PartNames)).Append('\n');
            foreach (string w in g.Warnings) sb.Append("WARNING: ").Append(w).Append('\n');
            foreach (string d in g.Details)
            {
                if (g.Islands != null && d.StartsWith("largest islands", StringComparison.Ordinal)) continue;   // the complete list follows instead

                // the "largest islands: a; b; c" and "stitched parts: a; b; c" lines become one item per line
                int colon = d.IndexOf(": ", StringComparison.Ordinal);
                if (colon > 0 && (d.StartsWith("largest islands", StringComparison.Ordinal) || d.StartsWith("stitched parts", StringComparison.Ordinal)))
                {
                    sb.Append(d.Substring(0, colon)).Append(":\n");
                    foreach (string item in d.Substring(colon + 2).Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries)) sb.Append("  ").Append(item).Append('\n');
                }
                else sb.Append(d).Append('\n');
            }
            if (g.Islands != null)
            {
                sb.Append("islands (").Append(g.Islands.Count).Append(", largest first):\n");
                foreach (string line in g.Islands) sb.Append("  ").Append(line).Append('\n');
            }
        }
        return sb.ToString();
    }

    // A SPLIT or CUT output keeps every node but the split part's mesh moves into new child nodes (_Part_NNN, _CutA/_CutB),
    // and the parent, meshless, is no longer a row — so its letter resolved to nothing (review of 0097bd5). The letter
    // passes to every mesh-carrying descendant of a marked node; a marked node that still has a mesh keeps its own.
    // `parts`: (node index, parent index or -1) of every mesh-carrying node in the OUTPUT; `letters`: by node index in
    // the source (indices survive a split/cut: nodes are only appended). Returns letters by output node index.
    /// <param name="meshNodes">the nodes to report (mesh-carrying); null = every node in <paramref name="parts"/>. The parent walk uses every entry of <paramref name="parts"/>, meshless ancestors included.</param>
    /// <param name="firstNewNode">the source's node count: a split/cut only APPENDS nodes, so every index at or past it was created by the
    /// operation and inherits the nearest marked ancestor's letter; a node that existed before keeps exactly its own letter, marked or not
    /// (review of 26b4571: a marked hull's unmarked child prop must not join the hull's group because the hull was split).</param>
    public static Dictionary<int, string> TransferLetters(IDictionary<int, string> letters, IEnumerable<KeyValuePair<int, int>> parts, ICollection<int> meshNodes, int firstNewNode)
    {
        var parentOf = new Dictionary<int, int>(); foreach (KeyValuePair<int, int> kv in parts) parentOf[kv.Key] = kv.Value;
        var result = new Dictionary<int, string>();
        foreach (KeyValuePair<int, int> kv in parts)
        {
            if (meshNodes != null && !meshNodes.Contains(kv.Key)) continue;
            if (kv.Key < firstNewNode)
            {   // existed before: its own letter or nothing
                if (letters.TryGetValue(kv.Key, out string own) && !string.IsNullOrEmpty(own)) result[kv.Key] = own;
                continue;
            }
            // created by the operation: walk up through the nodes it created to the FIRST ORIGINAL node — the part that
            // was split or cut — and take its letter or its lack of one. Never further: an unmarked prop split under a
            // marked hull must not hand the hull's letter to its pieces (review of 4caf027).
            int node = kv.Key; var seen = new HashSet<int>();
            while (node >= 0 && seen.Add(node))
            {
                if (node < firstNewNode)
                {
                    if (letters.TryGetValue(node, out string letter) && !string.IsNullOrEmpty(letter)) result[kv.Key] = letter;
                    break;
                }
                node = parentOf.TryGetValue(node, out int up) ? up : -1;
            }
        }
        return result;
    }

    // OUTPUT NAMES THAT CHAIN (2026-09-16, user: "should a cut automatically create a cut postfix?"): a cut's output
    // defaults to <source>_cut.glb, and cutting THAT output again goes to _cut2, _cut3 … instead of refusing (output ==
    // source) or overwriting. Same for _split. Any other name just gets the suffix appended.
    // THE HIGHLIGHT AFTER A ROW LEAVES A FILTERED LIST (2026-09-18, user: "when I change the group so that it disappears
    // from the list, it should select the next item rather than the first"): the row after it, the row before it at the
    // end of the list, nothing when it was alone. The Vehicle Lab's sweep idiom, shared with the Workshop.
    public static int NextHighlight(int idx, int count)
    {
        if (idx < 0 || idx >= count) return -1;
        if (idx + 1 < count) return idx + 1;
        return idx - 1;   // -1 when the list held only this row
    }

    // THE SCROLL THAT KEEPS A ROW IN VIEW (2026-09-25, user: "when you have selected a part while a filter is active,
    // and then disable the filter, I expect the selected part to remain selected and in the window"): the highlight did
    // survive a filter change, but the list kept its old scroll offset over a differently ordered list, so the
    // highlighted row landed anywhere. The ↑/↓ keys already scrolled by the rows' measured rects; the same arithmetic,
    // pure: a row above the view scrolls to sit a margin below the top, one below the view a margin above the bottom,
    // one already in view leaves the scroll alone. Rect and scroll are in list-content space.
    public static float RevealScroll(float rowMin, float rowMax, float scrollY, float viewHeight, float margin = 8f)
    {
        if (rowMin < scrollY + margin) return Math.Max(0f, rowMin - margin);
        if (rowMax > scrollY + viewHeight - margin) return Math.Max(0f, rowMax - viewHeight + margin);
        return scrollY;
    }

    // THE MIRROR OF A PART (2026-09-18, user: "a button to find the mirror item"): the SS Romanic's port fittings are
    // separate nodes under a mirrored chain, and marking one letter per side meant hunting every twin by eye. A twin is
    // the part whose world box is this part's box reflected across the model's centreline: every bound within 3 % of
    // the part's largest dimension. The two sides are often remodelled rather than instanced (Object_6 has 1,262
    // triangles, its twin 1,274), so geometry never enters — only the box. Among several matches (stacked copies of one
    // fitting) the closest box wins, then the closest triangle count. A part that is its own reflection (a keel on the
    // centreline) has no twin: -1 with selfSymmetric set. Unmeasured parts (null boxes) are skipped.
    public static int FindMirror(IList<float[]> mins, IList<float[]> maxs, IList<int> tris, int index, int sideAxis, float centre, out bool selfSymmetric)
    {
        selfSymmetric = false;
        if (index < 0 || index >= mins.Count || mins[index] == null || maxs[index] == null) return -1;
        float[] lo = mins[index], hi = maxs[index];
        float dim = Math.Max(hi[0] - lo[0], Math.Max(hi[1] - lo[1], hi[2] - lo[2]));
        float tol = Math.Max(0.03f * dim, 1e-4f);
        var rlo = (float[])lo.Clone(); var rhi = (float[])hi.Clone();
        rlo[sideAxis] = 2f * centre - hi[sideAxis]; rhi[sideAxis] = 2f * centre - lo[sideAxis];   // the reflected box
        float Score(float[] a, float[] b)
        {
            float worst = 0f;
            for (int c = 0; c < 3; c++) { worst = Math.Max(worst, Math.Abs(a[c] - rlo[c])); worst = Math.Max(worst, Math.Abs(b[c] - rhi[c])); }
            return worst;
        }
        selfSymmetric = Score(lo, hi) <= tol;
        int best = -1; float bestScore = float.PositiveInfinity; int bestTriGap = int.MaxValue;
        for (int i = 0; i < mins.Count; i++)
        {
            if (i == index || mins[i] == null || maxs[i] == null) continue;
            float sc = Score(mins[i], maxs[i]);
            if (sc > tol) continue;
            int gap = Math.Abs(tris[i] - tris[index]);
            bool closer = sc < bestScore - 1e-6f || (Math.Abs(sc - bestScore) <= 1e-6f && gap < bestTriGap);
            if (closer) { best = i; bestScore = sc; bestTriGap = gap; }
        }
        if (best >= 0) selfSymmetric = false;
        return best;
    }

    // The centreline to mirror across, VOTED by the pairs themselves: every two parts with the same box extents and the
    // same position on the other two axes are a candidate mirrored pair, and the midpoint of their side centres is where
    // the centreline would have to be; the cluster of midpoints (within 1 % of the model's side extent) that mirrors the
    // most DISTINCT parts wins. The median of all part centres was the first rule and a review broke it with four parts:
    // a pair at -5/+5, a keel at 0 and one stray fitting at 30.5 gave a median of 2.5 and the exact pair was missed.
    // Counting pairs was the second, and four identical fittings clustered on one side (six pairs among them) outvoted
    // three genuine pairs (three); a part now counts once per cluster however many partners it has there. Nothing to
    // vote (no two parts alike): the median, which a lone keel or a symmetric hull still puts on the centreline.
    public static float MirrorCentre(IList<float[]> mins, IList<float[]> maxs, int sideAxis)
    {
        var idx = new List<int>();
        for (int i = 0; i < mins.Count; i++) if (mins[i] != null && maxs[i] != null) idx.Add(i);
        if (idx.Count == 0) return 0f;
        float lo = float.PositiveInfinity, hi = float.NegativeInfinity;
        foreach (int i in idx) { lo = Math.Min(lo, mins[i][sideAxis]); hi = Math.Max(hi, maxs[i][sideAxis]); }
        float window = Math.Max(0.01f * (hi - lo), 1e-4f);
        var mids = new List<KeyValuePair<float, long>>();   // midpoint, and the pair (i << 32 | j) that voted it
        for (int a = 0; a < idx.Count; a++)
        {
            int i = idx[a]; float[] li = mins[i], hi_ = maxs[i];
            float dim = Math.Max(hi_[0] - li[0], Math.Max(hi_[1] - li[1], hi_[2] - li[2]));
            float tol = Math.Max(0.03f * dim, 1e-4f);
            for (int b = a + 1; b < idx.Count; b++)
            {
                int j = idx[b]; float[] lj = mins[j], hj = maxs[j];
                bool alike = true;
                for (int c = 0; c < 3 && alike; c++)
                {
                    if (Math.Abs((hj[c] - lj[c]) - (hi_[c] - li[c])) > tol) alike = false;                 // same extents
                    else if (c != sideAxis && (Math.Abs(lj[c] - li[c]) > tol || Math.Abs(hj[c] - hi_[c]) > tol)) alike = false;   // same place across the other axes
                }
                if (alike) mids.Add(new KeyValuePair<float, long>(0.25f * (li[sideAxis] + hi_[sideAxis] + lj[sideAxis] + hj[sideAxis]), ((long)i << 32) | (uint)j));
            }
        }
        if (mids.Count == 0)
        {
            var cs = new List<float>(); foreach (int i in idx) cs.Add(0.5f * (mins[i][sideAxis] + maxs[i][sideAxis]));
            cs.Sort();
            return cs.Count % 2 == 1 ? cs[cs.Count / 2] : 0.5f * (cs[cs.Count / 2 - 1] + cs[cs.Count / 2]);
        }
        mids.Sort((x, y) => x.Key.CompareTo(y.Key));
        // slide a window over the sorted midpoints, counting the DISTINCT parts in it (a part enters when its first pair
        // enters and leaves when its last pair leaves); the window mirroring the most parts wins
        var inWindow = new Dictionary<int, int>();
        int bestStart = 0, bestEnd = 0, bestParts = 0, e2 = 0;
        for (int s0 = 0; s0 < mids.Count; s0++)
        {
            while (e2 < mids.Count && mids[e2].Key - mids[s0].Key <= window)
            {
                long pk = mids[e2].Value; int pi = (int)(pk >> 32), pj = (int)(pk & 0xffffffffL);
                inWindow[pi] = inWindow.TryGetValue(pi, out int ci) ? ci + 1 : 1; inWindow[pj] = inWindow.TryGetValue(pj, out int cj) ? cj + 1 : 1;
                e2++;
            }
            if (inWindow.Count > bestParts) { bestParts = inWindow.Count; bestStart = s0; bestEnd = e2; }
            long qk = mids[s0].Value; int qi = (int)(qk >> 32), qj = (int)(qk & 0xffffffffL);
            if (--inWindow[qi] == 0) inWindow.Remove(qi);
            if (--inWindow[qj] == 0) inWindow.Remove(qj);
        }
        return mids[(bestStart + bestEnd) / 2].Key;   // the window's MEDIAN: exact mirrors vote exactly, a near-copy on the same side only nudges a mean
    }

    // THE SIDECAR OF A FUSED OUTPUT (review of PR #63: "the Fuser -> Splitter handoff loses group letters"): every group that
    // fused is now ONE shell, and the shell carries the group's letter under its own node index; a group that produced
    // nothing keeps its parts' lines unchanged (the fuse never renumbers nodes). So a fused output opened in the Splitter
    // still knows its groups: a cut shell's pieces inherit the letter, and the Fuser welds them back if asked.
    public static List<string> FusedOutputSidecarLines(IEnumerable<KeyValuePair<string, IList<KeyValuePair<int, string>>>> groups, IDictionary<string, KeyValuePair<int, string>> fusedNodeByLetter)
    {
        var lines = new List<string>();
        foreach (KeyValuePair<string, IList<KeyValuePair<int, string>>> g in groups)
        {
            if (fusedNodeByLetter.TryGetValue(g.Key, out KeyValuePair<int, string> shell) && shell.Key >= 0) lines.Add(SidecarLine(g.Key, shell.Value, shell.Key));
            else foreach (KeyValuePair<int, string> part in g.Value) if (!string.IsNullOrEmpty(part.Value)) lines.Add(SidecarLine(g.Key, part.Value, part.Key));
        }
        return lines;
    }

    public static string NextOutputName(string baseName, string suffix)
    {
        if (string.IsNullOrEmpty(baseName)) return baseName;
        int at = baseName.LastIndexOf(suffix, StringComparison.OrdinalIgnoreCase);
        if (at >= 0)
        {
            string tail = baseName.Substring(at + suffix.Length);
            if (tail.Length == 0) return baseName + "2";
            if (int.TryParse(tail, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n))
                return baseName.Substring(0, at) + suffix + (n + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        return baseName + suffix;
    }

    // MERGE-DISTANCE FIELD (2026-11-26): the Cutter's "Merge closer than (%)" takes decimals. The slider runs on a
    // square-root scale so the useful low end (0-1 %) gets about a third of the track, and a dragged value snaps to
    // 0.01 %; a typed value accepts a dot OR a comma as the decimal mark and keeps three decimals. Both clamp to
    // [0, MergePctMax].
    public const float MergePctMax = 10f;
    public static float MergePctToSlider(float pct) => (float)Math.Sqrt(Math.Max(0f, Math.Min(MergePctMax, pct)));
    public static float MergePctFromSlider(float s)
    {
        double pct = (double)s * s;
        return (float)Math.Max(0.0, Math.Min(MergePctMax, Math.Round(pct * 100.0, MidpointRounding.AwayFromZero) / 100.0));
    }
    public static string MergePctText(float pct) => pct.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    // THE CUTTER'S ROWS ACROSS A SCRIPT RELOAD (user 2026-11-26: "fix the skipped rows after reload"). Unity's serializer
    // has no null: a null string comes back as "" and a null array as an empty one. A row's `blocked` (null = the part can
    // be split) then read as a reason, so EVERY row said "skipped" and lost its Split box until the next Probe; a row
    // with no bounding box (min/max null = unmeasured) came back with empty arrays that the size code indexes. So a
    // reason is never empty while the window holds it (AnalyzerReason), and a restored row maps "" back to null
    // (RestoredReason) and anything but three floats back to "unmeasured" (RestoredBox).
    public const string UnnamedAnalyzerReason = "the analyzer gave no reason";
    public static string AnalyzerReason(string blocked) => blocked == null ? null : blocked.Length > 0 ? blocked : UnnamedAnalyzerReason;
    public static string RestoredReason(string blocked) => string.IsNullOrEmpty(blocked) ? null : blocked;
    // Analyze gives missing GLB names a "node N" display name. Explicitly empty names keep their empty display name
    // and must still count as namesakes when a legacy sidecar is checked for ambiguity.
    public static string RestoredFileName(string fileName, string displayName) =>
        fileName == "" && displayName != "" ? null : fileName;
    public static float[] RestoredBox(float[] corner) => corner != null && corner.Length == 3 ? corner : null;
    /// null = not a number (the field keeps its old value).
    public static float? ParseMergePct(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string t = text.Trim().TrimEnd('%').Trim().Replace(',', '.');
        if (!double.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double v)
            || double.IsNaN(v) || double.IsInfinity(v)) return null;
        return (float)Math.Max(0.0, Math.Min(MergePctMax, Math.Round(v * 1000.0, MidpointRounding.AwayFromZero) / 1000.0));
    }
}

// BAKE TESTS' GOLDEN RULES (2026-09-25, user: "could you add fuse and split and extra generate test to the bake test"):
// the pure half of the Model Workshop and Vehicle Lab rows in Tools > HAF > Bake Tests - what a rig run's snapshot is,
// how two snapshots compare, which recipes are the representatives - so the part that DECIDES is unit-tested and the
// Unity-facing part (WorkshopGateTest, VehicleLabGateTest) only runs and reports.
public static class BakeGoldenRules
{
    /// The deterministic lines of a Vehicle Lab rig run: every line the script prints starting "VEHICLE" except the
    /// timing lines, with the output path cut off the RIG DONE line (the Bake Tests write to a throwaway path).
    /// Trailing whitespace and CR dropped. Never null.
    public static string[] LabSnapshotLines(string stdout)
    {
        var keep = new List<string>();
        foreach (string raw in (stdout ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.TrimEnd();
            if (!line.StartsWith("VEHICLE", StringComparison.Ordinal) || line.StartsWith("VEHICLE timing:", StringComparison.Ordinal)) continue;
            if (line.StartsWith("VEHICLE RIG DONE", StringComparison.Ordinal))
            {
                int arrow = line.LastIndexOf(" -> ", StringComparison.Ordinal);
                if (arrow > 0) line = line.Substring(0, arrow);
            }
            keep.Add(line);
        }
        return keep.ToArray();
    }

    /// The bone total from "VEHICLE armature: N bones total ...", or -1 when no such line is there.
    public static int ArmatureBones(IEnumerable<string> lines)
    {
        foreach (string line in lines ?? new string[0])
        {
            var m = System.Text.RegularExpressions.Regex.Match(line ?? "", @"^VEHICLE armature: (\d+) bones");
            if (m.Success && int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int n)) return n;
        }
        return -1;
    }

    /// null when the two snapshots are the same lines (trailing whitespace, CR and empty lines ignored); otherwise one
    /// sentence naming the FIRST difference - its line number, the expected and the actual text - and the line-count
    /// delta when the two differ in length.
    public static string Diff(IEnumerable<string> golden, IEnumerable<string> got)
    {
        var g = Norm(golden); var t = Norm(got);
        string counts = g.Count != t.Count ? $" ({g.Count} golden line(s), {t.Count} now)" : "";
        int n = Math.Min(g.Count, t.Count);
        for (int i = 0; i < n; i++)
            if (g[i] != t[i]) return $"line {i + 1}: expected '{g[i]}' but got '{t[i]}'" + counts;
        if (g.Count > t.Count) return $"line {n + 1}: expected '{g[n]}' but the run ended" + counts;
        if (t.Count > g.Count) return $"line {n + 1}: unexpected '{t[n]}'" + counts;
        return null;
    }
    static List<string> Norm(IEnumerable<string> lines) =>
        (lines ?? new string[0]).Select(l => (l ?? "").TrimEnd('\r', ' ', '\t')).Where(l => l.Length > 0).ToList();

    /// The Workshop row's fuse group: the parts (index, triangles) that FIT a triangle budget, largest first - a part
    /// over the remaining budget is skipped and the smaller ones still fill it, so the group has several parts
    /// whenever several fit (review of PR #90: taking the first part regardless made a single-part fuse of any hull
    /// over the budget, and could take far longer than advertised). When no part fits at all, the smallest one alone.
    /// A multi-part group whenever ANY two parts fit together (second review: 100/90/60 at a budget of 150 picked the
    /// 100 alone while 90+60 was a two-part fuse inside the budget): when the largest-first fill ends with one part,
    /// the largest pair that fits seeds the group and the rest fill in.
    public static List<int> FuseSelection(IEnumerable<KeyValuePair<int, int>> partsByIndexAndTriangles, int budget)
    {
        var sorted = (partsByIndexAndTriangles ?? new KeyValuePair<int, int>[0]).OrderByDescending(p => p.Value).ThenBy(p => p.Key).ToList();
        List<int> Fill(IList<KeyValuePair<int, int>> seed)
        {
            var picked = seed.Select(p => p.Key).ToList(); long sum = seed.Sum(p => (long)p.Value);
            foreach (var p in sorted)
                if (!picked.Contains(p.Key) && sum + p.Value <= budget) { picked.Add(p.Key); sum += p.Value; }
            return picked;
        }
        var result = Fill(new KeyValuePair<int, int>[0]);
        if (result.Count < 2 && sorted.Count > 1)
            for (int i = 0; i < sorted.Count && result.Count < 2; i++)
                for (int j = i + 1; j < sorted.Count; j++)
                    if ((long)sorted[i].Value + sorted[j].Value <= budget) { result = Fill(new[] { sorted[i], sorted[j] }); break; }
        if (result.Count == 0 && sorted.Count > 0) result.Add(sorted[sorted.Count - 1].Key);   // nothing fits: the smallest alone
        return result;
    }

    /// The Vehicle Lab rows' REPRESENTATIVE recipes: for each feature, in this order - oars, a gun, wheels, sails, a
    /// rotor (main or tail), tracks - the first recipe (in the given order) marking it that is not already picked.
    /// `rolesOf` gives the role names a recipe marks (VehicleLabWindow.ReadRecipe).
    public static List<string> Representatives(IEnumerable<string> recipes, Func<string, ISet<string>> rolesOf)
    {
        var order = (recipes ?? new string[0]).ToList();
        var roles = order.ToDictionary(r => r, r => rolesOf(r) ?? new HashSet<string>());
        var picked = new List<string>();
        foreach (var feature in new[] { new[] { "Oar" }, new[] { "Gun" }, new[] { "Wheel" }, new[] { "Sail" }, new[] { "Rotor", "TailRotor" }, new[] { "Caterpillar" } })
        {
            string hit = order.FirstOrDefault(r => !picked.Contains(r) && feature.Any(f => roles[r].Contains(f)));
            if (hit != null) picked.Add(hit);
        }
        return picked;
    }

    // ---- GOLDEN PROVENANCE (2026-10-12). The 2026-10-10 Bake Tests run was red on eleven goldens, and the goldens were
    // then rewritten by hand to the failing values with no run after them: nothing could tell a blessed line from an
    // edited one, nor whether the SOURCE had moved under the golden or the code had. A golden now starts with one
    // header line - when it was captured, at which editor commit, a hash of every input the run depended on, and a
    // checksum of its own lines. Judge reads the header first: a checksum that does not match is an edit outside a
    // run (named, a FAIL); an input hash that does not match says the golden is stale by input, not by code; a golden
    // without a header is legacy - compared as before, and given a header the first time a run matches it.
    public const string HeaderMark = "# golden ";

    public sealed class GoldenHeader
    {
        public string Captured;   // "2026-10-12 14:03" (UTC)
        public string Editor;     // the editor package's git commit, short, or "unknown"
        public string Sum;        // Checksum(body) when it was written
        public readonly Dictionary<string, string> Inputs = new Dictionary<string, string>(StringComparer.Ordinal);   // name -> InputHash
    }

    public enum GoldenVerdict { Match, Changed, InputChanged, Edited }

    /// The golden's lines without its header and comments: what a run is compared against.
    public static string[] Body(IEnumerable<string> fileLines) =>
        (fileLines ?? new string[0]).Where(l => l == null || !l.TrimStart().StartsWith("#", StringComparison.Ordinal)).ToArray();

    /// The header of a golden file, or null for a legacy golden (no header line).
    public static GoldenHeader ParseHeader(IEnumerable<string> fileLines)
    {
        string line = (fileLines ?? new string[0]).FirstOrDefault(l => l != null && l.StartsWith(HeaderMark, StringComparison.Ordinal));
        if (line == null) return null;
        var h = new GoldenHeader();
        foreach (string field in line.Substring(HeaderMark.Length).Split(' '))
        {
            int eq = field.IndexOf('=');
            if (eq <= 0) continue;
            string k = field.Substring(0, eq), v = field.Substring(eq + 1);
            if (k == "captured") h.Captured = v.Replace('T', ' ');
            else if (k == "editor") h.Editor = v;
            else if (k == "sum") h.Sum = v;
            else if (k.StartsWith("in.", StringComparison.Ordinal) && k.Length > 3) h.Inputs[k.Substring(3)] = v;
        }
        return h;
    }

    /// FNV-1a 64 over the normalised body (trailing whitespace and empty lines dropped, LF between lines): 16 hex digits.
    public static string Checksum(IEnumerable<string> body)
    {
        ulong h = 14695981039346656037UL;
        foreach (string line in Norm(Body(body)))
        {
            foreach (byte b in System.Text.Encoding.UTF8.GetBytes(line)) { h ^= b; h *= 1099511628211UL; }
            h ^= (byte)'\n'; h *= 1099511628211UL;
        }
        return h.ToString("x16");
    }

    /// A short hash of an input's bytes for the header: the first 16 hex digits of its SHA-256; "-" for none.
    public static string InputHash(byte[] bytes)
    {
        if (bytes == null) return "-";
        using (var sha = System.Security.Cryptography.SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").Substring(0, 16).ToLowerInvariant();
    }

    /// The file to write for a golden captured from `body`: the header line, then the body as normalised.
    public static string[] Compose(IEnumerable<string> body, DateTime capturedUtc, string editor, IDictionary<string, string> inputs)
    {
        var b = Norm(Body(body));
        var sb = new System.Text.StringBuilder(HeaderMark);
        sb.Append("captured=").Append(capturedUtc.ToString("yyyy-MM-ddTHH:mm", System.Globalization.CultureInfo.InvariantCulture));
        sb.Append(" editor=").Append(string.IsNullOrWhiteSpace(editor) ? "unknown" : editor.Trim());
        foreach (var kv in (inputs ?? new Dictionary<string, string>()).OrderBy(k => k.Key, StringComparer.Ordinal))
            sb.Append(" in.").Append(kv.Key).Append('=').Append(string.IsNullOrEmpty(kv.Value) ? "-" : kv.Value);
        sb.Append(" sum=").Append(Checksum(b));
        return new[] { sb.ToString() }.Concat(b).ToArray();
    }

    /// The verdict on a golden file against this run's lines. `inputs` are the hashes of what the run depended on
    /// (the source bytes, the recipe); `legacy` is true for a golden without a header. `reason` names the first
    /// difference and, for a header golden, the capture stamp - the commits since it are the suspects.
    public static GoldenVerdict Judge(IEnumerable<string> goldenFile, IEnumerable<string> got, IDictionary<string, string> inputs,
        out string reason, out bool legacy, bool requireMatchingInputs = false)
    {
        var file = (goldenFile ?? new string[0]).ToList();
        GoldenHeader header = ParseHeader(file); legacy = header == null;
        string[] body = Body(file);
        int markers = file.Count(l => l != null && l.StartsWith("# golden", StringComparison.Ordinal));
        if (markers > 0 && (header == null || markers != 1))
        {
            legacy = false;
            reason = "the golden has a malformed or duplicate provenance header: restore it, or delete it and run again to re-bless";
            return GoldenVerdict.Edited;
        }
        if (header != null && Checksum(body) != header.Sum)
        {
            reason = $"the golden's lines were edited outside a run (checksum {Checksum(body)} on disk, {header.Sum ?? "missing"} when it was captured {header.Captured} at editor {header.Editor}): restore it, or delete it and run again to re-bless";
            return GoldenVerdict.Edited;
        }
        string diff = Diff(body, got);
        if (diff == null && !requireMatchingInputs) { reason = null; return GoldenVerdict.Match; }
        string stamp = legacy ? " (a legacy golden: no capture stamp)" : $" (golden captured {header.Captured} at editor {header.Editor})";
        if (header != null && inputs != null)
            foreach (var kv in inputs.OrderBy(k => k.Key, StringComparer.Ordinal))
                if (header.Inputs.TryGetValue(kv.Key, out string was) && was != "-" && !string.IsNullOrEmpty(kv.Value) && was != kv.Value)
                {
                    string change = $"the {kv.Key} changed since the golden was captured ({was} then, {kv.Value} now){stamp}";
                    reason = diff == null ? change : diff + "; " + change + ": stale by input, not by code";
                    return GoldenVerdict.InputChanged;
                }
        if (diff == null) { reason = null; return GoldenVerdict.Match; }
        reason = diff + stamp;
        return GoldenVerdict.Changed;
    }
}

// ANIMATION LAB RULES (2026-09-26, user: "I have no idea if the elevation axis is the correct one, so in the preview
// could you add a slider that allows me to raise the turret from min to max"): the pure half of the Lab's elevation
// preview - which bone the runtime will elevate, and by how much - so the preview cannot disagree with the game on
// the part that can be reasoned about.
public static class AnimationLabRules
{
    /// The bone the runtime elevates: the Turret bone when one is set, else the Gun (muzzle) bone. NOT trimmed, and
    /// tested with IsNullOrEmpty, exactly as ApplyGunElevation reads them (review of PR #92: trimming here made a name
    /// with a stray space preview as working and fail in the game with "gun bone not found" - the very failure this
    /// preview exists to catch).
    public static string ElevationBoneName(string turretBone, string muzzleBone) =>
        !string.IsNullOrEmpty(turretBone) ? turretBone : (muzzleBone ?? "");

    /// True when a configured bone name only matches once something trims it: the game will not find it.
    public static bool NameNeedsTrimming(string configured) =>
        !string.IsNullOrEmpty(configured) && configured != configured.Trim();

    /// True when a baked bone IS the rig's bone of that name. The bake renames "Gun" to "b012_Gun" — or to "A012_Gun"
    /// on a model with donor sockets, which need every real bone to sort ahead of the donor names (rig_anim.py picks
    /// the letter) — so an exact name or ANY single-letter index prefix counts, and a longer name that merely
    /// CONTAINS the rig name does not. Two review rounds of PR #92 landed here: the substring test accepted
    /// "b005_GunMount", which is what the runtime's first-match rule picks when it sorts first, and "GunTurret";
    /// then a "b"-only prefix refused the socketed "A012_Gun" and withheld a pivot preview that was perfectly valid.
    public static bool IsRigBone(string bakedName, string rigName)
    {
        if (string.IsNullOrEmpty(bakedName) || string.IsNullOrEmpty(rigName)) return false;
        if (string.Equals(bakedName, rigName, StringComparison.OrdinalIgnoreCase)) return true;
        var m = System.Text.RegularExpressions.Regex.Match(bakedName, @"^[A-Za-z]\d+_(.+)$");
        return m.Success && string.Equals(m.Groups[1].Value, rigName, StringComparison.OrdinalIgnoreCase);
    }

    /// The runtime takes the FIRST bone whose name contains the configured one, case-insensitive, walking the
    /// skeleton's bone array - which the conversion sorts by name, and the bake's b###_ prefix makes that the rig's
    /// own order (Patches/UniversalInject.Pose.cs, ApplyGunElevation). The preview must land on the SAME bone, so it
    /// walks the rig's names in ordinal order and takes the first hit. It must NOT prefer an exact match: with
    /// "b005_GunShield" before "b012_Gun", preferring the exact name turned the barrel here and the shield in the
    /// game, which is exactly backwards for a preview meant to prove the configuration (review of PR #92).
    public static string PickElevationBone(IEnumerable<string> boneNames, string configured)
    {
        if (string.IsNullOrEmpty(configured)) return null;
        return (boneNames ?? new string[0]).Where(n => !string.IsNullOrEmpty(n))
            .OrderBy(n => n, StringComparer.Ordinal)
            .FirstOrDefault(n => n.IndexOf(configured, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    /// The angle the runtime writes for a fraction of the configured max: NEGATED, as ApplyGunElevation does (a
    /// positive rotation about the gun bone's pitch axis points the muzzle down in the engine's frame, so a positive
    /// max must apply a negative angle to raise it; a negative max flips, as in the game).
    public static float ElevationAngle(float gunElevMax, float fraction) => -gunElevMax * Math.Min(1f, Math.Max(0f, fraction));

    /// THE GUN'S SPAN, as the RIGGER measured it — parsed from the "VEHICLE GUNSPAN ..." line vehicle_rig.py prints at
    /// Generate and the Vehicle Lab keeps beside the output GLB as &lt;glb&gt;.gun.txt (2026-09-26, review of PR #92; the
    /// editor used to re-derive it and got a different set of vertices and a different rule at the 0.5 default).
    /// Bone-local SOURCE units: the breech and the muzzle relative to the bone's head — so the head, and therefore the
    /// rig's own pivot, is the origin — plus the whole assembly's extent along that direction, which is what lets the
    /// editor recover the bake's scale by measuring the same extent on the baked rig. False when the text is not
    /// that line, or carries a field it cannot read.
    public static bool ParseGunSpan(string text, out string bone, out double[] breech, out double[] muzzle, out double extent)
    {
        bone = null; breech = null; muzzle = null; extent = 0;
        foreach (string raw in (text ?? "").Replace("\r\n", "\n").Split('\n'))
        {
            string line = raw.Trim();
            if (!line.StartsWith("VEHICLE GUNSPAN", StringComparison.Ordinal)) continue;
            string b = SpanField(line, "bone="), br = SpanField(line, "breech="), mz = SpanField(line, "muzzle="), ex = SpanField(line, "extent=");
            if (string.IsNullOrEmpty(b) || !SpanTriple(br, out breech) || !SpanTriple(mz, out muzzle)
                || !SpanNumber(ex, out extent) || extent <= 0 || SpanLength(breech, muzzle) <= 1e-9)
            { bone = null; breech = null; muzzle = null; extent = 0; return false; }
            bone = b;
            return true;
        }
        return false;
    }
    static string SpanField(string line, string key)
    {
        int i = line.IndexOf(key, StringComparison.Ordinal);
        if (i < 0) return null;
        int start = i + key.Length, end = line.IndexOf(' ', start);
        return end < 0 ? line.Substring(start) : line.Substring(start, end - start);
    }
    static bool SpanNumber(string s, out double v) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v)
        && !double.IsNaN(v) && !double.IsInfinity(v);
    static double SpanLength(double[] a, double[] b) =>
        Math.Sqrt((a[0] - b[0]) * (a[0] - b[0]) + (a[1] - b[1]) * (a[1] - b[1]) + (a[2] - b[2]) * (a[2] - b[2]));
    static bool SpanTriple(string s, out double[] v)
    {
        v = null;
        var parts = (s ?? "").Split(',');
        if (parts.Length != 3) return false;
        var o = new double[3];
        for (int i = 0; i < 3; i++) if (!SpanNumber(parts[i], out o[i])) return false;
        v = o; return true;
    }

    /// Where a point sits along breech->muzzle, as the fraction the Vehicle Lab's dial speaks: 0 at the breech, 1 at
    /// the muzzle (the projection onto the segment, unclamped so an origin outside the span reads as such).
    public static double PivotFraction(double[] point, double[] breech, double[] muzzle)
    {
        double dx = muzzle[0] - breech[0], dy = muzzle[1] - breech[1], dz = muzzle[2] - breech[2];
        double len2 = dx * dx + dy * dy + dz * dz;
        if (len2 <= 1e-18) return 0.5;
        return ((point[0] - breech[0]) * dx + (point[1] - breech[1]) * dy + (point[2] - breech[2]) * dz) / len2;
    }

    /// The point at a fraction of breech->muzzle.
    public static double[] PivotPoint(double[] breech, double[] muzzle, double fraction) =>
        new[] { breech[0] + (muzzle[0] - breech[0]) * fraction, breech[1] + (muzzle[1] - breech[1]) * fraction, breech[2] + (muzzle[2] - breech[2]) * fraction };
}
