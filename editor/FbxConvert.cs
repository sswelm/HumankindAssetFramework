// FbxConvert.cs - the .fbx door of the Model Cutter and the Model Fuser (2026-11-28, user: "it should have a way to import
// the fbx + tga 3d files directly in our tools ... whenever you open a .fbx, an additional field becomes available where
// you can select the texture"). The Cutter and the Fuser read GLB bytes only, so an .fbx is CONVERTED at the door, as a
// .max is (MaxImport): the native FBX reader (FbxImport + FbxModel - the HafModel Blender 5.1's import + glTF export of the
// file would give, held to Blender by tools/fbx_model_drill.sh) builds the model, the colour textures the user picked go
// over it, and GlbWriter writes `name_fbx.glb` beside the .fbx; the tool then works on that copy.
//
// The texture rows: one per written material - the colour texture the FBX gave it (found beside the file as Blender's
// importer finds it, missing, unreadable, or none) and the user's pick over it: a .png, .jpg or .tga file (a TGA is read
// as Blender reads it, BlenderTga, and written as PNG), or "none" (the material's own colour). A pick replaces the
// material's base-colour texture; on a material that had none its colour factor turns white (the texture IS the colour,
// as glTF multiplies them). A material whose triangles carry no UVs cannot show a texture: the pick is refused by name.
// The picks are kept beside the copy (`name_fbx.textures.json`), so picking the same .fbx again gives the same bytes and
// leaves the copy untouched.
//
// A colour texture the FBX does NOT name (2026-12-29, a bought half-track, user: "the editor should support opening this
// kind of fbx file"): its Blender material mixed the colour picture with an occlusion picture before the shader, and
// Blender's FBX export writes only a picture wired straight into Base Color - so the file names `Hull_Normal.png`,
// `Hull_Roughness.png`, `Hull_Metallic.png` and no colour, with `Hull_Base_color.png` lying beside them. For a material
// without a colour texture the door looks in the folders of the textures the FBX DOES give it for a picture of the same
// name whose last word is a colour word (ColourWords), and uses it as if it were picked: the row says where it came from,
// None refuses it, a pick replaces it, and nothing about it is kept in the sidecar (it is found again). It is the DOOR's
// rule: the model the reader builds (FbxModel, held to Blender) is not changed, so the Vehicle Lab and the Model Factory,
// reading the .fbx itself, still show Blender's flat colour.
//
// And where the door still does not know (user, the same day: "when opening the first time and don't know where the
// textures are located it should ask for the location"): the FIRST conversion of an .fbx (no copy beside it yet) with a
// material whose colour texture is missing, or that names other textures and no colour while none lies beside them,
// calls `whereAreTheTextures` with the rows before anything is written - the window asks for a folder there and
// PickFromFolder fills the rows (a missing texture by its file name, a colourless material by its other textures' name).
//
// Left by name: a file the FBX reader leaves to Blender (the reason is shown; the Vehicle Lab and the Model Factory take
// such an .fbx directly through their Blender routes); a texture slot other than the base colour (normal, metallic-
// roughness, emission keep what the FBX gave them).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;

/// <summary>One material of a converted .fbx and its colour texture.</summary>
[Serializable]
public sealed class FbxTextureRow
{
    // "" for a row of the whole material; a part's name for a PART row (2026-11-28, user on the Schnellboot: the bridge's
    // wooden planks share their material with the lifeboats, the white round hatch with the dark deck): a pick on a part row
    // gives that part alone its own copy of the material ("<material> @ <part>"), every other part keeps the material's look
    public string Part = "";
    public string Material = "";       // the material's name in the written GLB (a part row: the FBX material it overrides)
    public string FromFbx = "";        // the file the FBX gives it: the path found, or the path named ("" when none)
    public string FbxState = "";       // "found", "missing", "unreadable", "unsupported", "beside" (the FBX names none; FromFbx was found beside the material's other textures) or "" (none)
    public string Picked = "";         // the user's file over it ("" = the FBX's own)
    public bool PickedNone;            // the user removed the texture (the material's own colour)
    public bool HasUv;                 // the material's triangles carry UVs (a texture can show)
    public int Triangles;              // the material's triangles
    public float[] OwnColour = { 1, 1, 1 };   // the FBX's diffuse colour (Blender's base colour): what "none" shows
    public string Unsupported = "";    // FbxState "unsupported": why the reader left the FBX's texture out (an image format it cannot write as Blender would)
    public string BesideNote = "";     // FbxState "": why the search beside the material's other textures found no usable colour
    public int OpacityWidth, OpacityHeight;   // 0: no opacity image, -1: the image cannot be combined here
    public bool PickedFromFolder;     // a colour inferred by Texture folder must preserve the FBX's opacity
    public string[] OtherTextures = new string[0];   // FbxState "" or "beside": the file names of the textures the FBX DOES give the material (normal, roughness...), found or not

    /// <summary>The FBX names a texture the copy cannot hold (missing, unreadable, unsupported) and the user has not chosen yet.</summary>
    public bool NeedsPick => !PickedNone && Picked.Length == 0 && (FbxState == "missing" || FbxState == "unreadable" || FbxState == "unsupported");

    /// <summary>What the copy holds for this material, in a few words.</summary>
    public string Describe()
    {
        if (PickedNone) return "none (its own colour) - your choice";
        if (Picked.Length > 0) return Path.GetFileName(Picked) + " - your choice";
        switch (FbxState)
        {
            case "found": return Path.GetFileName(FromFbx) + " - from the FBX";
            case "missing": return "MISSING: the FBX names " + FromFbx;
            case "unreadable": return "UNREADABLE: " + Path.GetFileName(FromFbx) + " (Blender cannot read it either)";
            case "unsupported": return "UNSUPPORTED: " + Path.GetFileName(FromFbx) + " - pick a .png, .jpg or .tga";
            case "beside": return Path.GetFileName(FromFbx) + " - found beside the FBX's other textures";
            default: return string.IsNullOrEmpty(BesideNote) ? "none (a flat colour)" : "none (a flat colour; " + BesideNote + ")";
        }
    }
}

public static class FbxConvert
{
    public const int SidecarVersion = 1;

    public static bool IsFbx(string path) => path != null && path.Trim().EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where an .fbx file's converted copy is written: `name_fbx.glb` beside it.</summary>
    public static string DefaultGlbPath(string fbxPath)
        => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(fbxPath.Trim())), Path.GetFileNameWithoutExtension(fbxPath.Trim()) + "_fbx.glb").Replace('\\', '/');

    /// <summary>The picks kept beside a copy: `name_fbx.textures.json`.</summary>
    public static string SidecarPath(string glbPath) => glbPath.Substring(0, glbPath.Length - 4) + ".textures.json";

    /// <summary>The model the FBX reader builds, with one row per written material; null with `leave` (the reader's named
    /// limit) for a file it leaves to Blender. A file it cannot read throws (InvalidDataException, NotSupportedException).</summary>
    public static HafModel Read(string fbxPath, out List<FbxTextureRow> rows, out string leave) => Read(FbxImport.Read(fbxPath.Trim()), out rows, out leave);

    internal static HafModel Read(FbxImport.Scene scene, out List<FbxTextureRow> rows, out string leave) => Read(scene, out rows, out leave, out _);

    /// <summary>`dropped`: the textures the reader left out (BuildForDoor) - a base colour one marks its row "unsupported".</summary>
    internal static HafModel Read(FbxImport.Scene scene, out List<FbxTextureRow> rows, out string leave, out List<(string material, string socket, string why)> dropped)
    {
        rows = null;
        // the import's state is taken where Blender's own export would differ (Scene.ImportOnly), and a texture the reader
        // cannot write as Blender would is left out for the user to replace: the report names both
        var model = FbxModel.BuildForDoor(scene, out leave, out dropped);
        if (model == null) return null;
        var byName = new Dictionary<string, FbxObject>(StringComparer.Ordinal);
        foreach (var kv in scene.MaterialName) byName[kv.Value] = kv.Key;
        rows = new List<FbxTextureRow>();
        var listed = new Dictionary<string, string[]>(PathComparer);   // a folder is listed once per read
        for (int i = 0; i < model.Materials.Count; i++)
        {
            var row = new FbxTextureRow { Material = model.Materials[i].Name };
            FbxMaterials.Material colourless = null;   // the FBX gives this material no colour texture at all
            if (byName.TryGetValue(row.Material, out var obj) && scene.MaterialData != null && scene.MaterialData.Materials.TryGetValue(obj, out var mat))
            {
                row.OwnColour = new[] { mat.BaseColor[0], mat.BaseColor[1], mat.BaseColor[2] };
                var img = mat.BaseColorTex.Image ?? mat.DiffuseImage;
                if (img != null && img.FilePath.Length > 0)
                {
                    row.FromFbx = img.FilePath.Replace('\\', '/');
                    // Blender holds pixels: found (the model has its texture); a file it cannot read, or none at the path (a
                    // relative path is the FBX folder's, never the editor's working directory)
                    string onDisk = img.FilePath;
                    try { if (!Path.IsPathRooted(onDisk)) onDisk = Path.Combine(scene.BaseDir ?? "", onDisk); } catch (ArgumentException) { }
                    row.FbxState = img.HasData ? "found" : File.Exists(onDisk) ? "unreadable" : "missing";
                }
                foreach (var d in dropped)
                    if (d.material == row.Material && (d.socket == "Base Color" || d.socket == "Alpha")) { row.FbxState = "unsupported"; row.Unsupported = d.why; }
                if (img == null && row.FbxState.Length == 0) colourless = mat;
            }
            foreach (var mesh in model.Meshes)
                foreach (var p in mesh.Primitives)
                    if (p.Material == i)
                    {
                        row.Triangles += (int)p.TriangleCount;
                        if (p.Uv0 != null) row.HasUv = true;
                    }
            if (colourless != null && row.HasUv) FindBeside(row, colourless, model, model.Materials[i], folder => FilesOf(folder, listed));
            rows.Add(row);
        }
        // a PART row per (part, material) it draws, after the material rows: what a pick on that part alone starts from
        var materialRows = rows.ToList();
        var partRows = new Dictionary<(string part, string material), FbxTextureRow>();
        foreach (var node in model.Nodes)
        {
            if (node.Mesh < 0 || node.Mesh >= model.Meshes.Count || node.Name.Length == 0) continue;
            foreach (var p in model.Meshes[node.Mesh].Primitives)
            {
                if (p.Material >= model.Materials.Count) continue;
                // a primitive WITHOUT a material (the SchnellBoat's wooden planks, wood_plane_*: drawn white, listed nowhere)
                // gets a part row of material "": a pick there gives the part a material of its own
                var mr = p.Material >= 0 ? materialRows[p.Material] : null;
                var key = (node.Name, mr?.Material ?? "");
                if (!partRows.TryGetValue(key, out var pr))
                {
                    pr = mr != null
                        ? new FbxTextureRow { Part = node.Name, Material = mr.Material, FromFbx = mr.FromFbx, FbxState = mr.FbxState, OwnColour = mr.OwnColour, Unsupported = mr.Unsupported }
                        : new FbxTextureRow { Part = node.Name, Material = "" };
                    partRows[key] = pr; rows.Add(pr);
                }
                pr.Triangles += (int)p.TriangleCount;
                if (p.Uv0 != null) pr.HasUv = true;
            }
        }
        return model;
    }

    /// <summary>The rows of `fbxPath` (part rows included) WITHOUT converting anything: the part picks the sidecar keeps,
    /// and the material picks `current` holds (written or still waiting) carried over. Null for a file the reader leaves to
    /// Blender. For a window whose rows predate part rows (it reads; it never writes, asks or drops marks).</summary>
    public static List<FbxTextureRow> RowsWithParts(string fbxPath, string sidecarPath, IList<FbxTextureRow> current)
        => RowsWithParts(FbxImport.Read(fbxPath.Trim()), sidecarPath, current);

    internal static List<FbxTextureRow> RowsWithParts(FbxImport.Scene scene, string sidecarPath, IList<FbxTextureRow> current)
    {
        if (Read(scene, out var rows, out _) == null) return null;
        LoadPicks(sidecarPath, rows);
        foreach (var c in current ?? new List<FbxTextureRow>())
        {
            var r = rows.FirstOrDefault(x => x.Part == (c.Part ?? "") && x.Material == c.Material);
            if (r != null && (c.Part ?? "").Length == 0) { r.Picked = c.Picked ?? ""; r.PickedNone = c.PickedNone; r.PickedFromFolder = c.PickedFromFolder; }
        }
        return rows;
    }

    /// <summary>The rows of whole materials (a part row has its part's name).</summary>
    public static IEnumerable<FbxTextureRow> MaterialRows(IEnumerable<FbxTextureRow> rows) => rows.Where(r => r.Part.Length == 0);

    /// <summary>The user's picks over the rows: a material's base-colour texture replaced by the picked file, or removed.
    /// Throws InvalidDataException naming the material and the file for a pick that cannot be applied (no UVs, a file
    /// that is not a PNG, JPEG or TGA Blender can read). Returns one line per applied pick.</summary>
    public static List<string> ApplyPicks(HafModel m, IList<FbxTextureRow> rows) => ApplyPicks(m, rows, false);

    /// <summary>`tolerant` (picks read back from the sidecar, which can go stale: a picked file moved or deleted, a material
    /// that lost its UVs): a pick that cannot be applied is dropped - the row goes back to what the FBX gives and a line says
    /// so - instead of refusing the whole conversion with no rows left to correct it.</summary>
    public static List<string> ApplyPicks(HafModel m, IList<FbxTextureRow> rows, bool tolerant)
    {
        var lines = new List<string>();
        int materialCount = m.Materials.Count;   // the file's own materials: a part's copy is never matched by name below
        var replaced = new HashSet<int>();       // the file's materials a part pick copied (left out below when nothing draws them any more)
        // the opacity picture the FBX gives a material WITHOUT a colour texture: the written base-colour texture holds only
        // that alpha, so a colour picked or found for the material - or for a part of it - goes under it (taken here, before
        // any row replaces the texture)
        var opacity = new Dictionary<string, OpacityOnly>(StringComparer.Ordinal);
        foreach (var row in MaterialRows(rows))
        {
            int mi = NoColourFromFbx(row) ? m.Materials.FindIndex(0, materialCount, x => x.Name == row.Material) : -1;
            if (mi < 0 || !(FbxOpacity(m, m.Materials[mi]) is HafImage only)) continue;
            var given = m.Materials[mi];
            opacity[row.Material] = new OpacityOnly { Image = only, Texture = given.BaseColorTexture, TexCoord = given.BaseColorTexCoord, Mode = given.AlphaMode, Factor = (double[])given.BaseColorFactor?.Clone() };
        }
        // whole materials first, then parts: a part's copy starts from its material as the material rows left it
        foreach (bool partPass in new[] { false, true })
            foreach (var row in rows)
            {
                // a colour picture found beside the material's other textures is applied as a pick would be, unless the user chose
                bool found = !partPass && !row.PickedNone && row.Picked.Length == 0 && row.FbxState == "beside";
                if ((row.Part.Length > 0) != partPass || (!found && !row.PickedNone && row.Picked.Length == 0)) continue;
                // a part row of material "": the part's primitives that draw no material (mi -1) get a material of their own
                int mi = partPass && row.Material.Length == 0 ? -1 : m.Materials.FindIndex(0, materialCount, x => x.Name == row.Material);
                if (mi < 0 && !(partPass && row.Material.Length == 0)) { row.Picked = ""; row.PickedNone = false; continue; }   // a material the .fbx no longer has: its pick goes
                var mat = mi >= 0 ? m.Materials[mi] : null;
                var users = new List<HafNode>();
                if (partPass)
                {
                    foreach (var n in m.Nodes) if (n.Name == row.Part && n.Mesh >= 0 && n.Mesh < m.Meshes.Count && m.Meshes[n.Mesh].Primitives.Any(p => p.Material == mi)) users.Add(n);
                    if (users.Count == 0) { row.Picked = ""; row.PickedNone = false; continue; }   // a part the .fbx no longer has (or no longer with it)
                    // the copy of the part's material - or, for a part without one, a plain matte white (the colour glTF gives it)
                    mat = mat != null ? Copy(mat) : new HafMaterial { BaseColorFactor = new double[] { 1, 1, 1, 1 }, MetallicFactor = 0f, RoughnessFactor = 0.5f, DoubleSided = true };
                    mat.Name = (row.Material.Length > 0 ? row.Material : "(no material)") + " @ " + row.Part;
                }
                opacity.TryGetValue(row.Material, out var under);
                void ApplyFound()
                {
                    // nobody asked for this picture: one that cannot be used after all (damaged) never fails the conversion.
                    // The row carries the reason (BesideNote): the report and the dialog show it from there
                    try { ApplyFile(m, mat, row, row.FromFbx, under, true, lines); }
                    catch (InvalidDataException e)
                    {
                        string note = FbxMaterials.Basename(row.FromFbx) + " lies beside its other textures but cannot be used (" + e.Message + ")";
                        foreach (var r in rows) if (r.Material == row.Material && r.FbxState == "beside") { r.FbxState = ""; r.FromFbx = ""; r.BesideNote = note; }
                        lines.Add("NOT USED - " + row.Material + ": " + note);
                    }
                }
                if (found) { ApplyFound(); continue; }
                if (tolerant)
                {
                    try { ApplyRow(m, mat, row, under, lines); }
                    catch (InvalidDataException e)
                    {
                        lines.Add("IGNORED a kept pick - " + e.Message + " (the row is back to the FBX's; pick again)"); row.Picked = ""; row.PickedFromFolder = false;
                        // "the FBX's" of a row whose colour was found beside its other textures IS that picture: without this the
                        // report named it and the copy held a flat colour (review of PR #425)
                        if (!partPass && row.FbxState == "beside") ApplyFound();
                        continue;
                    }
                }
                else ApplyRow(m, mat, row, under, lines);
                if (partPass) { GivePart(m, users, mi, mat); if (mi >= 0) replaced.Add(mi); }
            }
        // a material every user of which got its own copy is drawn by nothing now: left out, with its textures (review of
        // PR #328: the copy carried an undrawn material and its full-size image)
        DropMaterials(m, replaced.Where(i => !m.Meshes.Any(me => me.Primitives.Any(p => p.Material == i))).ToList());
        DropUnused(m);
        return lines;
    }

    /// <summary>A mesh's name as the FBX gave it: a part's own copy of a shared mesh is "name @ part".</summary>
    static string BaseMeshName(string name) { int at = name.IndexOf(" @ ", StringComparison.Ordinal); return at >= 0 ? name.Substring(0, at) : name; }

    /// <summary>Materials removed by index, every primitive's index renumbered past them.</summary>
    static void DropMaterials(HafModel m, List<int> gone)
    {
        if (gone.Count == 0) return;
        var set = new HashSet<int>(gone);
        var map = new int[m.Materials.Count]; int k = 0;
        for (int i = 0; i < map.Length; i++) map[i] = set.Contains(i) ? -1 : k++;
        foreach (var me in m.Meshes) foreach (var p in me.Primitives) if (p.Material >= 0 && p.Material < map.Length) p.Material = map[p.Material];
        var kept = m.Materials.Where((x, i) => !set.Contains(i)).ToList();
        m.Materials.Clear(); m.Materials.AddRange(kept);
    }

    /// <summary>A pick (a file, or None) applied to one material - the file's own, or a part's copy of it.</summary>
    static void ApplyRow(HafModel m, HafMaterial mat, FbxTextureRow row, OpacityOnly opacity, List<string> lines)
    {
        string who = row.Part.Length > 0 ? (row.Material.Length > 0 ? row.Material : "(no material)") + " on " + row.Part : row.Material;
        if (row.PickedNone && opacity != null)
        {
            // None is "no COLOUR texture". The FBX gives this material an opacity picture and no colour: the material (or
            // the part's copy, whatever its material row put on) goes back to exactly that - its flat colour under the
            // FBX's opacity. Before 2026-12-29 None took the opacity out with it, on a row that read "none (a flat colour)".
            mat.BaseColorTexture = opacity.Texture; mat.BaseColorTexCoord = opacity.TexCoord; mat.AlphaMode = opacity.Mode; mat.BaseColorFactor = (double[])opacity.Factor?.Clone();
            lines.Add(who + ": no colour texture (your choice; the FBX's opacity picture stays)");
            return;
        }
        if (row.PickedNone)
        {
            if (mat.BaseColorTexture >= 0 || row.FbxState.Length > 0)
            {
                // the factor of a material the FBX gives a texture is the texture's multiplier (white) - also when that texture
                // is missing or was left out: the FBX's diffuse colour instead
                var f = mat.BaseColorFactor ?? new double[] { 1, 1, 1, 1 };
                var c = row.OwnColour != null && row.OwnColour.Length >= 3 ? row.OwnColour : new float[] { 1, 1, 1 };
                mat.BaseColorFactor = new double[] { c[0], c[1], c[2], f.Length > 3 ? f[3] : 1.0 };
            }
            mat.BaseColorTexture = -1; mat.BaseColorTexCoord = 0;
            SettleAlpha(mat, false);
            lines.Add(who + ": no texture (your choice)");
            return;
        }
        ApplyFile(m, mat, row, row.Picked, opacity, false, lines);
    }

    /// <summary>A material the FBX gives an opacity picture and no colour, as the reader wrote it (ApplyPicks).</summary>
    sealed class OpacityOnly { public HafImage Image; public int Texture, TexCoord; public string Mode; public double[] Factor; }

    /// <summary>The part's own copy of a material: added to the model, and every primitive of the part's nodes that drew the
    /// original draws the copy. A mesh another node also draws is copied first, so that node keeps the original.</summary>
    static void GivePart(HafModel m, List<HafNode> users, int original, HafMaterial copy)
    {
        m.Materials.Add(copy);
        int ci = m.Materials.Count - 1;
        foreach (var n in users)
        {
            var mesh = m.Meshes[n.Mesh];
            bool shared = m.Nodes.Any(o => !users.Contains(o) && o.Mesh == n.Mesh);
            if (shared)
            {
                var own = new HafMesh { Name = mesh.Name + " @ " + n.Name, ExtrasJson = mesh.ExtrasJson };
                foreach (var p in mesh.Primitives) own.Primitives.Add(Copy(p));
                m.Meshes.Add(own); n.Mesh = m.Meshes.Count - 1; mesh = own;
            }
            foreach (var p in mesh.Primitives) if (p.Material == original) p.Material = ci;
        }
    }

    // shallow copies: the arrays they hold are never written in place here, only the fields this file sets
    static readonly System.Reflection.MethodInfo memberwiseClone = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    static T Copy<T>(T o) where T : class => (T)memberwiseClone.Invoke(o, null);

    /// <summary>glTF reads alpha from the base colour texture only: once it is gone or replaced by a picture without alpha, a
    /// BLEND or MASK that the old texture's alpha drove has nothing left to read, and an opaque factor makes it OPAQUE.</summary>
    static void SettleAlpha(HafMaterial mat, bool imageHasAlpha)
    {
        if (imageHasAlpha || mat.AlphaMode == "OPAQUE") return;
        var f = mat.BaseColorFactor;
        if (f == null || f.Length < 4 || f[3] >= 1.0) mat.AlphaMode = "OPAQUE";
    }

    static bool PixelsHaveAlpha(byte[] rgba)
    {
        for (int i = 3; i < rgba.Length; i += 4) if (rgba[i] != 255) return true;
        return false;
    }

    /// <summary>`file`: the picked picture, or (`found`) the one found beside the material's other textures. `opacity`: the
    /// FBX's own opacity for this material (ApplyPicks' record), or null.</summary>
    static void ApplyFile(HafModel m, HafMaterial mat, FbxTextureRow row, string file, OpacityOnly opacity, bool found, List<string> lines)
    {
        {
            if (!row.HasUv) throw new InvalidDataException("the material '" + row.Material + "' has no UVs: a texture cannot be placed on its triangles (" + Path.GetFileName(file) + ")");
            string mime = ReadPick(file, out byte[] bytes, out bool reEncoded, out bool hasAlpha, out string why);
            if (mime == null) throw new InvalidDataException("the texture for '" + row.Material + "' " + why + ": " + file);
            // the FBX's opacity stays: the colour goes under it. A picture with an alpha of its own replaces both, as before;
            // one that cannot be combined here leaves the material opaque (SettleAlpha below), and the line says so
            string kept = "", warning = null;
            string who = row.Part.Length > 0 ? (row.Material.Length > 0 ? row.Material : "(no material)") + " on " + row.Part : row.Material;
            if (opacity != null)
            {
                // a PNG whose pixels are not read here (16 bits, interlaced) was taken to have an alpha: its header says
                bool ownAlpha = hasAlpha, unread = false;
                if (mime == "image/png" && PngCodec.ReadInfo(bytes) is PngCodec.Info shape && (shape.BitDepth == 16 || shape.Interlaced)) { unread = true; ownAlpha = shape.HasAlpha || shape.HasTrns; }
                // Inferred colours go under the FBX opacity. A file picked by hand can supply replacement alpha.
                bool preserveOpacity = found || row.PickedFromFolder;
                if (preserveOpacity || !ownAlpha)
                {
                    byte[] both = UnderOpacity(bytes, mime, opacity.Image, out string lost);
                    // the opacity's own mode: a part's copy may start from a material its row left opaque
                    if (both != null) { bytes = both; mime = "image/png"; hasAlpha = true; mat.AlphaMode = opacity.Mode; kept = ", under the FBX's opacity picture"; }
                    else if (preserveOpacity) throw new InvalidDataException("the texture for '" + who + "' cannot go under the FBX's opacity: " + file + " (" + lost + ")");
                    else
                    {
                        hasAlpha = false;
                        kept = "; the FBX's opacity picture is dropped";
                        warning = "WARNING: " + who + ": " + FbxMaterials.Basename(file) + " cannot go under the opacity picture the FBX gives the material (" + lost + "): the material is opaque now";
                    }
                }
                else
                {
                    mat.AlphaMode = opacity.Mode;
                    if (unread)
                    {
                        kept = "; it replaces the FBX's opacity picture";
                        warning = "WARNING: " + who + ": " + FbxMaterials.Basename(file) + " has an alpha channel this reader cannot read (a 16-bit or interlaced PNG): it replaces the opacity picture the FBX gives the material";
                    }
                }
            }
            int previousTexture = opacity?.Texture ?? mat.BaseColorTexture;
            int sampler = previousTexture >= 0 && previousTexture < m.Textures.Count ? m.Textures[previousTexture].Sampler : DefaultSampler(m);
            // one file picked for several parts (the SchnellBoat's planks) is ONE image and texture in the copy, not one each
            int img = m.Images.FindIndex(x => x.MimeType == mime && x.Bytes != null && x.Bytes.Length == bytes.Length && x.Bytes.SequenceEqual(bytes));
            if (img < 0) { m.Images.Add(new HafImage { Name = Path.GetFileNameWithoutExtension(file), MimeType = mime, Bytes = bytes }); img = m.Images.Count - 1; }
            int tex = m.Textures.FindIndex(x => x.Source == img && x.Sampler == sampler);
            if (tex < 0) { m.Textures.Add(new HafTexture { Source = img, Sampler = sampler }); tex = m.Textures.Count - 1; }
            if (mat.BaseColorTexture < 0 || NoColourFromFbx(row))
            {
                // the texture IS the colour now: glTF multiplies the factor in, so a flat grey would darken the picture (also
                // where the material already had a texture, for its opacity alone: its factor was still the flat colour)
                var f = mat.BaseColorFactor ?? new double[] { 1, 1, 1, 1 };
                mat.BaseColorFactor = new[] { 1.0, 1.0, 1.0, f.Length > 3 ? f[3] : 1.0 };
            }
            mat.BaseColorTexture = tex; mat.BaseColorTexCoord = opacity?.TexCoord ?? 0;
            SettleAlpha(mat, hasAlpha);
            lines.Add(who + ": " + Path.GetFileName(file) + " (" + (found ? "found beside its other textures" : "your choice") + (reEncoded ? ", written as PNG" : "") + kept + ")");
            if (warning != null) lines.Add(warning);
        }
    }

    // ------------------------------------------------------------------------- a colour texture the FBX does not name

    /// <summary>The FBX gives the row's material no colour texture (one found beside its other textures is the door's).</summary>
    static bool NoColourFromFbx(FbxTextureRow row) => row.FbxState.Length == 0 || row.FbxState == "beside";

    /// <summary>The last word of a colour picture's name, separators and case set aside ("Hull_Base_color", "hull-albedo",
    /// "Hull.Diffuse"), in the order two pictures of one name are preferred.</summary>
    internal static readonly string[] ColourWords = { "basecolor", "basecolour", "albedo", "albedotransparency", "diffuse", "diff", "color", "colour", "col", "bc", "d" };
    /// <summary>The colour words that count only as ONE word: "T_Tank_BC", not "T_Tank_B_C".</summary>
    static readonly string[] ShortColourWords = { "bc", "d" };
    static readonly string[] PickExtensions = { ".png", ".jpg", ".jpeg", ".tga" };
    static readonly StringComparer PathComparer = Path.DirectorySeparatorChar == '\\' ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    const string NameSeparators = "_-. ";
    /// <summary>Files listed in one folder when looking beside a texture; a folder with more is not searched.</summary>
    internal const int MaxBesideFiles = 20000;

    /// <summary>A name without the size and the tile it ends in: "hull_diff" of "hull_diff_4k" (`size` 4096) and of
    /// "hull_diff_2048", "Hull_BaseColor" of "Hull_BaseColor.1001" (`tile` 1001, a UDIM tile); 0 for one it does not end in.
    /// 1024 is read as a size, not as a tile.</summary>
    internal static string WithoutEnding(string stem, out int size, out int tile)
    {
        size = 0; tile = 0;
        while (true)
        {
            int cut = stem.Length - 1;
            while (cut >= 0 && NameSeparators.IndexOf(stem[cut]) < 0) cut--;
            if (cut <= 0 || cut == stem.Length - 1) return stem;
            string last = stem.Substring(cut + 1).ToLowerInvariant();
            bool k = last.Length > 1 && last[last.Length - 1] == 'k';
            string digits = k ? last.Substring(0, last.Length - 1) : last;
            if (digits.Length > 4 || !digits.All(c => c >= '0' && c <= '9')) return stem;
            int n = int.Parse(digits, System.Globalization.CultureInfo.InvariantCulture);
            if (size == 0 && k && (n == 1 || n == 2 || n == 4 || n == 8 || n == 16)) size = n * 1024;
            else if (size == 0 && !k && (n == 512 || n == 1024 || n == 2048 || n == 4096 || n == 8192)) size = n;
            else if (tile == 0 && !k && n >= 1001 && n <= 1099) tile = n;
            else return stem;
            stem = stem.Substring(0, cut).TrimEnd(NameSeparators.ToCharArray());
        }
    }

    /// <summary>The name a colour picture shares with its set: "Hull" of "Hull_Base_color" and of "Hull_Base_color_4K"
    /// (`word`: the index of its colour word); null for a name that does not end in a colour word after a separator, a
    /// size and a tile set aside.</summary>
    internal static string ColourBase(string stem, out int word)
    {
        word = -1;
        stem = WithoutEnding(stem, out _, out _);
        for (int i = 1; i < stem.Length - 1; i++)
        {
            if (NameSeparators.IndexOf(stem[i]) < 0) continue;
            string rest = new string(stem.Substring(i + 1).Where(c => NameSeparators.IndexOf(c) < 0).ToArray()).ToLowerInvariant();
            word = Array.IndexOf(ColourWords, rest);
            if (word >= 0 && ShortColourWords.Contains(rest) && stem.Length - i - 1 != rest.Length) word = -1;
            if (word >= 0) return stem.Substring(0, i);
        }
        return null;
    }

    /// <summary>The material's colour texture is not known and a folder of textures could give it: a texture the FBX names
    /// that the copy cannot hold (missing, unreadable, unsupported), or a material that names other textures, no colour,
    /// and has no usable colour picture beside them.</summary>
    public static bool WantsFolder(FbxTextureRow r)
        => r.Part.Length == 0 && r.HasUv && !r.PickedNone && r.Picked.Length == 0
           && ((r.NeedsPick && r.FromFbx.Length > 0) || (r.FbxState.Length == 0 && r.OtherTextures != null && r.OtherTextures.Length > 0));

    /// <summary>The first word of a texture's name after its set's name: "Normal" of "Hull_Normal_OpenGL". A word of five
    /// letters or more may also start it ("NormalOpenGL", "MetallicRoughness").</summary>
    internal static readonly string[] MapWords = { "normal", "nrm", "nor", "nm", "n", "bump", "height", "h", "disp", "displacement", "roughness", "rough", "r", "gloss", "glossiness",
        "metallic", "metalness", "metal", "mtl", "m", "specular", "spec", "s", "opacity", "alpha", "transparency", "mask", "a", "o", "ao", "occlusion", "ambient", "mixed", "orm", "arm",
        "emissive", "emission", "emit", "e" };

    /// <summary>A file's name without folder and extension, by the text alone: a name an FBX gives may hold characters a
    /// path cannot ('|', '&lt;'), and System.IO.Path throws on those.</summary>
    static string StemOf(string pathOrName)
    {
        string name = FbxMaterials.Basename(pathOrName);
        int dot = name.LastIndexOf('.');
        return dot > 0 ? name.Substring(0, dot) : name;
    }

    /// <summary>`stem` is `shared`, a separator, and then a map word: "Hull_Normal_OpenGL" for "Hull"; not "Wheel_Front_Normal"
    /// for "Wheel" (another set), nor "Material.001_Normal" for "Material". A single letter is a map word only as the LAST
    /// word ("T_Tank_N"): in "Wheel_R_Normal" the R is the right wheel, not roughness.</summary>
    static bool OfSet(string stem, string shared)
    {
        if (stem.Length <= shared.Length || !stem.StartsWith(shared, StringComparison.OrdinalIgnoreCase) || NameSeparators.IndexOf(stem[shared.Length]) < 0) return false;
        string[] words = stem.Substring(shared.Length + 1).ToLowerInvariant().Split(NameSeparators.ToCharArray(), StringSplitOptions.RemoveEmptyEntries);
        bool IsMapWord(string word, bool last) => (word.Length > 1 || last)
            && MapWords.Any(w => word == w || (w.Length >= 5 && word.StartsWith(w, StringComparison.Ordinal)));
        if (words.Length == 0 || !IsMapWord(words[0], words.Length == 1)) return false;
        // A later map word marks a more specific set (Roof_Metal_Normal belongs to Roof_Metal).
        // Metallic-roughness is a map name in its own right.
        for (int i = 1; i < words.Length; i++)
        {
            if (i == 1 && (words[0] == "metallic" || words[0] == "metalness" || words[0] == "metal")
                && (words[i] == "rough" || words[i] == "roughness")) continue;
            if (IsMapWord(words[i], i == words.Length - 1)) return false;
        }
        return true;
    }

    internal static string ColourFor(IEnumerable<string> others, IEnumerable<string> candidates, out string unclear) => ColourFor(others, candidates, out unclear, out _);

    /// <summary>The colour picture that belongs to a material's other textures (`others`: their file names or paths): the
    /// one of `candidates` (paths of .png, .jpg, .jpeg or .tga files) named as one of those textures starts plus a colour
    /// word - "Hull_Base_color.png" for "Hull_Normal_OpenGL.png". The texture's own name must go on with a map word after
    /// the shared part (OfSet), so "Wheel_Albedo" is not taken for "Wheel_Front_Normal"; a candidate that IS one of the
    /// other textures ("Hull_Specular_Color.png") is never the colour. A size or a tile at the end of a name is set aside
    /// (WithoutEnding); a picture of a tile is the colour of textures of that tile only. Of several, the longest shared
    /// name wins, then the colour word's order, the texture's own tile, the texture's own size, no size, the larger size,
    /// the extension's order, the shallowest folder and the path. Not told apart (null, their names in
    /// `unclear`, their paths in `tied`): two candidates whose shared names are not one inside the other, and two equal
    /// on every count that lie in two FOLDERS (two spellings in one folder are one set: the first by name).</summary>
    internal static string ColourFor(IEnumerable<string> others, IEnumerable<string> candidates, out string unclear, out List<string> tied)
    {
        unclear = null; tied = null;
        var names = new HashSet<string>(others.Select(FbxMaterials.Basename), StringComparer.OrdinalIgnoreCase);
        var stems = names.Select(StemOf).Where(x => x.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(x => { string name = WithoutEnding(x, out int size, out int tile); return (name, size, tile); }).ToList();
        var seen = new HashSet<string>(PathComparer);
        var found = new List<(string path, string shared, int word, int fit, int size, int ext, int depth)>();
        foreach (string candidate in candidates)
        {
            string path = candidate.Replace('\\', '/'), name = FbxMaterials.Basename(path);
            int ext = Array.FindIndex(PickExtensions, e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));
            if (ext < 0 || names.Contains(name) || !seen.Add(path)) continue;
            string shared = ColourBase(StemOf(name), out int word);
            if (shared == null) continue;
            WithoutEnding(StemOf(name), out int size, out int tile);
            var set = stems.Where(s => OfSet(s.name, shared)).ToList();
            if (set.Count == 0) continue;
            // A single GLB texture cannot supply several UDIM tiles. Use a tiled candidate only for one known tile.
            if (tile != 0 && (!set.Any(s => s.tile == tile) || set.Any(s => s.tile != 0 && s.tile != tile))) continue;
            if (tile != 0) set.RemoveAll(s => s.tile == 0);
            int fit = (tile == 0 && set.Any(s => s.tile != 0) ? 3 : 0) + (set.Any(s => s.size == size) ? 0 : size == 0 ? 1 : 2);
            found.Add((path, shared, word, fit, size, ext, path.Count(c => c == '/')));
        }
        if (found.Count == 0) return null;
        string longest = found.OrderByDescending(f => f.shared.Length).First().shared;
        bool Inside(string shorter) => string.Equals(shorter, longest, StringComparison.OrdinalIgnoreCase)
            || (shorter.Length < longest.Length && longest.StartsWith(shorter, StringComparison.OrdinalIgnoreCase) && NameSeparators.IndexOf(longest[shorter.Length]) >= 0);
        if (!found.All(f => Inside(f.shared)))
        {
            tied = found.Select(f => f.path).ToList();
            unclear = string.Join(", ", found.Select(f => FbxMaterials.Basename(f.path)).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal));
            return null;
        }
        var ranked = found.Where(f => f.shared.Length == longest.Length).OrderBy(f => f.word).ThenBy(f => f.fit).ThenByDescending(f => f.size).ThenBy(f => f.ext).ThenBy(f => f.depth).ThenBy(f => f.path, StringComparer.Ordinal).ToList();
        var best = ranked[0];
        // equal on every count in ANOTHER folder ("Texture" and "4K Texture", two models under one parent)
        string FolderOf(string path) => path.Substring(0, path.LastIndexOf('/') + 1);
        var equal = ranked.Where(f => f.word == best.word && f.fit == best.fit && f.size == best.size && f.ext == best.ext && f.depth == best.depth)
            .GroupBy(f => FolderOf(f.path), PathComparer).Select(g => g.First()).ToList();
        if (equal.Count > 1)
        {
            string Tail(string path) { int cut = path.LastIndexOf('/'); int before = cut > 0 ? path.LastIndexOf('/', cut - 1) : -1; return path.Substring(before + 1); }
            tied = equal.Select(f => f.path).ToList();
            var tails = tied.Select(Tail).ToArray();
            unclear = string.Join(", ", tails.Distinct(PathComparer).Count() == tails.Length ? (IEnumerable<string>)tails : tied);
            return null;
        }
        return best.path;
    }

    // Validate the leading candidates before accepting a match or calling it ambiguous.
    static string UsableColourFor(FbxTextureRow row, IEnumerable<string> candidates, out string unclear, out string rejected)
    {
        var left = candidates.ToList();
        unclear = null; rejected = null;
        while (left.Count > 0)
        {
            string found = ColourFor(row.OtherTextures ?? Array.Empty<string>(), left, out unclear, out var tied);
            if (found == null && tied == null) return null;
            var unusable = new HashSet<string>(PathComparer);
            IEnumerable<string> leading = found != null ? new[] { found } : (IEnumerable<string>)tied;
            foreach (string file in leading)
            {
                if (ReadPick(file, out _, out _, out _, out string why, row.OpacityWidth, row.OpacityHeight) != null) continue;
                unusable.Add(file);
                if (rejected == null) rejected = "skipped " + FbxMaterials.Basename(file) + " (" + why + ")";
            }
            if (unusable.Count == 0) return found;
            left.RemoveAll(unusable.Contains);
            unclear = null;
        }
        return null;
    }

    /// <summary>The names of the files in `folder`, in ordinal order; none for a folder that cannot be listed or holds more
    /// than MaxBesideFiles.</summary>
    static string[] FilesOf(string folder, Dictionary<string, string[]> listed)
    {
        if (listed.TryGetValue(folder, out var names)) return names;
        try
        {
            names = Directory.EnumerateFiles(folder).Take(MaxBesideFiles + 1).Select(Path.GetFileName).ToArray();
            if (names.Length > MaxBesideFiles) names = new string[0];
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { names = new string[0]; }
        Array.Sort(names, StringComparer.Ordinal);
        return listed[folder] = names;
    }

    /// <summary>A material the FBX gives no colour texture: the picture found beside its other textures becomes the row's
    /// ("beside"), or the row notes why one that lies there is not used.</summary>
    static void FindBeside(FbxTextureRow row, FbxMaterials.Material from, HafModel model, HafMaterial written, Func<string, IEnumerable<string>> list)
    {
        var names = new List<string>(); var beside = new List<string>(); var folders = new List<string>();
        foreach (var slot in new[] { from.NormalTex, from.RoughnessTex, from.MetallicTex, from.AlphaTex, from.SpecularTex, from.EmissionColorTex, from.EmissionStrengthTex })
        {
            string p = slot.Image?.FilePath ?? "";
            string name = FbxMaterials.Basename(p);
            if (name.Length == 0) continue;
            if (!names.Contains(name, StringComparer.OrdinalIgnoreCase)) names.Add(name);
            // the folder of a file that is THERE (a placeholder's path is only what the FBX names)
            try
            {
                if (!Path.IsPathRooted(p) || !File.Exists(p)) continue;
                string folder = Path.GetDirectoryName(Path.GetFullPath(p)).Replace('\\', '/');   // "D:/" for a file in a drive's root: "D:" would be the drive's CURRENT folder
                if (folders.Contains(folder, PathComparer)) continue;
                folders.Add(folder);
                foreach (string file in list(folder)) beside.Add((folder.EndsWith("/") ? folder : folder + "/") + file);
            }
            catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is IOException || e is UnauthorizedAccessException) { }
        }
        row.OtherTextures = names.ToArray();
        if (FbxOpacity(model, written) is HafImage opacity)
        {
            var shape = opacity.MimeType == "image/png" ? PngCodec.ReadInfo(opacity.Bytes) : null;
            row.OpacityWidth = shape != null && shape.BitDepth != 16 && !shape.Interlaced ? shape.Width : -1;
            row.OpacityHeight = shape?.Height ?? 0;
        }
        if (beside.Count == 0) return;
        string found = UsableColourFor(row, beside, out string unclear, out string rejected);
        if (unclear != null) { row.BesideNote = "more than one colour picture lies beside its other textures - " + unclear + " - pick one, or Texture folder… with the folder to take it from"; return; }
        if (rejected != null && found == null) row.BesideNote = rejected;
        if (found == null) return;
        row.FbxState = "beside"; row.FromFbx = found;
    }

    /// <summary>The image that holds the FBX's own opacity for a material WITHOUT a colour texture from the FBX: its written
    /// base-colour texture is there for the alpha alone. Null when the material has none.</summary>
    static HafImage FbxOpacity(HafModel m, HafMaterial mat)
    {
        if (mat.AlphaMode == "OPAQUE" || mat.BaseColorTexture < 0 || mat.BaseColorTexture >= m.Textures.Count) return null;
        int source = m.Textures[mat.BaseColorTexture].Source;
        return source >= 0 && source < m.Images.Count ? m.Images[source] : null;
    }

    /// <summary>Why the candidate cannot be combined with the opacity image, based on the image headers.</summary>
    static string CannotGoUnder(byte[] bytes, int width, int height)
    {
        if (width < 0) return "the FBX's opacity picture cannot be read here";
        int w, h;
        if (PngCodec.IsPng(bytes))
        {
            var info = PngCodec.ReadInfo(bytes);
            if (info == null) return "it is a damaged PNG";
            if (info.BitDepth == 16 || info.Interlaced) return "a 16-bit or interlaced PNG cannot be combined with the FBX's opacity picture here";
            w = info.Width; h = info.Height;
        }
        else if (bytes.Length > 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF) return "a JPEG cannot be combined with the FBX's opacity picture here";
        else if (FbxMaterials.TgaHeader(bytes)) { w = bytes[12] | bytes[13] << 8; h = bytes[14] | bytes[15] << 8; }
        else return "it is not a PNG, JPEG or TGA file";
        return width == w && height == h ? null : "it is " + w + " x " + h + " and the FBX's opacity picture " + width + " x " + height;
    }

    /// <summary>The colour of `bytes` (a picture as the copy would hold it) with the alpha of `opacity`, as a new PNG; null
    /// with `lost` when the two cannot be combined here (a JPEG, a 16-bit or interlaced PNG, two sizes).</summary>
    static byte[] UnderOpacity(byte[] bytes, string mime, HafImage opacity, out string lost)
    {
        lost = null;
        if (mime != "image/png") { lost = "a JPEG cannot be combined with it here"; return null; }
        byte[] colour = PngCodec.Decode(bytes, out var ci, out string why);
        if (colour == null) { lost = "the picture cannot be combined with it here (" + why + ")"; return null; }
        PngCodec.Info oi = null;
        byte[] alpha = opacity.MimeType == "image/png" && opacity.Bytes != null ? PngCodec.Decode(opacity.Bytes, out oi, out why) : null;
        if (alpha == null) { lost = "it cannot be read here"; return null; }
        if (ci.Width != oi.Width || ci.Height != oi.Height) { lost = "the picture is " + ci.Width + " x " + ci.Height + " and it is " + oi.Width + " x " + oi.Height; return null; }
        var both = (byte[])colour.Clone();
        for (int i = 3; i < both.Length; i += 4) both[i] = alpha[i];
        return PngCodec.Encode(ci.Width, ci.Height, both, true);
    }

    /// <summary>"Texture folder…": every row whose FBX texture is missing or unreadable (and that the user has not picked for)
    /// gets the file of that name found in `folder` or below it - the same name first, else the same name as .png, .jpg,
    /// .jpeg or .tga (a seller's folder often holds another format than the FBX names). Case is ignored; the shallowest match
    /// wins, then the first in name order. For rows with no named colour texture, rank usable matches by their set name
    /// only after the directory walk is complete. A folder match can replace a colour found beside the other textures.
    /// Existing picks stay in place. Returns a result per row looked for and a notice if the walk was capped.</summary>
    public static List<string> PickFromFolder(IList<FbxTextureRow> rows, string folder, int maxFiles = 200000)
    {
        var lines = new List<string>();
        var wanted = MaterialRows(rows).Where(r => r.NeedsPick && r.HasUv && r.FromFbx.Length > 0).ToList();   // a part row follows its material
        var colourless = MaterialRows(rows).Where(r => r.HasUv && !r.PickedNone && r.Picked.Length == 0 && NoColourFromFbx(r)
            && r.OtherTextures != null && r.OtherTextures.Length > 0).ToList();
        var colours = new List<string>();   // every picture under the folder whose name ends in a colour word, as the walk meets them
        if (wanted.Count == 0 && colourless.Count == 0)
        {
            int own = MaterialRows(rows).Count(r => r.PickedNone || r.Picked.Length > 0);
            lines.Add("no texture is missing" + (own == 0 ? "" : ", and " + own + (own == 1 ? " material keeps its pick" : " materials keep their picks") + " (FBX in a row takes a pick back)"));
            return lines;
        }
        var lookup = wanted.Select(row =>
        {
            // by the text alone: a name the FBX gives may hold what a path cannot, and System.IO.Path throws on it
            string name = FbxMaterials.Basename(row.FromFbx);
            string stem = StemOf(name);
            var names = PickExtensions.Select(ext => stem + ext);
            if (PickExtensions.Contains(name.Substring(stem.Length), StringComparer.OrdinalIgnoreCase)) names = new[] { name }.Concat(names);
            return (row, name, candidates: names.ToArray());
        }).ToArray();
        var needed = new HashSet<string>(lookup.SelectMany(x => x.candidates), StringComparer.OrdinalIgnoreCase);
        // Look up only candidate names, shallowest first. An unreadable match must not hide the next candidate.
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(new DirectoryInfo(folder));
        int seen = maxFiles > 0 ? 1 : 0;
        bool capped = false;
        while (queue.Count > 0 && seen < maxFiles && (needed.Count > 0 || colourless.Count > 0))
        {
            DirectoryInfo dir = queue.Dequeue();
            int remaining = maxFiles - seen;
            FileSystemInfo[] entries;
            try { entries = dir.EnumerateFileSystemInfos().Take(remaining + 1).ToArray(); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { continue; }
            if (entries.Length > remaining) { capped = true; Array.Resize(ref entries, remaining); }
            seen += entries.Length;
            foreach (var entry in entries.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Name, StringComparer.Ordinal))
            {
                if (entry is DirectoryInfo sub)
                {
                    if ((sub.Attributes & FileAttributes.ReparsePoint) == 0) queue.Enqueue(sub);
                }
                else
                {
                    string path = entry.FullName.Replace('\\', '/');
                    if (needed.Contains(entry.Name) && ReadPick(path, out _, out _, out _, out _) != null)
                    {
                        byName[entry.Name] = path;
                        needed.Remove(entry.Name);
                    }
                    if (colourless.Count > 0 && PickExtensions.Any(e => entry.Name.EndsWith(e, StringComparison.OrdinalIgnoreCase)) && ColourBase(StemOf(entry.Name), out _) != null)
                        colours.Add(path);
                }
            }
        }
        foreach (var entry in lookup)
        {
            string found = null;
            foreach (string name in entry.candidates)
                if (byName.TryGetValue(name, out found)) break;
            if (found != null) { entry.row.Picked = found; entry.row.PickedFromFolder = false; lines.Add(entry.row.Material + ": " + entry.name + " -> " + found); }
            else lines.Add(entry.row.Material + ": " + entry.name + " not found");
        }
        bool incomplete = capped || queue.Count > 0;
        // The unsearched portion may contain a better match or turn a match into a tie.
        foreach (var row in colourless)
        {
            if (incomplete) break;
            var others = row.OtherTextures ?? new string[0];
            string like = "a colour picture named like " + string.Join(", ", others);
            string found = UsableColourFor(row, colours, out string unclear, out string rejected);
            if (row.FbxState == "beside" && (found == null || PathComparer.Equals(found, row.FromFbx)))
                lines.Add(row.Material + ": keeps " + FbxMaterials.Basename(row.FromFbx) + ", found beside its other textures (" + (found != null ? "the same file" : unclear != null ? "not told apart here: " + unclear : rejected ?? "no colour picture for it here") + ")");
            else if (found != null)
            {
                row.Picked = found;
                row.PickedFromFolder = true;
                lines.Add(row.Material + ": " + like + " -> " + found);
            }
            else lines.Add(row.Material + ": " + like + (unclear != null ? " is not told apart (" + unclear + ")" : " not found" + (rejected == null ? "" : " (" + rejected + ")")));
        }
        if (capped || (incomplete && (needed.Count > 0 || colourless.Count > 0))) lines.Add("(the search stopped after " + seen + " files and folders: pick a folder closer to the textures)");
        return lines;
    }

    static string ReadPick(string path, out byte[] image, out bool reEncoded, out bool hasAlpha, out string why, int opacityWidth = 0, int opacityHeight = 0)
    {
        reEncoded = false; hasAlpha = false;
        byte[] file;
        try { file = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
        { image = null; why = "cannot be read (" + e.Message + ")"; return null; }
        if (opacityWidth != 0 && (why = CannotGoUnder(file, opacityWidth, opacityHeight)) != null) { image = null; return null; }
        string mime = Encode(file, out image, out why, out hasAlpha);
        if (mime == null) why = "is " + why;
        else reEncoded = mime == "image/png" && !PngCodec.IsPng(file);
        return mime;
    }

    /// <summary>A picked file as the copy holds it: PNG and JPEG bytes as they are, a TGA's pixels (as Blender reads them)
    /// as a new PNG. Null with `why` for anything else.</summary>
    internal static string Encode(byte[] file, out byte[] bytes, out string why) => Encode(file, out bytes, out why, out _);

    static string Encode(byte[] file, out byte[] bytes, out string why, out bool hasAlpha)
    {
        bytes = null; why = null; hasAlpha = false;
        if (PngCodec.IsPng(file))
        {
            var info = PngCodec.ReadInfo(file);
            if (info == null) { why = "a damaged PNG"; return null; }
            // Keep the PNG itself, but check its scanlines when the decoder supports its shape.
            hasAlpha = true;
            if (info.BitDepth != 16 && !info.Interlaced)
            {
                var pixels = PngCodec.Decode(file, out _, out string reason);
                if (pixels == null && reason != "PNG dimensions exceed managed buffer limits")
                { why = "a damaged PNG (" + reason + ")"; return null; }
                if (pixels != null) hasAlpha = PixelsHaveAlpha(pixels);
            }
            bytes = file; return "image/png";
        }
        if (file.Length > 3 && file[0] == 0xFF && file[1] == 0xD8 && file[2] == 0xFF)
        {
            if (!FbxMaterials.JpegInfo(file, out _, out _, out _)) { why = "a damaged JPEG"; return null; }
            bytes = file; return "image/jpeg";
        }
        if (FbxMaterials.TgaHeader(file))
        {
            if (!BlenderTga.Decode(file, out int w, out int h, out byte[] rgba, out int planes, out string twhy)) { why = "a TGA that cannot be read (" + twhy + ")"; return null; }
            hasAlpha = planes == 32 && PixelsHaveAlpha(rgba);
            bytes = planes == 8 ? PngCodec.EncodeGrey(w, h, rgba) : PngCodec.Encode(w, h, rgba, planes == 32);
            return "image/png";
        }
        why = "not a PNG, JPEG or TGA file";
        return null;
    }

    /// <summary>The exporter's sampler (linear, mipmaps, repeat), added when the model has none like it.</summary>
    static int DefaultSampler(HafModel m)
    {
        const string json = "{\"magFilter\":9729,\"minFilter\":9987}";
        int at = m.Samplers.IndexOf(json);
        if (at >= 0) return at;
        m.Samplers.Add(json);
        return m.Samplers.Count - 1;
    }

    /// <summary>Textures and images no material reads any more (a replaced or removed texture) are left out, the indices
    /// renumbered. Not done when a material carries extensions (their texture references are not interpreted here).</summary>
    internal static void DropUnused(HafModel m)
    {
        if (m.Materials.Any(x => x.ExtensionsJson != null && x.ExtensionsJson.Contains("\"index\""))) return;
        var usedTex = new SortedSet<int>();
        foreach (var x in m.Materials)
            foreach (int t in new[] { x.BaseColorTexture, x.MetallicRoughnessTexture, x.NormalTexture, x.OcclusionTexture, x.EmissiveTexture })
                if (t >= 0 && t < m.Textures.Count) usedTex.Add(t);
        var usedImg = new SortedSet<int>(usedTex.Select(t => m.Textures[t].Source).Where(s => s >= 0 && s < m.Images.Count));
        if (usedTex.Count == m.Textures.Count && usedImg.Count == m.Images.Count) return;
        var texMap = new Dictionary<int, int>(); var imgMap = new Dictionary<int, int>();
        var images = usedImg.Select(i => m.Images[i]).ToList();
        int k = 0; foreach (int i in usedImg) imgMap[i] = k++;
        var textures = usedTex.Select(t => m.Textures[t]).ToList();
        k = 0; foreach (int t in usedTex) texMap[t] = k++;
        foreach (var t in textures) t.Source = t.Source >= 0 && imgMap.TryGetValue(t.Source, out int ni) ? ni : -1;
        int Map(int t) => t >= 0 && texMap.TryGetValue(t, out int nt) ? nt : -1;
        foreach (var x in m.Materials)
        {
            x.BaseColorTexture = Map(x.BaseColorTexture); x.MetallicRoughnessTexture = Map(x.MetallicRoughnessTexture);
            x.NormalTexture = Map(x.NormalTexture); x.OcclusionTexture = Map(x.OcclusionTexture); x.EmissiveTexture = Map(x.EmissiveTexture);
        }
        m.Images.Clear(); m.Images.AddRange(images);
        m.Textures.Clear(); m.Textures.AddRange(textures);
    }

    // ------------------------------------------------------------------------------------------ the picks beside the copy

    /// <summary>The picks kept in the sidecar laid over the rows (a material the sidecar names and the rows do not is
    /// ignored); false when there is no readable sidecar.</summary>
    public static bool LoadPicks(string sidecarPath, IList<FbxTextureRow> rows)
    {
        JObject doc;
        try { if (!File.Exists(sidecarPath)) return false; doc = JObject.Parse(File.ReadAllText(sidecarPath, Encoding.UTF8)); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is Newtonsoft.Json.JsonException) { return false; }
        // a hand-edited file may hold anything: only an integer version and an object of strings count
        if (!JToken.DeepEquals(doc["version"], new JValue(SidecarVersion)) || !(doc["textures"] is JObject picks)) return false;
        var parts = doc["parts"] as JObject;   // { "part": { "material": "file" } } (absent in a file written before 2026-11-28)
        var folderTextures = doc["folderTextures"] as JObject;
        foreach (var row in rows)
        {
            var from = row.Part.Length == 0 ? picks : parts?[row.Part] as JObject;
            if (!(from?[row.Material] is JValue v) || v.Type != JTokenType.String) continue;
            string p = (string)v;
            row.PickedNone = p.Length == 0; row.Picked = p;
            row.PickedFromFolder = row.Part.Length == 0 && !row.PickedNone && JToken.DeepEquals(folderTextures?[row.Material], v);
        }
        return true;
    }

    /// <summary>The sidecar text for the rows' picks (only the rows the user changed), or null when there is none.</summary>
    public static string PicksJson(IList<FbxTextureRow> rows)
    {
        var picks = new JObject(); var parts = new JObject(); var folderTextures = new JObject();
        foreach (var row in rows)
        {
            if (!row.PickedNone && row.Picked.Length == 0) continue;
            string value = row.PickedNone ? "" : row.Picked.Replace('\\', '/');
            if (row.Part.Length == 0)
            {
                picks[row.Material] = value;
                if (row.PickedFromFolder && !row.PickedNone) folderTextures[row.Material] = value;
                continue;
            }
            if (!(parts[row.Part] is JObject one)) parts[row.Part] = one = new JObject();
            one[row.Material] = value;
        }
        if (picks.Count == 0 && parts.Count == 0) return null;
        var doc = new JObject { ["version"] = SidecarVersion, ["textures"] = picks };
        if (folderTextures.Count > 0) doc["folderTextures"] = folderTextures;
        if (parts.Count > 0) doc["parts"] = parts;
        return doc.ToString(Newtonsoft.Json.Formatting.Indented);
    }

    /// <summary>Converts: reads the .fbx, applies the picks (the rows', else the sidecar's), writes the copy and the sidecar.
    /// Returns false when the user kept an existing copy (`confirmOverwrite` said no) or the reader left the file to
    /// Blender (`leave` set); `rows` are the model's, with the picks that were applied.</summary>
    public static bool Convert(string fbxPath, string glbPath, IList<FbxTextureRow> picks, Func<bool> confirmOverwrite,
        out List<FbxTextureRow> rows, out bool unchanged, out string leave, out string report, Action<List<FbxTextureRow>> whereAreTheTextures = null)
        => Convert(FbxImport.Read(fbxPath.Trim()), glbPath, picks, confirmOverwrite, out rows, out unchanged, out leave, out report, whereAreTheTextures);

    /// <summary>`whereAreTheTextures`: called with the rows at the FIRST conversion (no picks given, no copy at `glbPath`
    /// yet) when a material's colour texture is not known (WantsFolder), before anything is written; the picks it puts in
    /// the rows are applied and kept like any other.</summary>
    internal static bool Convert(FbxImport.Scene scene, string glbPath, IList<FbxTextureRow> picks, Func<bool> confirmOverwrite,
        out List<FbxTextureRow> rows, out bool unchanged, out string leave, out string report, Action<List<FbxTextureRow>> whereAreTheTextures = null)
    {
        unchanged = false; report = null;
        var model = Read(scene, out rows, out leave, out var dropped);
        if (model == null) return false;
        string sidecar = SidecarPath(glbPath);
        var applied = new List<string>();
        if (picks != null)
            foreach (var row in rows)
            {
                var p = picks.FirstOrDefault(x => x.Material == row.Material && (x.Part ?? "") == row.Part);
                if (p != null) { row.Picked = p.Picked ?? ""; row.PickedNone = p.PickedNone; row.PickedFromFolder = p.PickedFromFolder; }
            }
        else
        {
            LoadPicks(sidecar, rows);
            if (whereAreTheTextures != null && !File.Exists(glbPath))
            {
                // A sidecar can outlive its GLB. A stale pick should not suppress the first-conversion prompt.
                foreach (var row in MaterialRows(rows))
                {
                    if (!row.HasUv || row.PickedNone || row.Picked.Length == 0) continue;
                    int opacityWidth = row.PickedFromFolder ? row.OpacityWidth : 0;
                    if (ReadPick(row.Picked, out _, out _, out _, out string why, opacityWidth, row.OpacityHeight) != null) continue;
                    applied.Add("IGNORED a kept pick - the texture for '" + row.Material + "' " + why + ": " + row.Picked);
                    row.Picked = "";
                    row.PickedFromFolder = false;
                }
                if (MaterialRows(rows).Any(WantsFolder)) whereAreTheTextures(rows);
            }
        }
        // the picks the user just made are applied or refused whole (the rows stay to correct them); the ones kept beside
        // the copy can have gone stale since, and are dropped one by one, with a line each
        applied.AddRange(ApplyPicks(model, rows, picks == null));
        if (!MaxModel.WriteGlbBeside(model, glbPath, out unchanged, confirmOverwrite)) return false;
        // the copy is in place: from here on nothing may report the conversion as failed
        string sidecarTrouble = null;
        try
        {
            string json = PicksJson(rows);
            bool sidecarHas = File.Exists(sidecar);
            if (json != null && (!sidecarHas || File.ReadAllText(sidecar, Encoding.UTF8) != json)) WritePicks(sidecar, json, sidecarHas);
            else if (json == null && sidecarHas) File.Delete(sidecar);
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
        { sidecarTrouble = e.Message; }
        report = Report(model, rows, applied);
        foreach (var line in applied) if (line.StartsWith("IGNORED") || line.StartsWith("WARNING")) report += "\n" + line;
        if (dropped.Count > 0)
            report += "\n\nLeft out (the reader cannot write these textures as Blender would; pick a .png, .jpg or .tga in the rows):\n  "
                + string.Join("\n  ", dropped.Select(d => d.material + " (" + d.socket + "): " + d.why));
        if (sidecarTrouble != null)
            report += "\n\nWARNING: the copy was written, but your texture picks could not be kept beside it (" + sidecarTrouble + "): "
                + Path.GetFileName(sidecar) + " is out of date, and picking the .fbx again would not repeat them.";
        if (scene.Placed.Count > 0)
            report += "\n\nTexture repeats written into the UVs (the FBX scales these textures; Blender would write an extension the tools do not read):\n  " + string.Join("\n  ", scene.Placed);
        // a texture search the reader stopped (FbxMaterials.TextureSearch): Blender would have searched on
        string cut = scene.SearchCutLine();
        if (cut != null) report += "\n\nWARNING: " + cut;
        if (scene.ImportOnly.Count > 0)
        {
            var users = new List<string>();
            foreach (var n in model.Nodes) if (n.Mesh >= 0 && scene.ImportOnly.Any(w => w.StartsWith("mesh '" + BaseMeshName(model.Meshes[n.Mesh].Name) + "'"))) users.Add(n.Name);
            report += "\n\nShading differs from a Blender glTF export on " + string.Join(", ", users.Distinct()) + ": the copy keeps the FBX's own normals (as Blender shows them after import); "
                + "Blender's exporter would move some sharp edges because of a Blender bug. The shape is the same.\n  " + string.Join("\n  ", scene.ImportOnly);
        }
        return true;
    }

    static void WritePicks(string sidecar, string json, bool replace)
    {
        string full = Path.GetFullPath(sidecar);
        string temporary = MaxModel.TemporaryBeside(full);
        bool staged = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                staged = true;
                using var writer = new StreamWriter(stream, new UTF8Encoding(false));
                writer.Write(json);
            }
            if (replace) File.Replace(temporary, full, null);
            else File.Move(temporary, full);
        }
        finally
        {
            if (staged)
                try { File.Delete(temporary); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>What was written: parts, triangles, each material's texture.</summary>
    public static string Report(HafModel m, IList<FbxTextureRow> rows, IList<string> applied)
    {
        var sb = new StringBuilder();
        int parts = m.Nodes.Count(n => n.Mesh >= 0);
        sb.Append(parts).Append(parts == 1 ? " part, " : " parts, ").Append(m.TriangleCount.ToString("N0")).Append(" triangles, ")
          .Append(m.Materials.Count).Append(m.Materials.Count == 1 ? " material, " : " materials, ").Append(m.Images.Count).Append(m.Images.Count == 1 ? " texture." : " textures.").AppendLine();
        if (m.Animations.Count > 0) sb.Append(m.Animations.Count).Append(" animation(s) kept.").AppendLine();
        sb.AppendLine().AppendLine("Colour textures:");
        foreach (var r in MaterialRows(rows)) sb.Append("  ").Append(r.Material).Append(": ").Append(r.Describe()).Append(r.HasUv ? "" : " (no UVs)").AppendLine();
        var partPicks = rows.Where(r => r.Part.Length > 0 && (r.PickedNone || r.Picked.Length > 0)).ToList();
        if (partPicks.Count > 0)
        {
            sb.AppendLine().AppendLine("Per part:");
            foreach (var r in partPicks) sb.Append("  ").Append(r.Part).Append(" (").Append(r.Material.Length > 0 ? r.Material : "no material").Append("): ").Append(r.Describe()).AppendLine();
        }
        int missing = MaterialRows(rows).Count(r => r.NeedsPick);
        if (missing > 0) sb.AppendLine().Append(missing).Append(missing == 1 ? " texture the FBX names was" : " textures the FBX names were").Append(" not found: pick the file in the texture rows under the source field, then Re-convert.").AppendLine();
        return sb.ToString().TrimEnd();
    }
}
