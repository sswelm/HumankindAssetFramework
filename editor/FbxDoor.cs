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
            }, out rows, out unchanged, out leave, out report);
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
                + "\n\nThe Vehicle Lab and the Model Factory take this .fbx directly (through Blender). For the Cutter, export it from Blender as a .glb.", "OK");
            return null;
        }
        if (!ok) return null;   // the user kept the existing copy
        if (unchanged)
        {
            Debug.Log("[HAF] FBX file already converted, the copy is up to date and was not rewritten: " + fbx + " -> " + target + "\n" + report);
            return target;
        }
        Debug.Log("[HAF] FBX file converted: " + fbx + " -> " + target + "\n" + report);
        EditorUtility.DisplayDialog("FBX file converted", "Written as\n" + target + "\nThe tool works on this copy from here on.\n\n" + (report.Length > 1800 ? report.Substring(0, 1800) + "\n... (the whole report is in the Console)" : report), "OK");
        return target;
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

    /// <summary>The texture rows of a converted .fbx: per material what the copy holds, a file picker, None and Reset.
    /// Returns true when a row changed (the caller marks the copy out of date); `reconvert` is set when the user asked
    /// for the copy to be written again with the rows' picks.</summary>
    public static bool RowsGui(string fbx, List<FbxTextureRow> rows, bool outOfDate, ref bool expanded, out bool reconvert)
    {
        reconvert = false;
        bool changed = false;
        if (rows == null || rows.Count == 0) return false;
        int missing = 0;
        foreach (var r in rows) if (r.NeedsPick) missing++;
        string title = "Textures of " + Path.GetFileName(fbx) + " (" + rows.Count + (rows.Count == 1 ? " material" : " materials") + (missing > 0 ? ", " + missing + " MISSING" : "") + ")";
        expanded = EditorGUILayout.Foldout(expanded || missing > 0, title, true);
        if (!expanded) return false;
        using (new EditorGUI.IndentLevelScope())
        {
            foreach (var r in rows)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(new GUIContent(r.Material, r.Triangles.ToString("N0") + " triangles" + (r.HasUv ? "" : " - NO UVs: a texture cannot show on them")), GUILayout.Width(170));
                    var style = r.NeedsPick ? EditorStyles.boldLabel : EditorStyles.label;
                    EditorGUILayout.LabelField(new GUIContent(r.Describe(), r.Picked.Length > 0 ? r.Picked : r.FromFbx), r.PickedNone || r.Picked.Length > 0 ? EditorStyles.label : style);
                    using (new EditorGUI.DisabledScope(!r.HasUv))
                        if (GUILayout.Button(new GUIContent("…", "Pick a .png, .jpg or .tga file for this material's colour"), GUILayout.Width(28)))
                        {
                            string start = Path.GetDirectoryName(r.Picked.Length > 0 ? r.Picked : fbx);
                            string p = EditorUtility.OpenFilePanel("Texture for " + r.Material, start, "png,jpg,jpeg,tga");
                            if (!string.IsNullOrEmpty(p)) { r.Picked = p.Replace('\\', '/'); r.PickedNone = false; changed = true; }
                        }
                    if (GUILayout.Button(new GUIContent("None", "No texture: the material's own colour"), GUILayout.Width(44))) { if (!r.PickedNone) changed = true; r.PickedNone = true; r.Picked = ""; }
                    using (new EditorGUI.DisabledScope(!r.PickedNone && r.Picked.Length == 0))
                        if (GUILayout.Button(new GUIContent("FBX", "Back to what the FBX gives this material"), GUILayout.Width(38))) { r.PickedNone = false; r.Picked = ""; changed = true; }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Texture folder…", "Pick a folder: every MISSING or UNREADABLE texture is looked up there by its file name (subfolders too; the same name as .png, .jpg or .tga also counts)"), GUILayout.Width(110)))
                {
                    string start = folderNoteFbx == fbx && lastFolder.Length > 0 ? lastFolder : Path.GetDirectoryName(fbx);
                    string folder = EditorUtility.OpenFolderPanel("Folder with the textures of " + Path.GetFileName(fbx), start, "");
                    if (!string.IsNullOrEmpty(folder))
                    {
                        var lines = FbxConvert.PickFromFolder(rows, folder);
                        int taken = lines.Count(l => l.Contains(" -> "));
                        if (taken > 0) changed = true;
                        lastFolder = folder; folderNoteFbx = fbx;
                        folderNote = taken > 0 ? taken + " texture(s) found in " + Path.GetFileName(folder) + (lines.Count > taken ? "; " + (lines.Count - taken) + " still not found" : "") + " - Re-convert to write them"
                                               : "Nothing found in " + folder + ": " + string.Join("; ", lines);
                        Debug.Log("[HAF] texture folder " + folder + " for " + fbx + ":\n" + string.Join("\n", lines));
                    }
                }
                GUILayout.FlexibleSpace();
                if (outOfDate) EditorGUILayout.LabelField("The copy does not hold these picks yet.", EditorStyles.miniBoldLabel, GUILayout.Width(230));
                using (new EditorGUI.DisabledScope(!outOfDate))
                    if (GUILayout.Button(new GUIContent("Re-convert", "Write " + Path.GetFileNameWithoutExtension(fbx) + "_fbx.glb again with these textures (the probe and marks of the old copy are dropped)"), GUILayout.Width(100)))
                        reconvert = true;
            }
            if (folderNoteFbx == fbx && folderNote.Length > 0) EditorGUILayout.HelpBox(folderNote, MessageType.None);
        }
        return changed;
    }
}
