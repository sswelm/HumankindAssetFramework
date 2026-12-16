// NationFlagStore.cs (HAF editor) - the files of the Nation Flags window: one PNG per nation in a folder.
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

    /// <summary>Reads the flags and reports stray files, excluding Unity's .meta files.</summary>
    public static Dictionary<string, Entry> Read(string folder, List<string> strangers = null)
    {
        var flags = Scan(folder, strangers, requireUnique: false);
        var empty = new List<string>();
        foreach (var flag in flags)
            if (flag.Value.Bytes == 0) empty.Add(flag.Key);
        foreach (string id in empty) flags.Remove(id);
        return flags;
    }

    static string[] Files(string folder)
    {
        if (string.IsNullOrEmpty(folder)) return Array.Empty<string>();
        FileAttributes attributes;
        try { attributes = File.GetAttributes(folder); }
        catch (FileNotFoundException) { return Array.Empty<string>(); }
        catch (DirectoryNotFoundException) { return Array.Empty<string>(); }

        // Directory.Exists also returns false for an inaccessible directory or an ordinary file at this path.
        if ((attributes & FileAttributes.Directory) == 0)
            throw new IOException("Expected a flags folder at " + folder);
        return Directory.GetFiles(folder);
    }

    static Dictionary<string, Entry> Scan(string folder, List<string> strangers, bool requireUnique)
    {
        var flags = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var paths = Files(folder);
        Array.Sort(paths, StringComparer.Ordinal);
        foreach (string path in paths)
        {
            string name = System.IO.Path.GetFileName(path);
            if (name.EndsWith(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string id = NationFlagRules.IdOfFile(name);
            if (id == null) { strangers?.Add(name); continue; }

            var info = new FileInfo(path);
            long bytes = info.Length;
            if (flags.TryGetValue(id, out var existing))
            {
                if (requireUnique) throw Duplicate(existing.Path, path);
                if (existing.Bytes > 0) { strangers?.Add(name); continue; }
            }

            // Keep the path even for an empty file. Copy can repair an empty destination, and an empty
            // source must not be interpreted as a request to delete a deployed flag.
            if (bytes == 0) strangers?.Add(name);
            flags[id] = new Entry { Id = id, Path = info.FullName, Bytes = bytes, WrittenUtc = info.LastWriteTimeUtc };
        }
        return flags;
    }

    static IOException Duplicate(string first, string second) =>
        new IOException("Two flag files have the same nation ID: " + first + " and " + second);

    static string FindTarget(string folder, string id)
    {
        string filename = NationFlagRules.FileOf(id);
        string target = null;
        foreach (string path in Files(folder))
        {
            if (!string.Equals(System.IO.Path.GetFileName(path), filename, StringComparison.OrdinalIgnoreCase)) continue;
            if (target != null) throw Duplicate(target, path);
            target = path;
        }
        return target;
    }

    /// <summary>Writes a flag atomically and preserves the spelling and .meta of an existing file.</summary>
    public static void Put(string folder, string id, byte[] png)
    {
        string target = FindTarget(folder, id) ?? System.IO.Path.Combine(folder, NationFlagRules.FileOf(id));
        PutAt(target, png);
    }

    static void PutAt(string target, byte[] png)
    {
        if (png == null || png.Length == 0) throw new ArgumentException("no picture to write", nameof(png));
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(target)));
        string pending = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(pending, png);
            if (File.Exists(target)) File.Replace(pending, target, null);
            else File.Move(pending, target);
        }
        finally
        {
            try { File.Delete(pending); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Takes a nation's flag out of the folder, with Unity's .meta beside it.</summary>
    public static bool Remove(string folder, string id)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        string target = FindTarget(folder, id);
        if (target == null) return false;
        RemoveAt(target);
        return true;
    }

    static void RemoveAt(string target)
    {
        File.Delete(target);
        File.Delete(target + ".meta");
    }

    /// <summary>True when both files exist and hold the same bytes.</summary>
    public static bool Same(string a, string b)
    {
        try
        {
            using (var left = File.OpenRead(a))
            using (var right = File.OpenRead(b))
            {
                if (left.Length != right.Length) return false;
                var x = new byte[16 * 1024];
                var y = new byte[x.Length];
                int count;
                while ((count = ReadBlock(left, x)) != 0)
                {
                    if (ReadBlock(right, y) != count) return false;
                    for (int i = 0; i < count; i++) if (x[i] != y[i]) return false;
                }
                return right.ReadByte() == -1;
            }
        }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }

    static int ReadBlock(Stream stream, byte[] buffer)
    {
        int count = 0;
        while (count < buffer.Length)
        {
            int read = stream.Read(buffer, count, buffer.Length - count);
            if (read == 0) break;
            count += read;
        }
        return count;
    }

    /// <summary>Reports the nation IDs that a sync of these folders would write or remove.</summary>
    public static void Compare(string source, string copy, List<string> toWrite, List<string> toRemove)
    {
        var from = ScanSource(source);
        var to = Scan(copy, null, requireUnique: true);
        Compare(from, to, toWrite, toRemove);
        RequireSourceForRemoval(source, toRemove);
    }

    static void RequireSourceForRemoval(string source, List<string> toRemove)
    {
        if (toRemove.Count > 0 && !Directory.Exists(source))
            throw new IOException("Cannot remove deployed flags while the project flags folder is missing: " + source);
    }

    static Dictionary<string, Entry> ScanSource(string source)
    {
        if (string.IsNullOrEmpty(source)) throw new ArgumentException("No project flags folder was supplied.", nameof(source));
        return Scan(source, null, requireUnique: true);
    }

    static void Compare(Dictionary<string, Entry> from, Dictionary<string, Entry> to, List<string> toWrite, List<string> toRemove)
    {
        foreach (var flag in from)
        {
            to.TryGetValue(flag.Key, out var there);
            if (flag.Value.Bytes == 0)
            {
                if (there != null && there.Bytes > 0)
                    throw new IOException("The project flag is empty: " + flag.Value.Path);
                continue;
            }

            if (there == null || !Same(flag.Value.Path, there.Path)) toWrite.Add(flag.Key);
        }
        foreach (var flag in to)
            if (flag.Value.Bytes > 0 && !from.ContainsKey(flag.Key)) toRemove.Add(flag.Key);
        toWrite.Sort(StringComparer.Ordinal);
        toRemove.Sort(StringComparer.Ordinal);
    }

    /// <summary>Brings the deployed flags in step with the project and reports the changes made.</summary>
    public static int Mirror(string source, string copy, List<string> written = null, List<string> removed = null)
    {
        var from = ScanSource(source);
        var to = Scan(copy, null, requireUnique: true);
        var toWrite = new List<string>();
        var toRemove = new List<string>();
        Compare(from, to, toWrite, toRemove);
        RequireSourceForRemoval(source, toRemove);
        foreach (string id in toWrite)
        {
            string target = to.TryGetValue(id, out var entry) ? entry.Path : System.IO.Path.Combine(copy, NationFlagRules.FileOf(id));
            PutAt(target, File.ReadAllBytes(from[id].Path));
            written?.Add(id);
        }
        RequireSourceForRemoval(source, toRemove);
        foreach (string id in toRemove)
        {
            RemoveAt(to[id].Path);
            removed?.Add(id);
        }
        return toWrite.Count + toRemove.Count;
    }
}
