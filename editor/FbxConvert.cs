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
    public string FbxState = "";       // "found", "missing", "unreadable" or "" (the FBX gives no colour texture)
    public string Picked = "";         // the user's file over it ("" = the FBX's own)
    public bool PickedNone;            // the user removed the texture (the material's own colour)
    public bool HasUv;                 // the material's triangles carry UVs (a texture can show)
    public int Triangles;              // the material's triangles
    public float[] OwnColour = { 1, 1, 1 };   // the FBX's diffuse colour (Blender's base colour): what "none" shows
    public string Unsupported = "";    // FbxState "unsupported": why the reader left the FBX's texture out (an image format it cannot write as Blender would)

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
            default: return "none (a flat colour)";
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
        for (int i = 0; i < model.Materials.Count; i++)
        {
            var row = new FbxTextureRow { Material = model.Materials[i].Name };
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
            }
            foreach (var mesh in model.Meshes)
                foreach (var p in mesh.Primitives)
                    if (p.Material == i)
                    {
                        row.Triangles += (int)p.TriangleCount;
                        if (p.Uv0 != null) row.HasUv = true;
                    }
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
            if (r != null && (c.Part ?? "").Length == 0) { r.Picked = c.Picked ?? ""; r.PickedNone = c.PickedNone; }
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
        // whole materials first, then parts: a part's copy starts from its material as the material rows left it
        foreach (bool partPass in new[] { false, true })
            foreach (var row in rows)
            {
                if ((row.Part.Length > 0) != partPass || (!row.PickedNone && row.Picked.Length == 0)) continue;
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
                if (tolerant)
                {
                    try { ApplyRow(m, mat, row, lines); }
                    catch (InvalidDataException e) { lines.Add("IGNORED a kept pick - " + e.Message + " (the row is back to the FBX's; pick again)"); row.Picked = ""; continue; }
                }
                else ApplyRow(m, mat, row, lines);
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
    static void ApplyRow(HafModel m, HafMaterial mat, FbxTextureRow row, List<string> lines)
    {
        string who = row.Part.Length > 0 ? (row.Material.Length > 0 ? row.Material : "(no material)") + " on " + row.Part : row.Material;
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
        ApplyFile(m, mat, row, lines);
    }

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

    static void ApplyFile(HafModel m, HafMaterial mat, FbxTextureRow row, List<string> lines)
    {
        {
            if (!row.HasUv) throw new InvalidDataException("the material '" + row.Material + "' has no UVs: a texture cannot be placed on its triangles (" + Path.GetFileName(row.Picked) + ")");
            string mime = ReadPick(row.Picked, out byte[] bytes, out bool reEncoded, out bool hasAlpha, out string why);
            if (mime == null) throw new InvalidDataException("the texture for '" + row.Material + "' " + why + ": " + row.Picked);
            int sampler = mat.BaseColorTexture >= 0 && mat.BaseColorTexture < m.Textures.Count ? m.Textures[mat.BaseColorTexture].Sampler : DefaultSampler(m);
            // one file picked for several parts (the SchnellBoat's planks) is ONE image and texture in the copy, not one each
            int img = m.Images.FindIndex(x => x.MimeType == mime && x.Bytes != null && x.Bytes.Length == bytes.Length && x.Bytes.SequenceEqual(bytes));
            if (img < 0) { m.Images.Add(new HafImage { Name = Path.GetFileNameWithoutExtension(row.Picked), MimeType = mime, Bytes = bytes }); img = m.Images.Count - 1; }
            int tex = m.Textures.FindIndex(x => x.Source == img && x.Sampler == sampler);
            if (tex < 0) { m.Textures.Add(new HafTexture { Source = img, Sampler = sampler }); tex = m.Textures.Count - 1; }
            if (mat.BaseColorTexture < 0)
            {
                // the texture IS the colour now: glTF multiplies the factor in, so a flat grey would darken the picture
                var f = mat.BaseColorFactor ?? new double[] { 1, 1, 1, 1 };
                mat.BaseColorFactor = new[] { 1.0, 1.0, 1.0, f.Length > 3 ? f[3] : 1.0 };
            }
            mat.BaseColorTexture = tex; mat.BaseColorTexCoord = 0;
            SettleAlpha(mat, hasAlpha);
            lines.Add((row.Part.Length > 0 ? (row.Material.Length > 0 ? row.Material : "(no material)") + " on " + row.Part : row.Material) + ": " + Path.GetFileName(row.Picked) + " (your choice" + (reEncoded ? ", written as PNG" : "") + ")");
        }
    }

    /// <summary>"Texture folder…": every row whose FBX texture is missing or unreadable (and that the user has not picked for)
    /// gets the file of that name found in `folder` or below it - the same name first, else the same name as .png, .jpg,
    /// .jpeg or .tga (a seller's folder often holds another format than the FBX names). Case is ignored; the shallowest match
    /// wins, then the first in name order. Returns one line per row looked for: what was taken, or that nothing was found.</summary>
    public static List<string> PickFromFolder(IList<FbxTextureRow> rows, string folder, int maxFiles = 200000)
    {
        var lines = new List<string>();
        var wanted = MaterialRows(rows).Where(r => r.NeedsPick && r.HasUv && r.FromFbx.Length > 0).ToList();   // a part row follows its material
        if (wanted.Count == 0) { lines.Add("no texture is missing"); return lines; }
        string[] extensions = { ".png", ".jpg", ".jpeg", ".tga" };
        var lookup = wanted.Select(row =>
        {
            string name = Path.GetFileName(row.FromFbx.Replace('\\', '/'));
            string stem = Path.GetFileNameWithoutExtension(name);
            var names = extensions.Select(ext => stem + ext);
            if (extensions.Contains(Path.GetExtension(name), StringComparer.OrdinalIgnoreCase)) names = new[] { name }.Concat(names);
            return (row, name, candidates: names.ToArray());
        }).ToArray();
        var needed = new HashSet<string>(lookup.SelectMany(x => x.candidates), StringComparer.OrdinalIgnoreCase);
        // Look up only candidate names, shallowest first. An unreadable match must not hide the next candidate.
        var byName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<DirectoryInfo>();
        queue.Enqueue(new DirectoryInfo(folder));
        int seen = maxFiles > 0 ? 1 : 0;
        bool capped = false;
        while (queue.Count > 0 && seen < maxFiles && needed.Count > 0)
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
                else if (needed.Contains(entry.Name) && ReadPick(entry.FullName, out _, out _, out _, out _) != null)
                {
                    byName[entry.Name] = entry.FullName.Replace('\\', '/');
                    needed.Remove(entry.Name);
                }
            }
        }
        foreach (var entry in lookup)
        {
            string found = null;
            foreach (string name in entry.candidates)
                if (byName.TryGetValue(name, out found)) break;
            if (found != null) { entry.row.Picked = found; lines.Add(entry.row.Material + ": " + entry.name + " -> " + found); }
            else lines.Add(entry.row.Material + ": " + entry.name + " not found");
        }
        if (capped || (needed.Count > 0 && queue.Count > 0)) lines.Add("(the search stopped after " + seen + " files and folders: pick a folder closer to the textures)");
        return lines;
    }

    static string ReadPick(string path, out byte[] image, out bool reEncoded, out bool hasAlpha, out string why)
    {
        reEncoded = false; hasAlpha = false;
        byte[] file;
        try { file = File.ReadAllBytes(path); }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException)
        { image = null; why = "cannot be read (" + e.Message + ")"; return null; }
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
        foreach (var row in rows)
        {
            var from = row.Part.Length == 0 ? picks : parts?[row.Part] as JObject;
            if (!(from?[row.Material] is JValue v) || v.Type != JTokenType.String) continue;
            string p = (string)v;
            row.PickedNone = p.Length == 0; row.Picked = p;
        }
        return true;
    }

    /// <summary>The sidecar text for the rows' picks (only the rows the user changed), or null when there is none.</summary>
    public static string PicksJson(IList<FbxTextureRow> rows)
    {
        var picks = new JObject(); var parts = new JObject();
        foreach (var row in rows)
        {
            if (!row.PickedNone && row.Picked.Length == 0) continue;
            string value = row.PickedNone ? "" : row.Picked.Replace('\\', '/');
            if (row.Part.Length == 0) { picks[row.Material] = value; continue; }
            if (!(parts[row.Part] is JObject one)) parts[row.Part] = one = new JObject();
            one[row.Material] = value;
        }
        if (picks.Count == 0 && parts.Count == 0) return null;
        var doc = new JObject { ["version"] = SidecarVersion, ["textures"] = picks };
        if (parts.Count > 0) doc["parts"] = parts;
        return doc.ToString(Newtonsoft.Json.Formatting.Indented);
    }

    /// <summary>Converts: reads the .fbx, applies the picks (the rows', else the sidecar's), writes the copy and the sidecar.
    /// Returns false when the user kept an existing copy (`confirmOverwrite` said no) or the reader left the file to
    /// Blender (`leave` set); `rows` are the model's, with the picks that were applied.</summary>
    public static bool Convert(string fbxPath, string glbPath, IList<FbxTextureRow> picks, Func<bool> confirmOverwrite,
        out List<FbxTextureRow> rows, out bool unchanged, out string leave, out string report)
        => Convert(FbxImport.Read(fbxPath.Trim()), glbPath, picks, confirmOverwrite, out rows, out unchanged, out leave, out report);

    internal static bool Convert(FbxImport.Scene scene, string glbPath, IList<FbxTextureRow> picks, Func<bool> confirmOverwrite,
        out List<FbxTextureRow> rows, out bool unchanged, out string leave, out string report)
    {
        unchanged = false; report = null;
        var model = Read(scene, out rows, out leave, out var dropped);
        if (model == null) return false;
        string sidecar = SidecarPath(glbPath);
        if (picks != null)
            foreach (var row in rows)
            {
                var p = picks.FirstOrDefault(x => x.Material == row.Material && (x.Part ?? "") == row.Part);
                if (p != null) { row.Picked = p.Picked ?? ""; row.PickedNone = p.PickedNone; }
            }
        else LoadPicks(sidecar, rows);
        // the picks the user just made are applied or refused whole (the rows stay to correct them); the ones kept beside
        // the copy can have gone stale since, and are dropped one by one, with a line each
        var applied = ApplyPicks(model, rows, picks == null);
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
        foreach (var line in applied) if (line.StartsWith("IGNORED")) report += "\n" + line;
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
