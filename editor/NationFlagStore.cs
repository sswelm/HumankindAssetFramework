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
    /// (another extension, a name that is no nation's id): the window shows them rather than hide what lies there.
    /// Unity's own .meta files are no strangers. A folder that does not exist holds nothing.
    /// </summary>
    public static Dictionary<string, Entry> Read(string folder, List<string> strangers = null)
    {
        var flags = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) return flags;
        var names = new List<string>();
        foreach (string path in Directory.GetFiles(folder)) names.Add(System.IO.Path.GetFileName(path));
        names.Sort(StringComparer.Ordinal);
        foreach (string name in names)
        {
            if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string id = NationFlagRules.IdOfFile(name);
            // Windows does not tell Holland.PNG from Holland.png: the first of two such names stands, the other is a stranger
            if (id == null || flags.ContainsKey(id)) { strangers?.Add(name); continue; }
            var info = new FileInfo(System.IO.Path.Combine(folder, name));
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
        finally { try { if (File.Exists(pending)) File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
    }

    /// <summary>Takes a nation's flag out of `folder`, with Unity's .meta beside it. False when there was none.</summary>
    public static bool Remove(string folder, string id)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        string target = System.IO.Path.Combine(folder, NationFlagRules.FileOf(id));
        if (!File.Exists(target)) return false;
        File.Delete(target);
        if (File.Exists(target + ".meta")) File.Delete(target + ".meta");
        return true;
    }

    /// <summary>True when both files exist and hold the same bytes.</summary>
    public static bool Same(string a, string b)
    {
        if (!File.Exists(a) || !File.Exists(b)) return false;
        if (new FileInfo(a).Length != new FileInfo(b).Length) return false;
        byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
        for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
        return true;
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

    /// <summary>Makes `copy` hold the nation flags `source` holds, and none other. Returns how many files it wrote or removed.</summary>
    public static int Mirror(string source, string copy)
    {
        var toWrite = new List<string>(); var toRemove = new List<string>();
        Compare(source, copy, toWrite, toRemove);
        foreach (string id in toWrite) Put(copy, id, File.ReadAllBytes(System.IO.Path.Combine(source, NationFlagRules.FileOf(id))));
        foreach (string id in toRemove) Remove(copy, id);
        return toWrite.Count + toRemove.Count;
    }
}
