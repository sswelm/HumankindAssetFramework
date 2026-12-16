// NationFlagStore.cs (HAF editor) - the files of the Nation Flags window: one PNG per nation in a folder (see
// NationFlagRules.cs for why the folder is the whole store). System.IO only, so the tests run it on real folders.
using System;
using System.Collections.Generic;
using System.IO;

public static class NationFlagStore
{
    public sealed class Entry
    {
        public string Id, Path;
        public long Bytes;
        public DateTime WrittenUtc;
    }

    /// <summary>
    /// The flags in `folder` by nation id, and into `strangers` the names of the files that are no nation's flag
    /// (another extension, a name that is no nation's id, a file of no bytes): the window shows them rather than hide
    /// what lies there. Unity's own .meta files are no strangers. A folder that does not exist holds nothing.
    /// </summary>
    public static Dictionary<string, Entry> Read(string folder, List<string> strangers = null)
    {
        // Letter case aside: Windows holds ONE file for HOLLAND.png and Holland.png, so the two spellings are one nation's
        // flag here too. (Were they two keys, a copy to the game would write the one and then remove the other - the same file.)
        var flags = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return flags;
        var names = new List<string>();
        foreach (string path in Directory.GetFiles(folder)) names.Add(System.IO.Path.GetFileName(path));
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string id = NationFlagRules.IdOfFile(name);
            // where the file system does tell two such names apart, the first stands and the other is a stranger
            if (id == null || flags.ContainsKey(id)) { strangers?.Add(name); continue; }
            var info = new FileInfo(System.IO.Path.Combine(folder, name));
            if (info.Length == 0) { strangers?.Add(name); continue; }   // no picture: a flag of no bytes could not be copied either
            flags[id] = new Entry { Id = id, Path = info.FullName, Bytes = info.Length, WrittenUtc = info.LastWriteTimeUtc };
        }
        return flags;
    }

    /// <summary>
    /// Writes a nation's flag into `folder` (made when missing): the bytes go to a file beside the target first and
    /// take its place in one step, so a write that fails halfway leaves the flag that was there.
    /// </summary>
    public static void Put(string folder, string id, byte[] png)
    {
        if (png == null || png.Length == 0) throw new ArgumentException("no picture to write", nameof(png));
        string target = System.IO.Path.Combine(folder, NationFlagRules.FileOf(id));
        Directory.CreateDirectory(folder);
        string pending = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(pending, png);
            if (File.Exists(target)) File.Replace(pending, target, null);
            else File.Move(pending, target);
        }
        finally
        {
            Forget(target);
            try { if (File.Exists(pending)) File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // a file this store wrote or deleted is compared afresh: its size and time alone could repeat within one tick of the clock
    static void Forget(string path)
    {
        string full = System.IO.Path.GetFullPath(path);
        lock (sameCache)
        {
            var gone = new List<string>();
            foreach (string key in sameCache.Keys)
                if (key.StartsWith(full + "|", StringComparison.OrdinalIgnoreCase) || key.EndsWith("|" + full, StringComparison.OrdinalIgnoreCase)) gone.Add(key);
            foreach (string key in gone) sameCache.Remove(key);
        }
    }

    /// <summary>Takes a nation's flag out of `folder`, with Unity's .meta beside it. False when there was none.</summary>
    public static bool Remove(string folder, string id)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        string target = System.IO.Path.Combine(folder, NationFlagRules.FileOf(id));
        if (!File.Exists(target)) return false;
        File.Delete(target);
        Forget(target);
        if (File.Exists(target + ".meta")) File.Delete(target + ".meta");
        return true;
    }

    // What the last comparison of two files found, by their paths, sizes and write times: the window compares both
    // folders whenever it is looked at again, and two files that have not changed need not be read again.
    static readonly Dictionary<string, string> sameCache = new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>True when both files exist and hold the same bytes.</summary>
    public static bool Same(string a, string b)
    {
        var x = new FileInfo(a); var y = new FileInfo(b);
        if (!x.Exists || !y.Exists) return false;
        if (x.Length != y.Length) return false;
        string key = x.FullName + "|" + y.FullName;
        string state = x.Length + "|" + x.LastWriteTimeUtc.Ticks + "|" + y.LastWriteTimeUtc.Ticks;
        lock (sameCache)
            if (sameCache.TryGetValue(key, out string known) && known.StartsWith(state + "|", StringComparison.Ordinal)) return known.EndsWith("|1", StringComparison.Ordinal);
        byte[] p = File.ReadAllBytes(a), q = File.ReadAllBytes(b);
        bool same = p.Length == q.Length;
        for (int i = 0; same && i < p.Length; i++) same = p[i] == q[i];
        lock (sameCache)
        {
            if (sameCache.Count > 4096) sameCache.Clear();
            sameCache[key] = state + (same ? "|1" : "|0");
        }
        return same;
    }

    /// <summary>
    /// What a copy of `source` into `copy` would do, by nation id: flags the copy lacks or holds differently
    /// (`toWrite`) and flags the copy holds that the source no longer has (`toRemove`). The copy's strangers are left alone.
    /// </summary>
    public static void Compare(string source, string copy, List<string> toWrite, List<string> toRemove)
    {
        var from = Read(source); var to = Read(copy);
        foreach (var flag in from)
            if (!to.TryGetValue(flag.Key, out var there) || !Same(flag.Value.Path, there.Path)) toWrite.Add(flag.Key);
        foreach (var flag in to) if (!from.ContainsKey(flag.Key)) toRemove.Add(flag.Key);
        toWrite.Sort(StringComparer.Ordinal); toRemove.Sort(StringComparer.Ordinal);
    }

    /// <summary>
    /// Makes `copy` hold the nation flags `source` holds, and none other. Returns how many files it wrote or removed;
    /// `written` and `removed`, when given, take their nation ids, so the caller can name what a copy deleted.
    /// </summary>
    public static int Mirror(string source, string copy, List<string> written = null, List<string> removed = null)
    {
        var toWrite = new List<string>(); var toRemove = new List<string>();
        Compare(source, copy, toWrite, toRemove);
        var from = Read(source);
        foreach (string id in toWrite) { Put(copy, id, File.ReadAllBytes(from[id].Path)); written?.Add(id); }
        foreach (string id in toRemove) { Remove(copy, id); removed?.Add(id); }
        return toWrite.Count + toRemove.Count;
    }
}
