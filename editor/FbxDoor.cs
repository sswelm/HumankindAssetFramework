// FbxDoor.cs - the Unity side of the .fbx door (FbxConvert): the conversion's progress bar and dialogs, and the texture
// rows the Model Cutter and the Model Fuser show under their source field while they work on a converted .fbx (2026-11-28).
// Every conversion runs after the GUI pass (EditorApplication.delayCall): a modal dialog in the middle of an IMGUI pass
// leaves Unity's layout groups unbalanced (MaxImport.ExitGuiAfterDialogs).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class FbxDoor
{
    // the last "Texture folder…" result, shown under the rows of the .fbx it was for (a session note, not saved)
    static string folderNote = "", folderNoteFbx = "", lastFolder = "";

    /// <summary>Converts `fbxPath` to `name_fbx.glb` beside it with the picks given (null: the ones kept beside the copy) and
    /// calls `onConverted(glb, rows, unchanged)` - `unchanged`: the copy already held exactly these bytes and was not written
    /// (a tool keeps its marks then); on a failure, a declined overwrite or a file the reader leaves to Blender the user is
    /// told and nothing is called. Runs after the current GUI pass.</summary>
    public static void ConvertLater(string fbxPath, IList<FbxTextureRow> picks, Action<string, List<FbxTextureRow>, bool> onConverted)
    {
        string fbx = fbxPath.Trim().Replace('\\', '/');
        var copy = picks == null ? null : new List<FbxTextureRow>(picks);
        EditorApplication.delayCall += () =>
        {
            string glb = Convert(fbx, copy, out var rows, out bool unchanged);
            if (glb != null) onConverted(glb, rows, unchanged);
        };
    }

    /// <summary>The conversion with its dialogs; the .glb's path, or null (the user has been told).</summary>
    public static string Convert(string fbx, IList<FbxTextureRow> picks, out List<FbxTextureRow> rows, out bool unchanged)
    {
        rows = null; unchanged = false;
        string target;
        try { target = FbxConvert.DefaultGlbPath(fbx); }
        catch (Exception e) { EditorUtility.DisplayDialog("FBX file", "The path cannot be used:\n" + fbx + "\n\n" + e.Message, "OK"); return null; }
        bool ok; string leave, report;
        try
        {
            EditorUtility.DisplayProgressBar("FBX file", "Reading " + Path.GetFileName(fbx) + " ...", 0.3f);
            ok = FbxConvert.Convert(fbx, target, picks, () =>
            {
                EditorUtility.ClearProgressBar();
                return EditorUtility.DisplayDialog("Overwrite existing GLB?",
                    "The conversion would replace the existing file at\n" + target + "\n\nReplacing it will discard any edits to that file.",
                    "Overwrite", "Cancel");
            }, out rows, out unchanged, out leave, out report,
            // the first conversion of a file whose colour textures are not all known: ask where they are (never in batch
            // mode, where every dialog answers no)
            Application.isBatchMode ? null : (Action<List<FbxTextureRow>>)(unknown => AskFolder(fbx, unknown)));
        }
        // every failure ends in a dialog: this is the user's door (MaxImport's rule); the type names a gap nobody foresaw
        catch (Exception e)
        {
            EditorUtility.ClearProgressBar();
            bool foreseen = e is InvalidDataException || e is NotSupportedException || e is IOException || e is UnauthorizedAccessException;
            Debug.LogError("[HAF] the .fbx could not be converted: " + fbx + " (its copy goes to " + target + ")\n" + e);
            EditorUtility.DisplayDialog("FBX file not converted", Path.GetFileName(fbx) + " could not be converted" + (foreseen ? "" : " - the reader failed in a way it does not name (" + e.GetType().Name + ")") + ":\n\n" + e.Message
                + (e is IOException || e is UnauthorizedAccessException ? "\n\nThe copy is written beside the .fbx, as\n" + target + "\n(a folder that cannot be written to cannot hold it)." : "")
                + (foreseen ? "" : "\n\nThe Console holds the details."), "OK");
            return null;
        }
        finally { EditorUtility.ClearProgressBar(); }
        if (leave != null)
        {
            Debug.LogWarning("[HAF] the .fbx is left to Blender, not converted: " + fbx + "\n" + leave);
            EditorUtility.DisplayDialog("FBX file not converted",
                Path.GetFileName(fbx) + " holds something the native FBX reader leaves to Blender:\n\n" + leave.Replace(HafModelLoader.FbxLeavePrefix, "")
                + "\n\nThe Vehicle Lab and the Model Factory take this .fbx directly (through Blender). "
                // a Blender .glb of a turned texture REQUIRES the same extension, and the GLB reader refuses that too (2026-11-30)
                + (leave.Contains("KHR_texture_transform") ? "A .glb exported from Blender would not open here either: it carries the same turned texture. Remove the texture's rotation in Blender first."
                    : "For the Cutter, export it from Blender as a .glb."), "OK");
            return null;
        }
        if (!ok) return null;   // the user kept the existing copy
        if (unchanged)
        {
            Debug.Log("[HAF] FBX file already converted, the copy is up to date and was not rewritten: " + fbx + " -> " + target + "\n" + report);
            return target;
        }
        Debug.Log("[HAF] FBX file converted: " + fbx + " -> " + target + "\n" + report);
        string brief = ShortReport(report, rows);
        EditorUtility.DisplayDialog("FBX file converted", "Written as\n" + target + "\nThe tool works on this copy from here on.\n\n" + (brief.Length > 1800 ? brief.Substring(0, 1800) + "\n... (the whole report is in the Console)" : brief), "OK");
        return target;
    }

    /// <summary>"Where are the textures?" - asked once, at the first conversion of an .fbx with a material whose colour
    /// texture is not known (FbxConvert.WantsFolder): a folder, searched as Texture folder… searches it; the picks land in
    /// `rows` and the conversion that is running writes them. Skip (or a cancelled folder panel) leaves the rows as they are.
    /// A folder that gives nothing asks again.</summary>
    static void AskFolder(string fbx, List<FbxTextureRow> rows)
    {
        EditorUtility.ClearProgressBar();
        var want = FbxConvert.MaterialRows(rows).Where(FbxConvert.WantsFolder).ToList();
        if (want.Count == 0) return;
        string list = string.Join("\n", want.Take(8).Select(r => "  " + r.Material + ": " + (r.NeedsPick || !string.IsNullOrEmpty(r.BesideNote) ? r.Describe() : "no colour texture in the FBX (it names " + string.Join(", ", r.OtherTextures) + ")")))
            + (want.Count > 8 ? "\n  ... and " + (want.Count - 8) + " more" : "");
        string ask = Path.GetFileName(fbx) + " does not say where the colour texture of " + (want.Count == 1 ? "one material" : want.Count + " materials") + " is:\n\n" + list
            + "\n\nPick the folder that holds the textures (its subfolders are searched too)?\n\nSkip converts without them: the rows under the source field take a file per material later.";
        string start = Path.GetDirectoryName(fbx);
        while (EditorUtility.DisplayDialog("Where are the textures?", ask, "Pick the folder…", "Skip"))
        {
            string folder = EditorUtility.OpenFolderPanel("Folder with the textures of " + Path.GetFileName(fbx), start, "");
            if (string.IsNullOrEmpty(folder)) return;
            List<string> lines;
            int before = rows.Count(r => r.Picked.Length > 0);
            // the conversion is running: whatever the search runs into, it goes on without the folder's textures
            try { lines = FbxConvert.PickFromFolder(rows, folder); }
            catch (Exception e) { Debug.LogWarning("[HAF] the texture folder " + folder + " could not be searched for " + fbx + ": " + e); lines = new List<string> { "the folder could not be searched (" + e.Message + ")" }; }
            int taken = rows.Count(r => r.Picked.Length > 0) - before;
            Debug.Log("[HAF] texture folder " + folder + " for " + fbx + ":\n" + string.Join("\n", lines));
            lastFolder = folder; folderNoteFbx = fbx;
            folderNote = taken > 0 ? FolderNote(folder, rows, taken) : "";
            if (taken > 0) return;   // what is still unknown is in the rows
            ask = "Nothing was found in\n" + folder + "\n\n" + string.Join("\n", lines.Take(8)) + "\n\nPick another folder?";
            start = folder;
        }
    }

    /// <summary>What a texture folder gave: the textures taken, and how many are still not known (a material that keeps the
    /// picture found beside its other textures is not one of those).</summary>
    static string FolderNote(string folder, List<FbxTextureRow> rows, int taken)
    {
        int left = FbxConvert.MaterialRows(rows).Count(FbxConvert.WantsFolder);
        return taken + " texture(s) found in " + Path.GetFileName(folder) + (left > 0 ? "; " + left + " still not found" : "");
    }

    // the Lab, the Factory and every other reader of an .fbx: what the loader has to say goes to the Console
    [InitializeOnLoadMethod]
    static void HookLoaderNotices() => HafModelLoader.Notice = m => Debug.LogWarning("[HAF] " + m);

    /// <summary>The copy holds a texture for this row: the FBX's (found, not replaced), the one found beside the material's
    /// other textures, or the user's pick.</summary>
    static bool Textured(FbxTextureRow r) => !r.PickedNone && (r.Picked.Length > 0 || r.FbxState == "found" || r.FbxState == "beside");

    /// <summary>The dialog's few lines (the whole report goes to the Console): what was written, the textures the copy holds,
    /// what needs a pick, and every warning - not a line per flat-colour material.</summary>
    internal static string ShortReport(string report, List<FbxTextureRow> rows)
    {
        var lines = report.Replace("\r\n", "\n").Split('\n');
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(lines[0]);   // parts, triangles, materials, textures
        // the warnings FIRST: the dialog is cut to a length, and a model of thirty materials lost them at its end
        foreach (var l in lines) if (l.StartsWith("IGNORED") || l.StartsWith("WARNING")) { sb.AppendLine(); sb.AppendLine(l); }
        var mrows = FbxConvert.MaterialRows(rows).ToList();
        var tex = mrows.Where(Textured).ToList();
        if (tex.Count > 0) { sb.AppendLine(); sb.AppendLine("Textures:"); foreach (var r in tex) sb.AppendLine("  " + r.Material + ": " + r.Describe()); }
        // a material that names other textures and no colour, with none found: something CAN be done (the question at the
        // first conversion was skipped, or gave nothing)
        var colourless = mrows.Where(r => !r.NeedsPick && FbxConvert.WantsFolder(r) && string.IsNullOrEmpty(r.BesideNote)).ToList();
        // a colour picture that lies there and was not used (several not told apart, one that cannot keep the opacity)
        var noted = mrows.Where(r => !r.NeedsPick && !Textured(r) && !r.PickedNone && !string.IsNullOrEmpty(r.BesideNote)).ToList();
        int flat = mrows.Count(r => !r.NeedsPick && !Textured(r)) - colourless.Count - noted.Count;
        if (colourless.Count > 0)
            sb.AppendLine((tex.Count > 0 ? "" : "\n") + colourless.Count + (colourless.Count == 1 ? " material names" : " materials name") + " other textures and no colour picture (" + string.Join(", ", colourless.Take(6).Select(r => r.Material))
                + (colourless.Count > 6 ? ", ..." : "") + "): Texture folder… or a pick in the rows gives one.");
        if (flat > 0) sb.AppendLine((tex.Count > 0 ? "" : "\n") + flat + (flat == 1 ? " material is a flat colour" : " materials are flat colours") + " (no texture in the FBX - nothing to do).");
        if (noted.Count > 0) { sb.AppendLine(); sb.AppendLine("A COLOUR PICTURE WAS NOT USED (see the rows under the source field):"); foreach (var r in noted) sb.AppendLine("  " + r.Material + ": " + r.BesideNote); }
        var need = mrows.Where(r => r.NeedsPick).ToList();
        if (need.Count > 0)
        {
            sb.AppendLine(); sb.AppendLine("NEEDS A PICK (the rows under the source field, or Texture folder…):");
            foreach (var r in need) sb.AppendLine("  " + r.Material + ": " + r.Describe());
        }
        var parts = rows.Where(r => r.Part.Length > 0 && (r.PickedNone || r.Picked.Length > 0)).ToList();
        if (parts.Count > 0) { sb.AppendLine(); sb.AppendLine("Per part:"); foreach (var r in parts) sb.AppendLine("  " + r.Part + " (" + (r.Material.Length > 0 ? r.Material : "no material") + "): " + r.Describe()); }
        int left = Array.FindIndex(lines, l => l.StartsWith("Left out"));
        if (left >= 0) { sb.AppendLine(); sb.AppendLine("Some textures could not be kept and are left out - see the rows (UNSUPPORTED)."); }
        int shading = Array.FindIndex(lines, l => l.StartsWith("Shading differs from a Blender glTF export on "));
        if (shading >= 0)
        {
            string who = lines[shading].Substring("Shading differs from a Blender glTF export on ".Length);
            who = who.Substring(0, Math.Max(0, who.IndexOf(':')));
            sb.AppendLine(); sb.AppendLine("Note: " + who + " may shade slightly differently from a Blender export (a Blender bug; the shape is the same). Details in the Console.");
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>For a text field that holds a typed .fbx path: a line with a Convert button under it.</summary>
    public static void TypedPathGui(string path, Action<string, List<FbxTextureRow>, bool> onConverted)
    {
        if (!FbxConvert.IsFbx(path) || !File.Exists(path.Trim())) return;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.HelpBox("An .fbx is converted to a .glb beside it first (its textures included); the tool then works on that copy.", MessageType.Info);
            if (GUILayout.Button("Convert .fbx", GUILayout.Width(100), GUILayout.Height(38)))
            {
                GUIUtility.keyboardControl = 0;
                ConvertLater(path, null, onConverted);
            }
        }
    }

    /// <summary>The texture rows of a converted .fbx: per material what the copy holds, a file picker, None and Reset; and,
    /// for the part selected in the list (`selectedPart`), its own picks per material it draws. Returns true when a row
    /// changed (the caller marks the copy out of date); `reconvert` is set when the user asked for the copy to be written
    /// again with the rows' picks.</summary>
    public static bool RowsGui(string fbx, List<FbxTextureRow> rows, bool outOfDate, ref bool expanded, out bool reconvert, string selectedPart = "")
    {
        reconvert = false;
        bool changed = false;
        if (rows == null || rows.Count == 0) return false;
        var mrows = FbxConvert.MaterialRows(rows).ToList();
        int missing = 0, textured = 0, colourless = 0;
        // a row whose colour picture lies there unused (BesideNote) is not "nothing to do" either
        foreach (var r in mrows) { if (r.NeedsPick) missing++; else if (Textured(r)) textured++; else if (FbxConvert.WantsFolder(r) || (!r.PickedNone && !string.IsNullOrEmpty(r.BesideNote))) colourless++; }
        int flat = mrows.Count - missing - textured - colourless;
        int partPicks = rows.Count(r => r.Part.Length > 0 && (r.PickedNone || r.Picked.Length > 0));
        // the title says whether anything needs doing; the list opens by itself only when something does (a model with
        // every texture found has nothing to pick - user 2026-11-28: "am I supposed to select each of them?")
        string title = "Textures of " + Path.GetFileName(fbx) + ": " + textured + (textured == 1 ? " texture" : " textures") + ", " + flat + (flat == 1 ? " flat colour" : " flat colours")
            + (partPicks > 0 ? ", " + partPicks + (partPicks == 1 ? " part pick" : " part picks") : "")
            + (colourless > 0 ? ", " + colourless + " without a colour picture" : "")
            + (missing > 0 ? ", " + missing + " MISSING - pick below or use Texture folder…" : colourless > 0 ? " - pick below or use Texture folder…" : " - nothing to do (open to change one)");
        expanded = EditorGUILayout.Foldout(expanded || missing > 0, title, true);
        if (expanded)
            using (new EditorGUI.IndentLevelScope())
            {
                foreach (var r in mrows) RowGui(fbx, r, r.Material, r.Describe(), "this material's colour", "Back to what the FBX gives this material", ref changed);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(new GUIContent("Texture folder…", "Pick a folder: every MISSING or UNREADABLE texture is looked up there by its file name (subfolders too; the same name as .png, .jpg or .tga also counts). A material that names other textures and no colour gets the picture named like them (…_Base_color, …_Albedo, …_Diffuse), also in place of one found beside them - pick a 4K folder to use its colours. Your own picks stay. Only colour textures are taken: the normal, roughness and metallic pictures are always the FBX's"), GUILayout.Width(110)))
                    {
                        string start = folderNoteFbx == fbx && lastFolder.Length > 0 ? lastFolder : Path.GetDirectoryName(fbx);
                        string folder = EditorUtility.OpenFolderPanel("Folder with the textures of " + Path.GetFileName(fbx), start, "");
                        if (!string.IsNullOrEmpty(folder))
                        {
                            int before = rows.Count(r => r.Picked.Length > 0);
                            var lines = FbxConvert.PickFromFolder(rows, folder);
                            int taken = rows.Count(r => r.Picked.Length > 0) - before;
                            if (taken > 0) changed = true;
                            lastFolder = folder; folderNoteFbx = fbx;
                            folderNote = taken > 0 ? FolderNote(folder, rows, taken) + " - Re-convert to write them"
                                                   : "Nothing taken from " + folder + ": " + string.Join("; ", lines);
                            Debug.Log("[HAF] texture folder " + folder + " for " + fbx + ":\n" + string.Join("\n", lines));
                        }
                    }
                    GUILayout.FlexibleSpace();
                }
                if (folderNoteFbx == fbx && folderNote.Length > 0) EditorGUILayout.HelpBox(folderNote, MessageType.None);
            }
        // the part selected in the list (a click on its row): its own texture per material it draws - shown with the list closed too
        var prows = selectedPart.Length > 0 ? rows.Where(r => r.Part == selectedPart).ToList() : new List<FbxTextureRow>();
        if (prows.Count > 0)
        {
            EditorGUILayout.LabelField(new GUIContent("Part '" + selectedPart + "' - its own textures (every other part keeps the material's)", "A pick here gives this part alone a copy of the material. Click another part row to set its textures."), EditorStyles.boldLabel);
            using (new EditorGUI.IndentLevelScope())
                foreach (var r in prows)
                {
                    var mr = mrows.FirstOrDefault(x => x.Material == r.Material);
                    string label = r.Material.Length > 0 ? r.Material : "(no material)";
                    string state = r.PickedNone || r.Picked.Length > 0 ? r.Describe()
                        : r.Material.Length == 0 ? "no material in the FBX (drawn white) - pick a texture here"
                        : "as the material: " + (mr != null ? mr.Describe() : "?");
                    RowGui(fbx, r, label, state, "this part's colour (" + label + " on " + selectedPart + " only)", "Back to the material's texture for this part", ref changed);
                }
        }
        else if (selectedPart.Length == 0 && expanded)
            EditorGUILayout.LabelField("Click a part row below to give that part its own texture.", EditorStyles.miniLabel);
        // the copy is written only by Re-convert: while picks wait, say so loudly (user 2026-11-28 picked, baked, and the bake held none)
        if (outOfDate)
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox("Your texture picks are NOT in the copy yet: press Re-convert to write them.", MessageType.Warning);
                var keep = GUI.backgroundColor; GUI.backgroundColor = new Color(1f, 0.85f, 0.3f);
                if (GUILayout.Button(new GUIContent("Re-convert", "Write " + Path.GetFileNameWithoutExtension(fbx) + "_fbx.glb again with these textures (the probe and marks of the old copy are dropped)"), GUILayout.Width(110), GUILayout.Height(38)))
                    reconvert = true;
                GUI.backgroundColor = keep;
            }
        return changed;
    }

    /// <summary>One row: its label, what it holds, and the file picker, None and back-to-FBX buttons.</summary>
    static void RowGui(string fbx, FbxTextureRow r, string label, string state, string pickWhat, string backTip, ref bool changed)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            // the buttons FIRST, beside their material's name (user 2026-11-28: at the right end of a wide window "I have to
            // guess which one to select")
            GUILayout.Space(EditorGUI.indentLevel * 15f);
            using (new EditorGUI.DisabledScope(!r.HasUv))
                if (GUILayout.Button(new GUIContent("…", "Pick a .png, .jpg or .tga file for " + pickWhat), GUILayout.Width(28)))
                {
                    string start = Path.GetDirectoryName(r.Picked.Length > 0 ? r.Picked : fbx);
                    string p = EditorUtility.OpenFilePanel("Texture for " + label + (r.Part.Length > 0 ? " on " + r.Part : ""), start, "png,jpg,jpeg,tga");
                    if (!string.IsNullOrEmpty(p)) { r.Picked = p.Replace('\\', '/'); r.PickedNone = false; r.PickedFromFolder = false; changed = true; }
                }
            if (GUILayout.Button(new GUIContent("None", "No colour texture: use the material's own colour"), GUILayout.Width(44))) { if (!r.PickedNone) changed = true; r.PickedNone = true; r.Picked = ""; r.PickedFromFolder = false; }
            using (new EditorGUI.DisabledScope(!r.PickedNone && r.Picked.Length == 0))
                if (GUILayout.Button(new GUIContent("FBX", backTip), GUILayout.Width(38))) { r.PickedNone = false; r.Picked = ""; r.PickedFromFolder = false; changed = true; }
            int keepIndent = EditorGUI.indentLevel; EditorGUI.indentLevel = 0;   // the buttons took the indent already
            EditorGUILayout.LabelField(new GUIContent(label, r.Triangles.ToString("N0") + " triangles" + (r.HasUv ? "" : " - NO UVs: a texture cannot show on them")), GUILayout.Width(170));
            var style = r.Part.Length == 0 && r.NeedsPick ? EditorStyles.boldLabel : EditorStyles.label;
            EditorGUILayout.LabelField(new GUIContent(state, r.Picked.Length > 0 ? r.Picked : r.FromFbx), r.PickedNone || r.Picked.Length > 0 ? EditorStyles.label : style);
            EditorGUI.indentLevel = keepIndent;
        }
    }
}
