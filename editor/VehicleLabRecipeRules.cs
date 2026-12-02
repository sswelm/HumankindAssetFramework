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
using System.Globalization;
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

    /// <summary>Is the window on another source file than the loaded recipe states ON DISK? Not when no recipe is loaded or
    /// when its file states no source (the window asks about that case itself). A window WITHOUT a source is another
    /// source too (second review, 2026-12-02): a recipe saved with an emptied Raw model states none from then on.</summary>
    public static bool SourceChanged(string loadedRecipe, string loadedRecipeSource, string srcFile)
        => !string.IsNullOrEmpty(loadedRecipe) && !string.IsNullOrWhiteSpace(loadedRecipeSource) && !SameSource(loadedRecipeSource, srcFile);

    /// <summary>The button that gives an answer. The dialog is built from this (EditorUtility.DisplayDialogComplex numbers its
    /// buttons ok 0, cancel 1, alt 2 - the Choice values), so a label cannot end up on another answer's button.</summary>
    public static string Button(Choice c) => c == Choice.NewRecipe ? "New recipe" : c == Choice.Repoint ? "Re-point" : "Cancel";

    /// <summary>The file the parts list was probed from when that is ANOTHER file than Raw model holds, else null (also for a
    /// session that has not probed: a loaded recipe's parts are the recipe's own). <paramref name="probedStamp"/> is
    /// VehicleLabRules.SourceStamp's text: one "label TAB path TAB ..." line per file, the first model's label "Raw model".
    /// A file rewritten in place is not this rule's business (Generate re-probes it); a parts list from another PATH is: saved
    /// as it is, the recipe pairs one model's parts with another's source, and no question about the recipe's source catches
    /// it, because recipe and window agree (the Barbaros probed, then the Centurion's path put back).</summary>
    public static string ProbedFromAnother(string probedStamp, string srcFile)
    {
        foreach (string line in (probedStamp ?? "").Split((char)10))
        {
            var f = line.Split((char)9);
            if (f.Length >= 2 && f[0] == "Raw model") return SameSource(f[1], srcFile) ? null : f[1];
        }
        return null;
    }

    /// <summary>Keep the model's name unless it would target the loaded recipe. For that collision, offer a free numbered name.</summary>
    public static string NewRecipeName(string loadedRecipe, string srcFile, Func<string, bool> exists)
    {
        string own = OwnName(srcFile);
        if (!SameSource(loadedRecipe, own)) return own;
        for (int i = 2; ; i++)
        {
            string candidate = own + "_" + i.ToString(CultureInfo.InvariantCulture);
            if (!exists(candidate + ".json")) return candidate;
        }
    }

    /// <summary>Where a re-pointed recipe's old state is kept, beside the one-deep .bak~ that the next Save replaces: named
    /// after the source it was for. Keep earlier backups even when two source files share a name.</summary>
    public static string RepointBackupName(string loadedRecipe, string loadedRecipeSource, Func<string, bool> exists)
    {
        string prefix = loadedRecipe + ".json." + (string.IsNullOrWhiteSpace(loadedRecipeSource) ? "unknown-source" : OwnName(loadedRecipeSource));
        string candidate = prefix + ".bak~";
        for (int i = 2; exists(candidate); i++)
            candidate = prefix + "." + i.ToString(CultureInfo.InvariantCulture) + ".bak~";
        return candidate;
    }
}
