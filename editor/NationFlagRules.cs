// NationFlagRules.cs (HAF editor) - the rules of the Nation Flags window (Tools > HAF > Nation Flags, 2026-12-16).
//
// WHY. A unit's flag takes its owner's colour (the Factory's "Flags in the owner's colour", the Vehicle Lab's Banner
// role). The user's next step (2026-12-15: "the flag should project the countries flag when configured or keep it
// unchanged ... we would need a separate dialog to configure every nation flag") is a flag PICTURE per nation: the
// Dutch tricolour on a ship of the Dutch. This file and NationFlagStore.cs are that dialog's half: which nations
// there are, where a nation's picture is kept, how large it may be. The pictures reach the game through the bake
// (editor/NationFlagBake.cs: the Flag part as a draw piece of its own, and a copy mapped for a picture) and the plugin
// (Patches/UniversalInject.NationFlags.cs: that copy drawn with the picture of the owner's nation). This file is
// compiled into the plugin too, so the folder, a nation's file name and the two pieces' names are one source.
//
// THE STORE IS THE FOLDER. A nation has a flag when <pack>/flags/<nation id>.png exists; there is no settings file
// beside it. One writer (the editor), no version to keep in step, nothing to parse, and a file a person can drop in
// or delete by hand means what it looks like it means.
//
// A NATION is one of the game's cultures: a FactionDefinition named "Civilization_Era<n>_<Name>" (87 of them with
// the four DLCs and the default tribe). The names below are read from the game's own definitions; a project that
// holds more (a mod's own culture) adds them through Nations(found). No Unity in this file: the tests run it.
using System;
using System.Collections.Generic;
using System.Text;

public static class NationFlagRules
{
    /// <summary>The pack's subfolder that holds the pictures, beside skins/ and sounds/.</summary>
    public const string FolderName = "flags";

    /// <summary>The longest side a stored picture may have. A flag covers a few dozen pixels of the screen; this is
    /// far above that and keeps a photograph from shipping at eight thousand pixels.</summary>
    public const int MaxSide = 1024;

    const string Prefix = "Civilization_Era";

    /// <summary>The draw piece that is a model's Flag part, cut out of the body by the bake. Named as an overflow chunk
    /// (the plugin draws every mesh whose name starts with <c>name_ModelMesh_</c>), so the model draws whole on a plugin
    /// that knows nothing of nation flags.</summary>
    public static string FlagChunkOf(string resourceName) => resourceName + "_ModelMesh_Flag";

    /// <summary>The copy of the Flag part whose texture coordinates run 0..1 across a flag picture. Not an overflow
    /// chunk by its name: it is drawn only for a unit whose owner's nation has a picture.</summary>
    public static string PictureMeshOf(string resourceName) => resourceName + "_NationFlagMesh";

    /// <summary>The game's eras by number, as the game names them.</summary>
    [HumankindAssetFramework.ProcessLived("literal table: the game's eras by number")]
    public static readonly string[] EraNames = { "Neolithic", "Ancient", "Classical", "Medieval", "Early Modern", "Industrial", "Contemporary" };

    /// <summary>The nations of the game with its four DLCs, by era and name (read from the game's CivilizationDefinition assets, 2026-12-16).</summary>
    [HumankindAssetFramework.ProcessLived("literal table: the game's own nations")]
    public static readonly string[] BuiltIn =
    {
        // era 0
        "Civilization_Era0_DefaultTribe",
        // era 1
        "Civilization_Era1_AboriginalAustralia", "Civilization_Era1_Assyria", "Civilization_Era1_Babylon", "Civilization_Era1_Bantu", "Civilization_Era1_Caral",
        "Civilization_Era1_EgyptianKingdom", "Civilization_Era1_HarappanCivilization", "Civilization_Era1_HittiteEmpire", "Civilization_Era1_MycenaeanCivilization",
        "Civilization_Era1_Nubia", "Civilization_Era1_OlmecCivilization", "Civilization_Era1_Phoenicia", "Civilization_Era1_Sumer", "Civilization_Era1_ZhouChina",
        // era 2
        "Civilization_Era2_AksumiteEmpire", "Civilization_Era2_AncientGreece", "Civilization_Era2_Carthage", "Civilization_Era2_CelticCivilization", "Civilization_Era2_Garamantes",
        "Civilization_Era2_Goths", "Civilization_Era2_HanChina", "Civilization_Era2_Huns", "Civilization_Era2_MauryaEmpire", "Civilization_Era2_MayaCivilization",
        "Civilization_Era2_Nazca", "Civilization_Era2_PacificPolynesians", "Civilization_Era2_Persia", "Civilization_Era2_RomanEmpire",
        // era 3
        "Civilization_Era3_AztecEmpire", "Civilization_Era3_BulgarianEmpire", "Civilization_Era3_Byzantium", "Civilization_Era3_FrankishKingdom", "Civilization_Era3_GhanaEmpire",
        "Civilization_Era3_HolyRomanEmpire", "Civilization_Era3_KhmerEmpire", "Civilization_Era3_MedievalEngland", "Civilization_Era3_Mississippi", "Civilization_Era3_MongolEmpire",
        "Civilization_Era3_RapaNui", "Civilization_Era3_Swahili", "Civilization_Era3_Taino", "Civilization_Era3_UmayyadCaliphate", "Civilization_Era3_Vikings",
        // era 4
        "Civilization_Era4_CaribbeanPirates", "Civilization_Era4_Holland", "Civilization_Era4_Inca", "Civilization_Era4_IroquoisConfederacy", "Civilization_Era4_JoseonKorea",
        "Civilization_Era4_Maasai", "Civilization_Era4_MaoriIwi", "Civilization_Era4_MingChina", "Civilization_Era4_MughalEmpire", "Civilization_Era4_OttomanEmpire",
        "Civilization_Era4_PolishKingdom", "Civilization_Era4_Spain", "Civilization_Era4_Swiss", "Civilization_Era4_TokugawaShogunate", "Civilization_Era4_VenetianRepublic",
        // era 5
        "Civilization_Era5_AfsharidPersia", "Civilization_Era5_Argentina", "Civilization_Era5_AustriaHungary", "Civilization_Era5_BritishEmpire", "Civilization_Era5_Ethiopia",
        "Civilization_Era5_FrenchRepublic", "Civilization_Era5_Germany", "Civilization_Era5_HawaiiKingdom", "Civilization_Era5_Italy", "Civilization_Era5_Mexico",
        "Civilization_Era5_RussianEmpire", "Civilization_Era5_Scotland", "Civilization_Era5_Siam", "Civilization_Era5_ZuluKingdom",
        // era 6
        "Civilization_Era6_Australia", "Civilization_Era6_Brazil", "Civilization_Era6_China", "Civilization_Era6_Cuba", "Civilization_Era6_Egypt", "Civilization_Era6_India",
        "Civilization_Era6_Japan", "Civilization_Era6_NewZealand", "Civilization_Era6_Nigeria", "Civilization_Era6_Singapore", "Civilization_Era6_Sweden", "Civilization_Era6_Turkey",
        "Civilization_Era6_USA", "Civilization_Era6_USSR",
    };

    /// <summary>
    /// True for a name this window takes as a nation's: "Civilization_Era", one digit, "_", then a name of letters,
    /// digits and "_" that starts with a letter or a digit. The id becomes a file name, so nothing else may pass: no
    /// dot, no slash, no space.
    /// </summary>
    public static bool IsNationId(string id)
    {
        if (id == null || id.Length <= Prefix.Length + 2 || !id.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        if (id[Prefix.Length] < '0' || id[Prefix.Length] > '9' || id[Prefix.Length + 1] != '_') return false;
        if (id[Prefix.Length + 2] == '_') return false;   // "Civilization_Era4__" has no name to show
        for (int i = Prefix.Length + 2; i < id.Length; i++)
        {
            char c = id[i];
            if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')) return false;
        }
        return true;
    }

    /// <summary>
    /// The id a file's name stands for among `known` ids: itself when listed; the listed id that differs only in letter
    /// case (Windows holds one file for HOLLAND.png and Holland.png, and the file's own spelling is whatever it was
    /// first written with); else itself, a nation no list knows. The window shows that one as a row of its own, so a
    /// misspelt file is seen where it would otherwise be copied to the game unseen.
    /// </summary>
    public static string Canonical(string id, ICollection<string> known)
    {
        if (id == null || known == null || known.Contains(id)) return id;
        foreach (string listed in known) if (string.Equals(listed, id, StringComparison.OrdinalIgnoreCase)) return listed;
        return id;
    }

    /// <summary>The era in a nation's id, 0..9; -1 for a name that is no nation's.</summary>
    public static int EraOf(string id) => IsNationId(id) ? id[Prefix.Length] - '0' : -1;

    /// <summary>"Era 4 - Early Modern"; an era the game has no name for is "Era 8".</summary>
    public static string EraTitle(int era) => era >= 0 && era < EraNames.Length ? "Era " + era + " - " + EraNames[era] : "Era " + era;

    /// <summary>
    /// The id's own name in words: "Civilization_Era4_TokugawaShogunate" is "Tokugawa Shogunate", "..._USA" is "USA",
    /// "..._DLC1_Foo" is "DLC1 Foo". What the list shows when the project holds no translation of the nation's title.
    /// </summary>
    public static string PlainName(string id)
    {
        if (!IsNationId(id)) return id ?? "";
        string name = id.Substring(Prefix.Length + 2);
        var words = new StringBuilder(name.Length + 4);
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '_') { if (words.Length > 0 && words[words.Length - 1] != ' ') words.Append(' '); continue; }
            bool upper = c >= 'A' && c <= 'Z';
            // a word starts at a capital that follows a small letter or a digit, or that a small letter follows (the A of "USAir")
            if (upper && i > 0 && words.Length > 0 && words[words.Length - 1] != ' ')
            {
                char before = name[i - 1];
                bool afterSmall = (before >= 'a' && before <= 'z') || (before >= '0' && before <= '9');
                bool beforeSmall = i + 1 < name.Length && name[i + 1] >= 'a' && name[i + 1] <= 'z' && before >= 'A' && before <= 'Z';
                if (afterSmall || beforeSmall) words.Append(' ');
            }
            words.Append(c);
        }
        return words.ToString().Trim();
    }

    /// <summary>The file a nation's flag is kept in, inside the flags folder.</summary>
    public static string FileOf(string id)
    {
        if (!IsNationId(id)) throw new ArgumentException("not a nation's id: " + id, nameof(id));
        return id + ".png";
    }

    /// <summary>The nation a file in the flags folder belongs to, or null: another extension, or a name that is no nation's id.</summary>
    public static string IdOfFile(string fileName)
    {
        if (fileName == null || !fileName.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        string id = fileName.Substring(0, fileName.Length - 4);
        if (!id.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return null;
        id = Prefix + id.Substring(Prefix.Length);
        return IsNationId(id) ? id : null;
    }

    /// <summary>
    /// Every nation the window lists: the built-in ones and those `found` in the project (a mod's own cultures), each
    /// once, by era and then by id. A found name that is no nation's id is left out.
    /// </summary>
    public static List<string> Nations(IEnumerable<string> found)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var all = new List<string>();
        foreach (string id in BuiltIn) if (seen.Add(id)) all.Add(id);
        if (found != null) foreach (string id in found) if (IsNationId(id) && seen.Add(id)) all.Add(id);
        all.Sort((a, b) => EraOf(a) != EraOf(b) ? EraOf(a).CompareTo(EraOf(b)) : string.CompareOrdinal(a, b));
        return all;
    }

    /// <summary>
    /// The size a picture of `width` x `height` is stored at: itself when its longer side is within MaxSide, else
    /// scaled down to it, the proportions kept and no side below 1.
    /// </summary>
    public static void Fit(int width, int height, out int storedWidth, out int storedHeight)
    {
        if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "a picture has at least one pixel each way");
        int longest = Math.Max(width, height);
        if (longest <= MaxSide) { storedWidth = width; storedHeight = height; return; }
        storedWidth = Math.Max(1, (int)Math.Round(width * (double)MaxSide / longest));
        storedHeight = Math.Max(1, (int)Math.Round(height * (double)MaxSide / longest));
    }

    /// <summary>
    /// True when a nation answers the search box: every word typed is found, letter case aside, in its id, its plain
    /// name or its title in the game ("dutch" finds Civilization_Era4_Holland by its title). Nothing typed finds all.
    /// </summary>
    public static bool Matches(string search, string id, string title)
    {
        if (string.IsNullOrWhiteSpace(search)) return true;
        string hay = ((id ?? "") + "\n" + PlainName(id) + "\n" + (title ?? "")).ToLowerInvariant();
        foreach (string word in search.ToLowerInvariant().Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            if (hay.IndexOf(word, StringComparison.Ordinal) < 0) return false;
        return true;
    }

    /// <summary>The window's three views of the list.</summary>
    public const int ShowAll = 0, ShowWithFlag = 1, ShowWithoutFlag = 2;

    public static bool Shown(int filter, bool hasFlag) => filter == ShowWithFlag ? hasFlag : filter == ShowWithoutFlag ? !hasFlag : true;
}
