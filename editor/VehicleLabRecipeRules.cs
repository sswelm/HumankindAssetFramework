// VehicleLabRecipeRules.cs - which recipe file a Vehicle Lab Save writes (2026-12-02). Plain rules, no Unity types, so the unit
// tests hold them (Tests/VehicleLabRulesTests.cs); VehicleLabWindow.SaveRecipe calls them, and tools/vehiclelab_save_unity_drill.sh
// presses the real Save in a batch Unity project.
using System;

public static class VehicleLabRecipeRules
{
    /// <summary>The recipe a Vehicle Lab Save writes, by name (no extension). A recipe's identity is the name it was loaded
    /// under - unless that recipe ON DISK belongs to another source model than the window now holds. Then the window is on a
    /// new model (the user browsed to it with the old recipe still loaded), and the Save goes to the new model's own name;
    /// otherModel says so, and the loaded recipe is not touched. 2026-12-02: with the Centurion's recipe loaded and the
    /// Barbaros browsed in, two Saves put the Barbaros into rss_centurion_split_fused.json and then into its .bak~ - the
    /// Centurion's 3,194 marked parts were gone from the project.
    /// loadedRecipeSource is the srcFile inside the loaded recipe's file as it is on disk now (null or blank: no such file,
    /// or none stated - the loaded name stands). The same file name in another folder is the same model moved.</summary>
    public static string SaveName(string loadedRecipe, string loadedRecipeSource, string srcFile, out bool otherModel)
    {
        otherModel = false;
        string own = System.IO.Path.GetFileNameWithoutExtension(string.IsNullOrEmpty(srcFile) ? "vehicle" : srcFile);
        if (string.IsNullOrEmpty(loadedRecipe)) return own;
        if (string.IsNullOrWhiteSpace(loadedRecipeSource) || string.IsNullOrWhiteSpace(srcFile)) return loadedRecipe;
        string a = loadedRecipeSource.Trim().Replace((char)92, '/'), b = srcFile.Trim().Replace((char)92, '/');   // 92: the backslash
        if (string.Equals(a, b, StringComparison.OrdinalIgnoreCase)) return loadedRecipe;
        if (string.Equals(System.IO.Path.GetFileName(a), System.IO.Path.GetFileName(b), StringComparison.OrdinalIgnoreCase)) return loadedRecipe;
        if (string.Equals(own, loadedRecipe, StringComparison.OrdinalIgnoreCase)) return loadedRecipe;
        otherModel = true;
        return own;
    }
}
