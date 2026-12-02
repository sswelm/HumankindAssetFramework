// VehicleLabRecipeRules.cs - which recipe file a Vehicle Lab Save writes (2026-12-02). Plain rules, no Unity types, so the unit
// tests hold them (Tests/VehicleLabRulesTests.cs); VehicleLabWindow.SaveRecipe calls them, and tools/vehiclelab_save_unity_drill.sh
// presses the real Save in a batch Unity project.
//
// A recipe's identity is the name it was loaded under: "re-point, don't re-classify" - load the recipe, Browse to a revised
// export, Probe, Save - is the Lab's normal flow, and eight of the project's 49 recipes live under a name that is not their
// source file's. The same gesture is also how the Centurion's recipe was lost on 2026-12-02: its recipe still loaded, the
// user browsed to ANOTHER vehicle (the Barbaros), and two Saves put the Barbaros into rss_centurion_split_fused.json and then
// into its .bak~. The Lab cannot tell the two apart from the paths (BARBAROS_FBX and BARBAROS_FBX_fbx_split_fused are two
// recipes in one folder), so when the loaded recipe on disk names another source than the window holds, Save asks once:
// re-point this recipe, or save a new one.
using System;
using System.Text;

public static class VehicleLabRecipeRules
{
    /// <summary>What the user answers when the loaded recipe is for another source file.</summary>
    public enum Choice { NewRecipe = 0, Cancel = 1, Repoint = 2 }

    /// <summary>The name a recipe takes from its source model: the file name without its extension, with nothing a file name
    /// cannot hold; "vehicle" when that leaves nothing (no source, a folder path). Never throws: a path pasted with quotes
    /// or another character Path refuses must not end a Save in an exception.</summary>
    public static string OwnName(string srcFile)
    {
        string s = Norm(srcFile);
        int slash = s.LastIndexOf('/');
        if (slash >= 0) s = s.Substring(slash + 1);
        int dot = s.LastIndexOf('.');
        if (dot > 0) s = s.Substring(0, dot);
        var sb = new StringBuilder();
        foreach (char c in s)
            if (c >= ' ' && c != '<' && c != '>' && c != ':' && c != '"' && c != '/' && c != (char)92 && c != '|' && c != '?' && c != '*') sb.Append(c);
        s = sb.ToString().Trim().TrimEnd('.');
        return s.Length == 0 ? "vehicle" : s;
    }

    /// <summary>Two spellings of one file: blanks and quotes around it, either slash, any letter case.</summary>
    public static bool SameSource(string a, string b) => string.Equals(Norm(a), Norm(b), StringComparison.OrdinalIgnoreCase);

    static string Norm(string s) => (s ?? "").Trim().Trim('"').Trim().Replace((char)92, '/');   // 92: the backslash

    /// <summary>Is the window on another source file than the loaded recipe states ON DISK? Not when no recipe is loaded,
    /// when its file states no source (or is gone), or when the window has none.</summary>
    public static bool SourceChanged(string loadedRecipe, string loadedRecipeSource, string srcFile)
        => !string.IsNullOrEmpty(loadedRecipe) && !string.IsNullOrWhiteSpace(loadedRecipeSource) && !string.IsNullOrWhiteSpace(srcFile)
           && !SameSource(loadedRecipeSource, srcFile);

    /// <summary>A new recipe can only be offered when its name would differ from the loaded one's.</summary>
    public static bool CanSaveNew(string loadedRecipe, string srcFile) => !string.Equals(OwnName(srcFile), loadedRecipe ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>The recipe a Save writes, by name (no extension): the loaded one - also when it is re-pointed -, or the
    /// source model's own for a session without a recipe and for the answer "new recipe".</summary>
    public static string SaveName(string loadedRecipe, string srcFile, bool sourceChanged, Choice choice)
        => string.IsNullOrEmpty(loadedRecipe) || (sourceChanged && choice == Choice.NewRecipe) ? OwnName(srcFile) : loadedRecipe;

    /// <summary>Where a re-pointed recipe's old state is kept, beside the one-deep .bak~ that the next Save replaces: named
    /// after the source it was for, so it stays until the same recipe is re-pointed away from that source again.</summary>
    public static string RepointBackupName(string loadedRecipe, string loadedRecipeSource) => loadedRecipe + ".json." + OwnName(loadedRecipeSource) + ".bak~";
}
