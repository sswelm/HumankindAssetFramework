using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Builds the tech-tree data layer: for every TechnologyDefinition, resolve its
/// grid position + localized title + prerequisite edges into a clean row.
///
/// Three resolvers, all by-name reflection (never field enumeration, to avoid the
/// static/recursion noise the probes showed):
///   1. tech name -> TechnologyUIMapper -> TechTreeX/Y + Title (%key)
///   2. Title (%key) -> processed localization collection -> CompactedNodes[0].TextValue
///   3. tech -> TechnologyPrerequisite.SerializableTechnologyNames -> prereq names (OR)
///
/// Run "Tools/HAF/Tech Tree/Dump Data" to verify rows before any canvas is built.
///
/// LOCAL CHANGES to this file (it came with the viewer from another modder's tool), 2026-11-21: Node.ArtPath /
/// ArtNamed / ArtGuid / BaseVisibility, AmplitudeGuidToUnity, ArtPathOf, the Visibility helpers (OnTechScreen,
/// VisibilityName, ReadVisibility, WriteVisibility), the eras (Era, Eras, ReadEra, WriteEra; 2026-11-22), and
/// EnsureWritable remembering its copy and refusing to copy
/// over an existing asset. 2026-11-22: Node.Unlocks (what the technology unlocks; read by TechTreeUnlocks.cs) and
/// ImageOf, the image reader ArtPathOf was, for any image key.
/// </summary>
public static class TechTreeData
{
    const BindingFlags ALL =
        BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    public class Node
    {
        public string Name;        // asset name, e.g. "Technology_Era1_01"
        public string TitleKey;    // the mapper's Title as stored: a "%...Title" localization key (88 of ENC's 215), or the text itself
        public string Label;       // resolved display text (falls back to key/name)
        public string BaseDescription = "";   // the mapper's Description as stored (a "%..." key or the text)
        public string Description = "";       // resolved display text of it
        public string Era;         // EraReference name, for grouping/tinting
        public string Tier;        // TechnologyTier enum
        // What the era decides in the game besides the separators (review of 2026-11-22, DepartmentOfScience):
        public int    TierIndex = -1;      // TechnologyTier as its number (Tier1 = 0); -1 when the definition has none
        public string CostOverride = "";   // OverrideTierCostRpnReference: a cost of the technology's own ("" = the era's for its tier)
        public bool   ExclusiveToEra;      // IsExclusiveToEra: researchable only while the empire is not past its era

        // Per-asset references. "Vanilla*" = read-only reference-folder copy (fallback);
        // "Mod*" = the editable copy under Databases/ (null if not yet imported there).
        public UnityEngine.Object VanillaDef,    ModDef;     // TechnologyDefinition
        public UnityEngine.Object VanillaMapper, ModMapper;  // TechnologyUIMapper

        // Active = Databases copy if present, else reference copy. Reads come from these.
        public UnityEngine.Object ActiveDef    => ModDef    != null ? ModDef    : VanillaDef;
        public UnityEngine.Object ActiveMapper => ModMapper != null ? ModMapper : VanillaMapper;

        // "Modded" here means "exists under Databases/ (editable in place)".
        // Reference-only assets (ModDef/ModMapper null) get copied to New Additions on first edit.
        public bool DefModded    => ModDef    != null;
        public bool MapperModded => ModMapper != null;
        public bool AnyModded    => DefModded || MapperModded;

        // Base (saved-to-disk) values, read from the active assets at build time.
        public int    BaseX, BaseY;
        public string[] BasePrereqs;

        // The card's artwork (the mapper's "TechnologyScreenItemBackground" image), as a project asset path; null
        // when the mapper names none or the image is not in this project (the game's own images are in its bundles).
        // LOCAL CHANGE 2026-11-21, for the viewer's in-game look.
        public string ArtPath;
        public bool   ArtNamed;   // the mapper names an image for the card, found or not
        public string ArtGuid;    // that image as a Unity GUID text (null when none is named): the key into the game's own atlases

        // TechnologyDefinition.Visibility as its number (a flags enum: Always = -1, Never = 0, TechnologyScreen = 1,
        // ControlBannerTechnologyPopup = 2). Two different things hang on it in the game (decompiled, not run):
        //  - Never (0) switches the technology OFF. DepartmentOfScience.CreateTechnologies adds a definition to an
        //    empire only when Visibility != 0, so by the game's own rules a Never technology cannot be researched,
        //    traded or granted, and a technology that names only it as a prerequisite never unlocks. Scenarios use
        //    Never to disable a technology; the game's debug window lists such technologies as "obsolete" (and can
        //    still unlock one by hand).
        //  - Without the TechnologyScreen bit (1) the technology gets no card on the tech screen.
        // LOCAL CHANGE 2026-11-21.
        public int BaseVisibility = VisibilityAlways;

        // What the technology unlocks, as the game's card shows it: one entry per effect of the definition that is
        // not hidden (TechTreeUnlocks.Read). LOCAL CHANGE 2026-11-22.
        public List<TechTreeUnlocks.Unlock> Unlocks = new List<TechTreeUnlocks.Unlock>();

        // Convenience: the asset to ping/select (prefer the def).
        public UnityEngine.Object Asset => ActiveDef ?? ActiveMapper;
    }

    // Default copy-on-write destination for lifting reference-only assets / new techs.
    public const string DefaultModPath = "Assets/Databases/New Additions";
    public const string DatabasesRoot  = "Assets/Databases";

    // Reference (read-only archive) path — shares the Index tool's EditorPrefs key,
    // so editing it in either tool stays in sync.
    static string ReferenceKey => "DescIndex.VanillaFolder." + Application.dataPath.GetHashCode();
    public static string ReferenceFolder
    {
        get => EditorPrefs.GetString(ReferenceKey, "Assets/VanillaReference");
        set => EditorPrefs.SetString(ReferenceKey, value);
    }

    static bool Under(UnityEngine.Object o, string root)
    {
        var p = AssetDatabase.GetAssetPath(o);
        return !string.IsNullOrEmpty(p) &&
               (p == root || p.StartsWith(root + "/", StringComparison.Ordinal));
    }

    internal static bool IsDatabasePath(string path) =>
        !string.IsNullOrEmpty(path) && (path == DatabasesRoot || path.StartsWith(DatabasesRoot + "/", StringComparison.Ordinal))
        && !path.Contains("\\") && !path.Split('/').Any(part => part == "." || part == "..");

    internal static bool CanSaveEffects(UnityEngine.Object def)
    {
        string path = AssetDatabase.GetAssetPath(def);
        if (!IsDatabasePath(path) || !AssetDatabase.IsOpenForEdit(path)) return false;
        var file = new System.IO.FileInfo(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), path));
        return file.Exists && !file.IsReadOnly;
    }

    public static List<Node> Build() => Build(DefaultModPath);

    public static List<Node> Build(string modPath)
    {
        var loc        = BuildLocalizationDict();
        Localization = loc;
        var techType   = FindType("Amplitude.Mercury.Data.Simulation.TechnologyDefinition");
        var mapperType = FindType("Amplitude.Mercury.UI.TechnologyUIMapper");
        if (techType == null || mapperType == null)
        { Debug.LogError("[TechTree] Tech/Mapper type not found."); return new(); }

        string refRoot = ReferenceFolder;

        // Classify each asset: under Databases = shippable/editable; under reference = read-only archive.
        // Active = Databases copy if present, else reference copy.
        var dbDef = new Dictionary<string, UnityEngine.Object>();
        var refDef = new Dictionary<string, UnityEngine.Object>();
        foreach (var o in LoadAllOfType(techType))
        {
            if (Under(o, DatabasesRoot)) dbDef[o.name] = o;
            else if (Under(o, refRoot))  refDef[o.name] = o;
        }
        var dbMap = new Dictionary<string, UnityEngine.Object>();
        var refMap = new Dictionary<string, UnityEngine.Object>();
        foreach (var o in LoadAllOfType(mapperType))
        {
            if (Under(o, DatabasesRoot)) dbMap[o.name] = o;
            else if (Under(o, refRoot))  refMap[o.name] = o;
        }

        var f_era  = techType.GetField("EraReference", ALL);
        var f_tier = techType.GetField("TechnologyTier", ALL);

        var names = new HashSet<string>(dbDef.Keys);
        names.UnionWith(refDef.Keys);

        // what each technology unlocks: the project's UI mappers and constructibles by name, found in one more pass
        var unlockIndex = TechTreeUnlocks.BuildIndex(refRoot);
        Func<string, string> localize = text => !string.IsNullOrEmpty(text) && loc.TryGetValue(text, out var shown) ? shown : text;
        UnlockIndex = unlockIndex; UnlockLocalize = localize;

        var nodes = new List<Node>();
        foreach (var name in names)
        {
            var node = new Node
            {
                Name          = name,
                VanillaDef    = refDef.TryGetValue(name, out var rd) ? rd : null,
                ModDef        = dbDef.TryGetValue(name, out var dd) ? dd : null,
                VanillaMapper = refMap.TryGetValue(name, out var rm) ? rm : null,
                ModMapper     = dbMap.TryGetValue(name, out var dm) ? dm : null,
            };

            var mapper = node.ActiveMapper;
            if (mapper != null)
            {
                node.BaseX    = GetInt(mapper, "TechTreeX");
                node.BaseY    = GetInt(mapper, "TechTreeY");
                node.TitleKey = GetString(mapper, "Title");
                node.BaseDescription = GetString(mapper, "Description");
                node.ArtPath  = ArtPathOf(mapper, out node.ArtNamed, out node.ArtGuid);
            }
            node.Label = !string.IsNullOrEmpty(node.TitleKey) && loc.TryGetValue(node.TitleKey, out var t)
                ? t : (string.IsNullOrEmpty(node.TitleKey) ? name : node.TitleKey);
            node.Description = !string.IsNullOrEmpty(node.BaseDescription) && loc.TryGetValue(node.BaseDescription, out var desc) ? desc : node.BaseDescription;

            var def = node.ActiveDef;
            node.BasePrereqs = Array.Empty<string>();
            if (def != null)
            {
                var prereqObj = def.GetType().GetField("TechnologyPrerequisite", ALL)?.GetValue(def);
                if (prereqObj != null &&
                    prereqObj.GetType().GetField("SerializableTechnologyNames", ALL)?.GetValue(prereqObj) is string[] arr)
                    node.BasePrereqs = arr.Where(s => !string.IsNullOrEmpty(s)).ToArray();
                node.Era  = ResolveReferenceName(f_era?.GetValue(def));
                node.Tier = f_tier?.GetValue(def)?.ToString() ?? "";
                try { object tier = f_tier?.GetValue(def); node.TierIndex = tier == null ? -1 : Convert.ToInt32(tier); }
                catch (Exception) { node.TierIndex = -1; }
                node.CostOverride = ResolveReferenceName(def.GetType().GetField("OverrideTierCostRpnReference", ALL)?.GetValue(def));
                node.ExclusiveToEra = def.GetType().GetField("IsExclusiveToEra", ALL)?.GetValue(def) is bool exclusive && exclusive;
                node.BaseVisibility = ReadVisibility(def);
                try { node.Unlocks = TechTreeUnlocks.Read(def, unlockIndex, localize); }
                catch (Exception e)
                {
                    if (!unlockReadWarned) { unlockReadWarned = true; Debug.LogWarning("[TechTree] what a technology unlocks could not be read (said once; its card shows no icons): " + name + ": " + e.Message); }
                }
            }
            nodes.Add(node);
        }
        return nodes;
    }

    /// <summary>
    /// The project's UI mappers and constructibles as the last Build found them, and its translation: what the Tech
    /// Tree window reads a card's unlocks again with when a staged move changes the card's effects.
    /// </summary>
    internal static TechTreeUnlocks.Index UnlockIndex;
    internal static Func<string, string> UnlockLocalize;

    // ── The card's artwork ────────────────────────────────────────────────────
    public const string CardImageKey = "TechnologyScreenItemBackground";   // DataUtils.ImageSize.TechnologyScreenItemBackground

    /// <summary>
    /// An Amplitude.Framework.Guid (four ints, as a UIMapper stores an image reference) as the Unity asset GUID it
    /// stands for: the bytes of each int from low to high, each byte with its LOW hex digit first. This is what the
    /// game's own Guid.ToString() prints (checked against Amplitude.Framework.dll, 2026-11-21: 200,400 inputs by a
    /// reviewer). Of the ENC project's 213 mappers 124 name a PNG of the project with it and 89 one of the game's own.
    /// </summary>
    internal static string AmplitudeGuidToUnity(int a, int b, int c, int d)
    {
        const string hex = "0123456789abcdef";
        var sb = new System.Text.StringBuilder(32);
        foreach (int word in new[] { a, b, c, d })
            for (int i = 0; i < 4; i++)
            {
                int by = (word >> (8 * i)) & 0xFF;
                sb.Append(hex[by & 0xF]).Append(hex[by >> 4]);
            }
        return sb.ToString();
    }

    static bool artReadWarned, unlockReadWarned;

    static string ArtPathOf(UnityEngine.Object mapper, out bool named, out string guid) =>
        ImageOf(mapper, new[] { CardImageKey }, null, out named, out guid);

    /// <summary>
    /// One image of a UI mapper as a project asset path (null when the image is not in this project), with the image
    /// as a Unity GUID text in `guid` for the game's atlases. `keys` are tried in order; then, when `anySuffix` is
    /// given, any other key that ends in it (a constructible's "Variation1_Small" when it has no "Default_Small").
    /// `named` = the mapper names an image for one of them. A key that is there with an empty reference counts as
    /// not there, except that the FIRST entry of a key is the one that counts, as in the game.
    /// Read through the SERIALIZED form (Images[i].serializableKey / .Value.guid.a..d), which is what the asset file
    /// holds: no dependence on the C# shape of the game's image list.
    /// </summary>
    internal static string ImageOf(UnityEngine.Object mapper, string[] keys, string anySuffix, out bool named, out string guid)
    {
        named = false; guid = null;
        try
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);   // key -> GUID text, "" for an empty reference
            var order = new List<string>();
            using (var so = new SerializedObject(mapper))
            {
                var images = so.FindProperty("Images");
                if (images == null || !images.isArray) return null;
                for (int i = 0; i < images.arraySize; i++)
                {
                    var e = images.GetArrayElementAtIndex(i);
                    string key = e.FindPropertyRelative("serializableKey")?.stringValue;
                    if (string.IsNullOrEmpty(key) || found.ContainsKey(key)) continue;
                    var g = e.FindPropertyRelative("Value")?.FindPropertyRelative("guid");
                    SerializedProperty a = g?.FindPropertyRelative("a"), b = g?.FindPropertyRelative("b"), c = g?.FindPropertyRelative("c"), d = g?.FindPropertyRelative("d");
                    bool empty = a == null || b == null || c == null || d == null || (a.intValue == 0 && b.intValue == 0 && c.intValue == 0 && d.intValue == 0);
                    found[key] = empty ? "" : AmplitudeGuidToUnity(a.intValue, b.intValue, c.intValue, d.intValue);
                    order.Add(key);
                }
            }
            string chosen = null;
            foreach (string key in keys)
                if (found.TryGetValue(key, out string g1) && g1 != "") { chosen = g1; break; }
            if (chosen == null && !string.IsNullOrEmpty(anySuffix))
                foreach (string key in order)
                    if (key.EndsWith(anySuffix, StringComparison.Ordinal) && found[key] != "") { chosen = found[key]; break; }
            if (chosen == null) return null;
            named = true; guid = chosen;
            string path = AssetDatabase.GUIDToAssetPath(guid);
            return string.IsNullOrEmpty(path) ? null : path;
        }
        catch (Exception e)
        {
            if (!artReadWarned) { artReadWarned = true; Debug.LogWarning("[TechTree] an image could not be read from its UI mapper (said once; it is not shown): " + e.Message); }
        }
        return null;
    }

    // ── Resolver 2: build the %key -> text dictionary once ────────────────────
    static Dictionary<string, string> BuildLocalizationDict(IEnumerable<UnityEngine.Object> collections = null)
    {
        var dict = new Dictionary<string, string>(48000);

        // The processed/shipped collection: LocalizedStringElementCollection with
        // lineCollection : List<LocalizedStringElement>{ LineId, CompactedNodes[].TextValue }
        var collType = FindType("Amplitude.Framework.Localization.LocalizedStringElementCollection");
        if (collType == null) { Debug.LogWarning("[TechTree] Localization collection type not found; labels will fall back to keys."); return dict; }

        foreach (var coll in collections ?? LoadAllOfType(collType))
        {
            // prefer en-US if multiple languages are present
            string lang = GetString(coll, "LanguageId");
            if (!string.IsNullOrEmpty(lang) && !lang.StartsWith("en", StringComparison.OrdinalIgnoreCase) && dict.Count > 0)
                continue;

            var lines = collType.GetField("lineCollection", ALL)?.GetValue(coll) as IEnumerable;
            if (lines == null) continue;

            foreach (var line in lines)
            {
                if (line == null) continue;
                var lt = line.GetType();
                string id = lt.GetField("LineId", ALL)?.GetValue(line) as string;
                if (string.IsNullOrEmpty(id)) continue;

                if (lt.GetField("CompactedNodes", ALL)?.GetValue(line) is IList nodesArr && nodesArr.Count > 0)
                {
                    var first = nodesArr[0];
                    string text = first?.GetType().GetField("TextValue", ALL)?.GetValue(first) as string;
                    if (text != null) dict[id] = text;   // last-wins; en-US preferred above
                }
            }
        }
        return dict;
    }

    // ── Asset loading helpers ─────────────────────────────────────────────────
    static IEnumerable<UnityEngine.Object> LoadAllOfType(Type t)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(path))
                if (o != null && t.IsInstanceOfType(o))
                    yield return o;
        }
    }

    // ── Field read helpers (by name, never enumeration) ───────────────────────
    static int GetInt(object obj, string field)
    {
        var v = obj.GetType().GetField(field, ALL)?.GetValue(obj);
        return v is int i ? i : 0;
    }
    static string GetString(object obj, string field)
        => obj.GetType().GetField(field, ALL)?.GetValue(obj) as string ?? "";

    // DatatableElementReference -> its serializableElementName
    static string ResolveReferenceName(object reference)
    {
        if (reference == null) return "";
        return reference.GetType().GetField("serializableElementName", ALL)?.GetValue(reference) as string ?? "";
    }

    internal static Type FindType(string fullName)
    {
        foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
        {
            var t = asm.GetType(fullName);
            if (t != null) return t;
        }
        return null;
    }

    // ── Write path: ensure a writable asset, then field writers ───────────────
    // Returns the asset to write into. Active asset already under Databases/ -> edit
    // in place. Reference-only -> copy into modPath (New Additions) and return the
    // copy. Null if nothing to write (new-tech creation is v2).
    public static UnityEngine.Object EnsureWritable(Node node, bool isMapper, string modPath)
    {
        var active = isMapper ? node.ActiveMapper : node.ActiveDef;
        if (active == null)
        {
            Debug.LogWarning($"[TechTree] {node.Name}: no {(isMapper ? "mapper" : "def")} to write — new-tech creation is v2.");
            return null;
        }
        if (Under(active, DatabasesRoot)) return active;             // edit in place
        var copy = CopyReferenceIntoMod(active, modPath, isMapper);  // lift reference -> New Additions
        // The node now HAS a copy under Databases: a second ask must get this one. Without it, one Save that wrote two
        // parts of a reference-only definition lifted it twice: two definitions of one name in the collection, or the
        // second copy over the first (review 2026-11-21, executed by two reviewers).
        if (copy != null) { if (isMapper) node.ModMapper = copy; else node.ModDef = copy; }
        return copy;
    }

    // Collection types that host the elements. Defs have a dedicated collection;
    // mappers live in the universal UIMappersCollection (mixed types, membership by
    // sub-asset type), so we locate it by PATH under modPath, not by type alone.
    const string DefCollectionType    = "Amplitude.Mercury.Data.Simulation.TechnologyDefinitionCollection";
    const string MapperCollectionType = "Amplitude.UI.UIMappersCollection";

    static UnityEngine.Object CopyReferenceIntoMod(UnityEngine.Object refAsset, string modPath, bool isMapper)
    {
        // Standalone (non-sub) reference asset: simple file copy into modPath.
        if (!AssetDatabase.IsSubAsset(refAsset))
        {
            EnsureFolder(modPath);
            string src = AssetDatabase.GetAssetPath(refAsset);
            string dst = $"{modPath}/{refAsset.name}.asset";
            // Never over an asset that is already there. A standalone mapper and its definition have the same name,
            // so the second copy replaced the first: the position was reported saved and was gone (review 2026-11-21,
            // executed). The edit stays staged; the two kinds need different folders, which is the modder's choice.
            if (AssetDatabase.LoadMainAssetAtPath(dst) != null || System.IO.File.Exists(dst))
            {
                Debug.LogWarning($"[TechTree] {refAsset.name}: not copied into \"{modPath}\" — '{dst}' exists already (a standalone mapper and its definition share a name). " +
                                 "Move one of the two into a collection or another folder, then save again; the edit is KEPT staged.");
                return null;
            }
            if (!AssetDatabase.CopyAsset(src, dst))
            { Debug.LogError($"[TechTree] CopyAsset failed: {src} -> {dst}"); return null; }
            AssetDatabase.ImportAsset(dst);
            return AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(dst);
        }

        // Sub-asset: lift it into the New Additions collection of the matching type.
        string wantType = isMapper ? MapperCollectionType : DefCollectionType;
        var host = FindCollectionUnder(modPath, wantType);
        if (host == null)
        {
            string shortName = wantType.Substring(wantType.LastIndexOf('.') + 1);
            Debug.LogWarning($"[TechTree] No '{shortName}' found under \"{modPath}\". " +
                             $"Create it via the DatatableElement Collection Editor first, then re-save. " +
                             $"({refAsset.name} not lifted.)");
            return null;
        }

        // Type-preserving duplicate, same name (so it overrides by name at load).
        var copy = UnityEngine.Object.Instantiate(refAsset);
        copy.name = refAsset.name;
        AssetDatabase.AddObjectToAsset(copy, host);
        EditorUtility.SetDirty(host);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(AssetDatabase.GetAssetPath(host));
        return copy;
    }

    // Finds the main collection asset of the given type whose path is under modPath.
    static UnityEngine.Object FindCollectionUnder(string modPath, string fullTypeName)
    {
        foreach (var guid in AssetDatabase.FindAssets("t:ScriptableObject"))
        {
            var path = AssetDatabase.GUIDToAssetPath(guid);
            if (path != modPath && !path.StartsWith(modPath + "/", StringComparison.Ordinal)) continue;
            var main = AssetDatabase.LoadMainAssetAtPath(path);
            if (main != null && main.GetType().FullName == fullTypeName) return main;
        }
        return null;
    }

    static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        var parts = path.Split('/');
        string cur = parts[0];               // "Assets"
        for (int i = 1; i < parts.Length; i++)
        {
            string next = cur + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(cur, parts[i]);
            cur = next;
        }
    }

    // ── The card's texts and image (2026-11-22) ──────────────────────────────
    /// <summary>The localization the last Build read (key -> text): what a typed "%..." text would show in the game.</summary>
    internal static Dictionary<string, string> Localization = new Dictionary<string, string>();

    internal static bool TryLocalize(string key, out string text)
    {
        text = null;
        return !string.IsNullOrEmpty(key) && Localization != null && Localization.TryGetValue(key, out text);
    }

    static Dictionary<string, string> quietLocalization;

    /// <summary>
    /// TryLocalize for a window that never built the tree (Nation Flags, 2026-12-16). When a Build has read the
    /// translations, its dictionary answers. Else the project's translation collections are read once per domain, and
    /// ONLY they: found by their type, not by loading every ScriptableObject of the project as Build does (1,600 assets
    /// in the home project; the review of PR #380). A project without the game's localization type reads nothing and
    /// gets no "[TechTree] Localization collection type not found" from a window that is not the tech tree.
    /// </summary>
    internal static bool TryLocalizeQuietly(string key, out string text)
    {
        if (Localization != null && Localization.Count > 0) return TryLocalize(key, out text);
        if (quietLocalization == null)
        {
            quietLocalization = new Dictionary<string, string>();
            var type = FindType("Amplitude.Framework.Localization.LocalizedStringElementCollection");
            if (type != null)
            {
                var collections = new List<UnityEngine.Object>();
                foreach (var guid in AssetDatabase.FindAssets("t:" + type.Name))
                    foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
                        if (o != null && type.IsInstanceOfType(o)) collections.Add(o);
                if (collections.Count > 0) quietLocalization = BuildLocalizationDict(collections);
            }
        }
        text = null;
        return !string.IsNullOrEmpty(key) && quietLocalization.TryGetValue(key, out text);
    }

    // ── Which pictures the mod's asset bundle takes ───────────────────────────
    // The game finds a mod's picture by its GUID in the mod's asset bundle only (Amplitude.Framework.AssetDatabase.
    // TryLoadAsset; review of PR #309, 2026-11-22). The bundle takes what the project's AssetBundleBuildSettings
    // filters match (BuildAssetBundleFilter.MatchAssets, decompiled Amplitude.Framework editor): Include filters,
    // then Exclude ones, then "exclude directories by substring"; a texture needs a filter with the Texture bit (1).
    // A mapper's GUID ints are not a Unity reference, so a picture is NOT pulled in as a dependency. ENC's settings
    // take textures from Assets/Resources only.
    internal sealed class BundleFilter
    {
        public string Directory = "", SubString = "";
        public bool Recursive;
        public int Mode;       // 0 Include, 1 Exclude, 2 ExcludeDirectoryBySubString
        public int TypeMask;   // AssetType flags: Texture = 1
    }

    /// <summary>Every AssetBundleBuildSettings asset of the project, each as its list of filters. Empty when there is none.</summary>
    internal static List<List<BundleFilter>> ModBundleFilters()
    {
        var all = new List<List<BundleFilter>>();
        foreach (string guid in AssetDatabase.FindAssets("t:AssetBundleBuildSettings"))
            foreach (var o in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GUIDToAssetPath(guid)))
            {
                if (o == null || o.GetType().Name != "AssetBundleBuildSettings") continue;
                using (var so = new SerializedObject(o))
                {
                    var filters = so.FindProperty("filters");
                    if (filters == null || !filters.isArray) continue;
                    var list = new List<BundleFilter>();
                    for (int i = 0; i < filters.arraySize; i++)
                    {
                        var f = filters.GetArrayElementAtIndex(i);
                        list.Add(new BundleFilter
                        {
                            Directory = f.FindPropertyRelative("Directory")?.stringValue ?? "",
                            SubString = f.FindPropertyRelative("SubString")?.stringValue ?? "",
                            Recursive = f.FindPropertyRelative("Recursive")?.boolValue ?? false,
                            Mode = f.FindPropertyRelative("Mode")?.intValue ?? 0,
                            TypeMask = f.FindPropertyRelative("TypeMask")?.intValue ?? 0,
                        });
                    }
                    all.Add(list);
                }
            }
        return all;
    }

    /// <summary>
    /// Whether one of the project's bundles takes this texture (by the filters' rule); null when the project has no
    /// build settings to tell.
    /// </summary>
    internal static bool? InModBundle(string assetPath, IList<List<BundleFilter>> settings)
    {
        if (settings == null || settings.Count == 0 || string.IsNullOrEmpty(assetPath)) return null;
        foreach (var filters in settings)
        {
            bool taken = false;
            foreach (var f in filters) if (f.Mode == 0 && (f.TypeMask & 1) != 0 && FilterCovers(f, assetPath)) taken = true;
            foreach (var f in filters) if (f.Mode == 1 && (f.TypeMask & 1) != 0 && FilterCovers(f, assetPath)) taken = false;
            foreach (var f in filters) if (f.Mode == 2 && (System.IO.Path.GetDirectoryName(assetPath) ?? "").Contains(f.SubString ?? "")) taken = false;
            if (taken) return true;
        }
        return false;
    }

    // the filter's folder under Assets/, and every folder below it when Recursive
    static bool FilterCovers(BundleFilter f, string assetPath)
    {
        string folder = ("Assets/" + (f.Directory ?? "")).Replace('\\', '/').TrimEnd('/');
        string path = assetPath.Replace('\\', '/');
        string directory = (System.IO.Path.GetDirectoryName(path) ?? "").Replace('\\', '/');
        return f.Recursive ? path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase) : string.Equals(directory, folder, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The folders the bundles take textures from, for the side strip ("Assets/Resources (and below)").</summary>
    internal static string BundleTextureFolders(IList<List<BundleFilter>> settings)
    {
        var folders = new List<string>();
        if (settings != null)
            foreach (var filters in settings)
                foreach (var f in filters)
                    if (f.Mode == 0 && (f.TypeMask & 1) != 0)
                    {
                        string name = "Assets/" + f.Directory + (f.Recursive ? " (and below)" : "");
                        if (!folders.Contains(name)) folders.Add(name);
                    }
        return string.Join(", ", folders);
    }
    /// <summary>
    /// The two image entries of a technology's mapper that show its picture: the card on the tech screen, and the
    /// popup when it is researched. In all 214 of ENC's mappers they hold the same image. The third, "Picto", is the
    /// small symbol (always one of the game's own in ENC) and is not touched.
    /// </summary>
    public static readonly string[] TechnologyImageKeys = { CardImageKey, "TechnologyPopupBackground" };

    /// <summary>Writes the mapper's Title or Description (a string field): the text as the game shows it, in every language.</summary>
    public static bool WriteText(UnityEngine.Object mapper, string field, string text)
    {
        var f = mapper?.GetType().GetField(field, ALL);
        if (f == null || f.FieldType != typeof(string)) return false;
        f.SetValue(mapper, text ?? "");
        return true;
    }

    /// <summary>
    /// A Unity GUID text as the four ints an Amplitude Guid stores (the reverse of AmplitudeGuidToUnity: each byte
    /// low nibble first, the bytes of each int low to high). False for anything that is not 32 hex digits.
    /// </summary>
    internal static bool UnityGuidToAmplitude(string unityGuid, out int a, out int b, out int c, out int d)
    {
        a = b = c = d = 0;
        if (unityGuid == null || unityGuid.Length != 32) return false;
        var words = new int[4];
        for (int w = 0; w < 4; w++)
            for (int i = 0; i < 4; i++)
            {
                int low = HexDigit(unityGuid[w * 8 + i * 2]), high = HexDigit(unityGuid[w * 8 + i * 2 + 1]);
                if (low < 0 || high < 0) return false;
                words[w] |= ((high << 4) | low) << (8 * i);
            }
        a = words[0]; b = words[1]; c = words[2]; d = words[3];
        return true;
    }

    static int HexDigit(char ch) =>
        ch >= '0' && ch <= '9' ? ch - '0' : ch >= 'a' && ch <= 'f' ? ch - 'a' + 10 : ch >= 'A' && ch <= 'F' ? ch - 'A' + 10 : -1;

    /// <summary>
    /// Writes one image into a mapper's Images list under each of `keys`: the FIRST entry of a key (the one the game
    /// and ImageOf read) gets the image; a key the list does not have gets an entry of its own at the end. Through the
    /// serialized form, as ImageOf reads it. False when the GUID is not one, or the mapper has no Images list.
    /// </summary>
    public static bool WriteImage(UnityEngine.Object mapper, string[] keys, string unityGuid)
    {
        if (mapper == null || keys == null || !UnityGuidToAmplitude(unityGuid, out int a, out int b, out int c, out int d)) return false;
        using (var so = new SerializedObject(mapper))
        {
            var images = so.FindProperty("Images");
            if (images == null || !images.isArray) return false;
            foreach (string key in keys)
            {
                SerializedProperty entry = null;
                for (int i = 0; i < images.arraySize && entry == null; i++)
                    if (images.GetArrayElementAtIndex(i).FindPropertyRelative("serializableKey")?.stringValue == key) entry = images.GetArrayElementAtIndex(i);
                if (entry == null)
                {
                    images.arraySize++;
                    entry = images.GetArrayElementAtIndex(images.arraySize - 1);
                    var keyProperty = entry.FindPropertyRelative("serializableKey");
                    if (keyProperty == null) return false;
                    keyProperty.stringValue = key;
                }
                var guid = entry.FindPropertyRelative("Value")?.FindPropertyRelative("guid");
                SerializedProperty pa = guid?.FindPropertyRelative("a"), pb = guid?.FindPropertyRelative("b"), pc = guid?.FindPropertyRelative("c"), pd = guid?.FindPropertyRelative("d");
                if (pa == null || pb == null || pc == null || pd == null) return false;
                pa.intValue = a; pb.intValue = b; pc.intValue = c; pd.intValue = d;
            }
            so.ApplyModifiedPropertiesWithoutUndo();   // a Save is not part of Undo (see TechTreeWindow.CommitChanges)
        }
        return true;
    }

    public static void WritePosition(UnityEngine.Object mapper, int x, int y)
    {
        var t = mapper.GetType();
        t.GetField("TechTreeX", ALL)?.SetValue(mapper, x);
        t.GetField("TechTreeY", ALL)?.SetValue(mapper, y);
    }

    // ── Visibility on the game's tech screen ──────────────────────────────────
    public const int VisibilityAlways = -1, VisibilityNever = 0;

    /// <summary>The game shows a card for the technology on its tech screen (the TechnologyScreen bit is set).</summary>
    internal static bool OnTechScreen(int visibility) => (visibility & 1) != 0;

    internal static string VisibilityName(int visibility) => visibility switch
    {
        -1 => "Always",
        0 => "Never",
        1 => "TechnologyScreen",
        2 => "ControlBannerTechnologyPopup",
        _ => visibility.ToString(),
    };

    /// <summary>The definition's Visibility as its number; Always when the definition has no such field.</summary>
    internal static int ReadVisibility(UnityEngine.Object def)
    {
        object v = def?.GetType().GetField("Visibility", ALL)?.GetValue(def);
        try { return v == null ? VisibilityAlways : Convert.ToInt32(v); }
        catch (Exception) { return VisibilityAlways; }
    }

    public static bool WriteVisibility(UnityEngine.Object def, int visibility)
    {
        var f = def.GetType().GetField("Visibility", ALL);
        if (f == null) return false;
        f.SetValue(def, f.FieldType.IsEnum ? Enum.ToObject(f.FieldType, visibility) : Convert.ChangeType(visibility, f.FieldType));
        return true;
    }

    // ── Eras ──────────────────────────────────────────────────────────────────
    /// <summary>One era of the project (an EraDefinition): its name, as a technology's EraReference holds it, and the game's index.</summary>
    public sealed class Era
    {
        public string Name = "";
        public int Index;
        /// <summary>
        /// The era's research cost per technology tier, as the name of its cost formula (EraDefinition.
        /// TechnologyCostRpnPerTier, by TechnologyTier). "" where the era names none: the game then leaves that tier's
        /// cost at zero (DepartmentOfScience, UpdateCurrentTechnologyEraIfNeeded / UpdateInitialCosts). Null when not read.
        /// </summary>
        public string[] TierCosts;
    }

    /// <summary>
    /// The project's eras, by index. A copy under Databases wins over the reference folder's, which wins over any
    /// other, as for the UI mappers of the unlocks. Empty when the project holds no era definitions (or not the
    /// game's types).
    /// </summary>
    internal static List<Era> Eras() => Eras(ReferenceFolder);

    /// <summary>The same, with the reference folder given (the drill: the machine's EditorPrefs are not its to read or write).</summary>
    internal static List<Era> Eras(string refRoot)
    {
        var type = FindType("Amplitude.Mercury.Data.Simulation.EraDefinition");
        if (type == null) return new List<Era>();
        var f_index = type.GetField("EraIndex", ALL);
        if (f_index == null) return new List<Era>();   // not the game's shape: no eras rather than every era at index 0
        var eras = new Dictionary<string, Era>(StringComparer.Ordinal);
        var ranks = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var o in LoadAllOfType(type))
        {
            if (string.IsNullOrEmpty(o.name)) continue;
            int rank = Under(o, DatabasesRoot) ? 2 : Under(o, refRoot) ? 1 : 0;
            if (ranks.TryGetValue(o.name, out int had) && had >= rank) continue;
            int index;
            object value = f_index.GetValue(o);
            if (value == null) continue;
            try { index = Convert.ToInt32(value); }
            catch (Exception) { continue; }
            eras[o.name] = new Era { Name = o.name, Index = index, TierCosts = TierCostsOf(o) }; ranks[o.name] = rank;
        }
        return eras.Values.OrderBy(e => e.Index).ThenBy(e => e.Name, StringComparer.Ordinal).ToList();
    }

    // EraDefinition.TechnologyCostRpnPerTier: { Tier, TechnologyCostRpnReference } per entry, placed by its Tier
    static string[] TierCostsOf(UnityEngine.Object era)
    {
        if (!(era.GetType().GetField("TechnologyCostRpnPerTier", ALL)?.GetValue(era) is System.Collections.IEnumerable entries)) return null;
        var costs = new List<string>();
        foreach (object entry in entries)
        {
            if (entry == null) continue;
            int tier;
            try { tier = Convert.ToInt32(entry.GetType().GetField("Tier", ALL)?.GetValue(entry)); }
            catch (Exception) { continue; }
            if (tier < 0 || tier > 16) continue;
            while (costs.Count <= tier) costs.Add("");
            costs[tier] = ResolveReferenceName(entry.GetType().GetField("TechnologyCostRpnReference", ALL)?.GetValue(entry));
        }
        return costs.ToArray();
    }

    /// <summary>
    /// Writes the technology's era (TechnologyDefinition.EraReference) through the asset's SERIALIZED form, the one
    /// string the file holds for it (EraReference.serializableElementName). The reference's other fields are the
    /// game's own, rebuilt from that string when the object is read; a write by reflection would have to know them.
    /// </summary>
    public static bool WriteEra(UnityEngine.Object def, string era)
    {
        if (def == null || string.IsNullOrEmpty(era)) return false;
        using (var so = new SerializedObject(def))
        {
            var name = so.FindProperty("EraReference")?.FindPropertyRelative("serializableElementName");
            if (name == null || name.propertyType != SerializedPropertyType.String) return false;
            name.stringValue = era;
            so.ApplyModifiedPropertiesWithoutUndo();   // a Save is not part of Undo (see TechTreeWindow.CommitChanges)
        }
        // The game's reference (a struct) also keeps the name as a StaticString, ElementName, built from that string by
        // InitializeStaticStrings and not serialized. In memory it still named the old era after the write (review of
        // 2026-11-22, executed on the game's own type); the game builds it again when it loads its databases, but
        // editor code that reads it would see the old era until then.
        var field = def.GetType().GetField("EraReference", ALL);
        object reference = field?.GetValue(def);
        var initialize = reference?.GetType().GetMethod("InitializeStaticStrings", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
        if (initialize != null)
        {
            try { initialize.Invoke(reference, null); field.SetValue(def, reference); }   // boxed: set back for a struct
            catch (Exception) { }   // the asset is written; only the in-memory name is not refreshed
        }
        return true;
    }

    /// <summary>The technology's era as its definition holds it; "" when it has none.</summary>
    internal static string ReadEra(UnityEngine.Object def) =>
        def == null ? "" : ResolveReferenceName(def.GetType().GetField("EraReference", ALL)?.GetValue(def));

    /// <summary>
    /// Saves the effect arrays together. Odin writes the assigned arrays during OnBeforeSerialize.
    /// Restore the previous arrays if Unity leaves any of the definitions unsaved.
    /// </summary>
    internal static bool SaveEffects(Dictionary<UnityEngine.Object, List<object>> effectsByDefinition)
    {
        var writes = new List<(UnityEngine.Object Definition, FieldInfo Field, object Previous, Array Next)>();
        foreach (var pair in effectsByDefinition)
        {
            var array = EffectsArray(pair.Key, pair.Value, out var field);
            if (array == null || field.IsInitOnly)
            {
                Debug.LogWarning($"[TechTree] {pair.Key.name} cannot store the planned effects.");
                return false;
            }
            writes.Add((pair.Key, field, field.GetValue(pair.Key), array));
        }
        try
        {
            foreach (var write in writes)
            {
                write.Field.SetValue(write.Definition, write.Next);
                EditorUtility.SetDirty(write.Definition);
            }
            AssetDatabase.SaveAssets();
            if (writes.All(write => write.Definition != null && !EditorUtility.IsDirty(write.Definition))) return true;
        }
        catch (Exception e) { Debug.LogWarning("[TechTree] Saving unlock effects failed: " + e.Message); }

        foreach (var write in writes)
        {
            if (write.Definition == null) continue;
            write.Field.SetValue(write.Definition, write.Previous);
            EditorUtility.SetDirty(write.Definition);
        }
        Debug.LogWarning("[TechTree] Unity did not save every definition. The previous effect lists were restored in memory and will be saved with the other asset changes.");
        return false;
    }

    static Array EffectsArray(UnityEngine.Object def, IList<object> effects, out FieldInfo field)
    {
        field = def == null ? null : FieldOf(def.GetType(), "SimulationEventEffects");
        var element = field != null && field.FieldType.IsArray ? field.FieldType.GetElementType() : null;
        if (element == null || effects == null) return null;
        var array = Array.CreateInstance(element, effects.Count);
        for (int i = 0; i < effects.Count; i++)
        {
            if (effects[i] != null && !element.IsInstanceOfType(effects[i])) return null;
            array.SetValue(effects[i], i);
        }
        return array;
    }

    static FieldInfo FieldOf(Type type, string name)
    {
        for (var t = type; t != null; t = t.BaseType)
        {
            var f = t.GetField(name, ALL | BindingFlags.DeclaredOnly);
            if (f != null) return f;
        }
        return null;
    }

    public static bool WritePrereqs(UnityEngine.Object def, string[] names)
    {
        var f_prereq = def.GetType().GetField("TechnologyPrerequisite", ALL);
        var prereqObj = f_prereq?.GetValue(def);
        if (prereqObj == null) return false;
        var f_names = prereqObj.GetType().GetField("SerializableTechnologyNames", ALL);
        if (f_names == null) return false;
        f_names.SetValue(prereqObj, names);
        if (prereqObj.GetType().IsValueType) f_prereq.SetValue(def, prereqObj);  // struct write-back
        return true;
        // The runtime-resolved TechnologyNames (StaticString[]) is rebuilt from
        // SerializableTechnologyNames on load, so only the serializable form is written.
    }

    // ── Verification dump ─────────────────────────────────────────────────────
    [MenuItem("Tools/HAF/Tech Tree/Diagnose Mod Split")]
    static void DiagnoseModSplit()
    {
        DiagnoseModSplit(DefaultModPath);
    }

    public static void DiagnoseModSplit(string modPath)
    {
        var techType   = FindType("Amplitude.Mercury.Data.Simulation.TechnologyDefinition");
        var mapperType = FindType("Amplitude.Mercury.UI.TechnologyUIMapper");
        string refRoot = ReferenceFolder;
        var sb = new StringBuilder();
        sb.AppendLine("=== Mod-split diagnostic ===");
        sb.AppendLine($"reference (read-only) = \"{refRoot}\"");
        sb.AppendLine($"databases (shippable) = \"{DatabasesRoot}\"");
        sb.AppendLine($"copy-on-write target  = \"{modPath}\"\n");

        void Report(string label, Type t)
        {
            if (t == null) { sb.AppendLine($"{label}: TYPE NOT FOUND\n"); return; }
            int inDb = 0, inRef = 0, elsewhere = 0;
            var dbFolders = new Dictionary<string, int>();
            foreach (var o in LoadAllOfType(t))
            {
                var p = AssetDatabase.GetAssetPath(o);
                if (Under(o, DatabasesRoot))
                {
                    inDb++;
                    var dir = System.IO.Path.GetDirectoryName(p)?.Replace('\\', '/') ?? "";
                    dbFolders[dir] = dbFolders.TryGetValue(dir, out var c) ? c + 1 : 1;
                }
                else if (Under(o, refRoot)) inRef++;
                else elsewhere++;
            }
            sb.AppendLine($"{label}: {inDb} in Databases, {inRef} reference-only, {elsewhere} elsewhere(ignored)");
            foreach (var kv in dbFolders.OrderByDescending(k => k.Value).Take(12))
                sb.AppendLine($"      [{kv.Value,4}]  {kv.Key}");
            if (inDb == 0)
                sb.AppendLine("      (NONE in Databases — if techs should be editable, check that they were imported there)");
            sb.AppendLine();
        }

        Report("TechnologyDefinition", techType);
        Report("TechnologyUIMapper", mapperType);
        Debug.Log(sb.ToString());
    }

    [MenuItem("Tools/HAF/Tech Tree/Dump Data")]
    static void DumpData()
    {
        var nodes = Build();
        var sb = new StringBuilder();
        sb.AppendLine($"=== Tech Tree: {nodes.Count} technologies ===\n");

        int noPos = nodes.Count(n => n.BaseX == 0 && n.BaseY == 0);
        int noLabel = nodes.Count(n => n.Label == n.TitleKey || n.Label == n.Name);
        int modded = nodes.Count(n => n.AnyModded);
        sb.AppendLine($"warnings: {noPos} no position, {noLabel} unresolved label · {modded} modded\n");

        foreach (var n in nodes.OrderBy(n => n.Era).ThenBy(n => n.BaseX).ThenBy(n => n.BaseY))
        {
            string mod = n.AnyModded ? $" [{(n.DefModded ? "def" : "")}{(n.DefModded && n.MapperModded ? "+" : "")}{(n.MapperModded ? "map" : "")}]" : "";
            sb.AppendLine($"({n.BaseX,3},{n.BaseY,2}) [{n.Era}/{n.Tier}]{mod} {n.Name}");
            sb.AppendLine($"        \"{n.Label}\"");
            if (n.BasePrereqs.Length > 0)
                sb.AppendLine($"        <= {string.Join("  OR  ", n.BasePrereqs)}");
        }
        Debug.Log(sb.ToString());
    }
}
