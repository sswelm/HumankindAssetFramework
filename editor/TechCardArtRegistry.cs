// TechCardArtRegistry.cs (HAF editor) — where the Tech Tree window keeps each technology's card image offset, read
// by the plugin's TechCardArt (Patches/TechCardArtPatch.cs) from haf_tech_card_art.json in the game's BepInEx/config.
//
// A card of the game's tech screen shows its technology's image at the same place on every card, and a
// TechnologyUIMapper has no field to say otherwise. This list holds, per technology, how far that image is moved:
// X to the right and Y down, in the units of the game's UI (editor/TechCardArtRules.cs), how large it is
// shown (50 to 150 percent of the game's size) and whether it is mirrored (left for right). A technology that is not
// in the list has its image where and as the game has it; an entry that moves, scales and mirrors nothing is not kept.
//
// One file on the shared SingleSourceRegistry engine, like the Tech Requires All list: the git-tracked project file
// is THE list, the deployed haf_tech_card_art.json is a build artifact. The editor writes with JsonUtility and both readers use
// the same parser so the preview, recovery checks and game agree on which offsets the file contains.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using Rules = HumankindAssetFramework.TechCardArtRules;

[Serializable]
class TechCardArtEntry
{
    public string technology = "";   // TechnologyDefinition name — RUNTIME
    public int x, y;                 // to the right, down; the game's UI units — RUNTIME
    public bool mirror;              // the picture shown left for right — RUNTIME (absent in a list written before 2026-12-21: false)
    public int scale = Rules.PlainScale;   // percent of the game's size, 50 to 150 — RUNTIME (absent in a list written before 2026-12-28: 100)

    internal static TechCardArtEntry Of(string name, Rules.Offset o) => new TechCardArtEntry { technology = name, x = o.X, y = o.Y, mirror = o.Mirror, scale = o.Scale };
    internal Rules.Offset Offset => new Rules.Offset(x, y, mirror, scale);
}

[Serializable]
class TechCardArtFile
{
    public List<TechCardArtEntry> offsets = new List<TechCardArtEntry>();
}

public static class TechCardArtRegistry
{
    public const string ArtifactName = Rules.FileName;

    // Seam for the drill: the game's config folder is found through EditorPrefs, which every Unity project on the
    // machine shares - a drill must never redirect THAT.
    internal static Func<string> ConfigDirImpl = () => ModelRegistry.ConfigDir;

    static readonly SingleSourceRegistry<TechCardArtFile> Store = new SingleSourceRegistry<TechCardArtFile>(
        "[TechArt]",
        () => Path.Combine(Application.dataPath, "Databases", "haf_tech_card_art.backup.json"),
        () => Path.Combine(ConfigDirImpl(), ArtifactName),
        f => f?.offsets?.Count ?? 0,
        "HAF.TechCardArt.SingleSource", "Assets/Databases/haf_tech_card_art.backup.json", "card image offsets", Rules.ArrayKey, Parse);

    static TechCardArtFile Parse(string json, out string why)
    {
        var offsets = Rules.ParseOffsets(json, out why, out _);
        if (why.Length != 0) return null;
        return new TechCardArtFile
        {
            offsets = offsets.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => TechCardArtEntry.Of(pair.Key, pair.Value))
                .ToList()
        };
    }

    public static string RegistryPath => Store.ArtifactPath;        // what the running game reads (derived)
    public static string SourcePath => Store.SourcePath;            // what the editor reads and writes (git-tracked)
    public static bool DeployPending => Store.DeployPending;
    public static string TakeNotice() => Store.TakeNotice();
    public static RegistryLoadVerdict Snapshot() => Store.Snapshot();   // the last Load's findings, frozen for the window
    public static RegistryBanner.Actions BannerActions => new RegistryBanner.Actions { RestoreDeploy = Store.RecoverFromArtifact, RestoreCommit = Store.RecoverFromGit, AcceptSource = Store.AcceptSource, SourcePath = Store.SourcePath };

    /// <summary>
    /// The form the file is written in: names trimmed, no blank name, each name once (the later entry stands), every
    /// offset and scale within its limits, none that moves, scales and mirrors nothing, sorted by name.
    /// </summary>
    internal static List<TechCardArtEntry> Clean(IEnumerable<TechCardArtEntry> entries)
    {
        var byName = new Dictionary<string, TechCardArtEntry>(StringComparer.Ordinal);
        foreach (var e in entries ?? new TechCardArtEntry[0])
        {
            string name = (e?.technology ?? "").Trim();
            if (name.Length == 0) continue;
            var offset = Rules.Clamp(e.Offset);
            if (offset.IsPlain) byName.Remove(name);
            else byName[name] = TechCardArtEntry.Of(name, offset);
        }
        var list = new List<TechCardArtEntry>(byName.Values);
        list.Sort((a, b) => string.CompareOrdinal(a.technology, b.technology));
        return list;
    }

    /// <summary>The offsets by technology name. After a failed load (see Snapshot) the result is empty and means nothing.</summary>
    internal static Dictionary<string, Rules.Offset> Load()
    {
        var found = new Dictionary<string, Rules.Offset>(StringComparer.Ordinal);
        foreach (var e in Store.Load().offsets) found[e.technology] = e.Offset;
        return found;
    }

    /// <summary>
    /// Set the offsets (with their scales and mirrors) of single technologies; one that changes nothing (0, 0, 100 percent, unmirrored) takes a technology out of the list. An OPERATION on the list as it
    /// is at write time, so an entry changed elsewhere since (git, a hand edit) is kept.
    /// <paramref name="changed"/> = something was written.
    /// </summary>
    internal static RegistryRules.SaveOutcome SetOffsets(IDictionary<string, Rules.Offset> offsets, string loadedVersion, out bool changed) =>
        Store.Change(f => ApplyOffsets(f, offsets), "the card image offset of " + (offsets?.Count ?? 0) + " technolog" + ((offsets?.Count ?? 0) == 1 ? "y" : "ies"), out changed, loadedVersion);

    internal static bool ApplyOffsets(TechCardArtFile file, IDictionary<string, Rules.Offset> offsets)
    {
        var before = Clean(file.offsets);
        var entries = new List<TechCardArtEntry>(before);
        foreach (var kv in offsets ?? new Dictionary<string, Rules.Offset>())
            entries.Add(TechCardArtEntry.Of(kv.Key, kv.Value));   // Clean: the later entry stands, a plain one removes
        var after = Clean(entries);
        bool same = after.Count == before.Count;
        for (int i = 0; same && i < after.Count; i++)
            same = after[i].technology == before[i].technology && after[i].Offset.Same(before[i].Offset);
        if (same) return false;   // both are cleaned and sorted: the same entries = the same list
        file.offsets = after;
        return true;
    }
}
