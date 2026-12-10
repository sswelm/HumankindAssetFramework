// HafModelLoader.cs - the one loader of a model source for every in-process port (step 6e of the native FBX reader,
// 2026-11-02): a .glb/.gltf through GlbReader, an .fbx through FbxImport + FbxModel - the HafModel Blender 5.1's FBX import
// followed by its glTF export would write for that file (held to Blender by tools/fbx_model_drill.sh), so the ports treat an
// .fbx like a .glb, except for the Vehicle Lab context limit below. A file the FBX reader leaves to Blender by name (a camera or light, shape keys, a shared skinned
// mesh datablock, a stack without its class, ...) comes back as null with the reason, and the caller takes its Blender route
// as it does for any other named limit; a file either reader refuses throws as GlbReader does (InvalidDataException,
// NotSupportedException). .obj and .blend stay Blender's (Unity's importer for a static .obj/.fbx the reader leaves).
using System;
using System.Collections.Generic;
using System.IO;

public static class HafModelLoader
{
    public const string CacheRevision = "2026-11-07.json-rounding.1";
    public const string FbxVehicleLeavePrefix = "the FBX vehicle import needs Blender: ";
    public const string FbxRigLeavePrefix = "the FBX rig import needs Blender: ";
    public const string FbxLeavePrefix = "the FBX reader leaves this file to Blender by name: ";

    /// <summary>What the loader has to tell the user about a file it DID read (a texture search the FBX reader stopped at
    /// its budget, FbxMaterials.TextureSearch). The editor sets it to the Console (FbxDoor); unset, nothing is said.</summary>
    public static Action<string> Notice;

    // the last read of each .fbx: the line of a texture search that was stopped (null: none) and the reader's named leave
    // (null: a model was built), for the caller about to hand the file to Blender - whose importer has no budget and
    // searches the whole directory tree for every such texture. Kept with the file's size and write time as that read
    // found them: an answer about a file that has changed since is not given (review of PR #329)
    sealed class FbxNote { public string Cut, Leave; public long Ticks, Length; }
    /// <summary>The texture search's budget for THIS thread's reads (the tests: a stopped search without 20,000 files).</summary>
    [ThreadStatic] internal static int? SearchBudgetOverride;
    static readonly Dictionary<string, FbxNote> fbxNotes = new Dictionary<string, FbxNote>(StringComparer.OrdinalIgnoreCase);

    static void Stamp(string full, out long ticks, out long length)
    {
        ticks = 0; length = -1;
        try { var fi = new FileInfo(full); if (fi.Exists) { ticks = fi.LastWriteTimeUtc.Ticks; length = fi.Length; } }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is ArgumentException || e is NotSupportedException) { }
    }

    static FbxNote NoteOf(string path)
    {
        if (!IsFbx(path)) return null;
        string key; try { key = Path.GetFullPath(path.Trim()); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { return null; }
        Stamp(key, out long ticks, out long length);
        lock (fbxNotes) if (fbxNotes.TryGetValue(key, out var known) && known.Ticks == ticks && known.Length == length) return known;
        try { Read(key, out _, out _); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is NotSupportedException) { return null; }
        lock (fbxNotes) return fbxNotes.TryGetValue(key, out var note) ? note : null;
    }

    /// <summary>Non-null when the read of this .fbx stops a texture search at its budget: what Blender's importer would
    /// search without end (FbxImport.Scene.SearchCutLine). The last read's answer while the file is as that read found it
    /// (size and write time); a file this session has not read, or one that changed since, is read now. Null for another
    /// kind of file, and for an .fbx the reader cannot read (Blender's to judge).</summary>
    public static string SearchCutOf(string path) => NoteOf(path)?.Cut;

    /// <summary>SearchCutOf, with the reader's named leave of the same read (null: the reader built a model, so the door
    /// converts the file; non-null: the door refuses it as well).</summary>
    public static string SearchCutOf(string path, out string leave) { var n = NoteOf(path); leave = n?.Leave; return n?.Cut; }

    /// <summary>Why this .fbx is not handed to Blender - its read stopped a texture search, and Blender's importer would
    /// run that search to its end - with the way that works for THIS file: the door, when the reader builds a model of it;
    /// the file's own texture paths, when the reader leaves it by name (the door refuses such a file too: sending the user
    /// there would send them back). Null for any other file.</summary>
    public static string BlenderSearchRefusal(string path)
    {
        string cut = SearchCutOf(path, out string leave);
        if (cut == null) return null;
        string name = Path.GetFileName(path.Trim());
        const string hours = "Blender would search a whole drive for textures that are not there - hours. ";
        return (leave == null
            ? name + " goes to Blender here, and " + hours
              + "Open the .fbx in the Model Cutter or the Model Fuser instead: it converts in seconds, and the Lab takes the _fbx.glb written beside it."
            : name + " is left to Blender by name (" + leave + "), and " + hours
              + "The Model Cutter and the Model Fuser cannot convert it either. Make the texture paths in the .fbx name files that exist (or take those textures out) and export it again.")
            + "\n\n" + cut;
    }

    public static bool IsGltf(string path) => path != null && (path.Trim().EndsWith(".glb", StringComparison.OrdinalIgnoreCase) || path.Trim().EndsWith(".gltf", StringComparison.OrdinalIgnoreCase));
    public static bool IsFbx(string path) => path != null && path.Trim().EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);
    /// <summary>A source the in-process ports read: .glb, .gltf or .fbx.</summary>
    public static bool CanRead(string path) => IsGltf(path) || IsFbx(path);
    public const string NotReadable = "the source is not a .glb/.gltf/.fbx file";

    /// <summary>The model, or null with `leave` - the FBX reader's named limit (FbxLeavePrefix + the reason) - for an .fbx the port
    /// leaves to Blender. A .glb/.gltf never leaves: it is read or it throws. Another extension throws NotSupportedException.</summary>
    public static HafModel Read(string path, out string leave) => Read(path, out leave, out _);

    static HafModel Read(string path, out string leave, out HashSet<int> composedImages)
    {
        leave = null; composedImages = null;
        if (IsGltf(path)) return GlbReader.Read(path);
        if (!IsFbx(path)) throw new NotSupportedException(NotReadable);
        string full = Path.GetFullPath(path.Trim());
        Stamp(full, out long ticks, out long length);   // before the read: a file written during it is read again when asked
        var scene = SearchBudgetOverride is int budget ? FbxImport.Read(path, budget) : FbxImport.Read(path);
        string cut = scene.SearchCutLine();
        var note = new FbxNote { Cut = cut, Ticks = ticks, Length = length };   // Cut null: read, and no search was stopped
        lock (fbxNotes) fbxNotes[full] = note;
        if (cut != null) Notice?.Invoke(Path.GetFileName(path) + ": " + cut);
        var m = FbxModel.Build(scene, out string why, out composedImages);
        if (m == null) { lock (fbxNotes) note.Leave = why; leave = FbxLeavePrefix + why; return null; }
        m.FbxSource = scene;
        m.SceneFps = (double)scene.Fps * (double)scene.FpsBase;   // bpy.context.scene.render.fps * fps_base after import_scene.fbx
        return m;
    }

    // VehicleProbe and vehicle_rig consume a direct FBX import on their Blender route. Exporting that
    // import to glTF changes skin weights, bone conventions and action ordering. Until that route is held
    // to the same convention, animated/skinned FBX must not silently produce different probe bounds or rigs.
    internal static string VehicleImportFallback(string path, HafModel model)
        => IsFbx(path) && (model.Skins.Count > 0 || model.Animations.Count > 0)
            ? FbxVehicleLeavePrefix + "a skinned or animated FBX (the direct FBX and glTF round-trip vehicle poses are not equivalent)" : null;

    public static HafModel ReadForVehicle(string path, out string leave) => ReadForVehicle(path, out leave, out _);

    // The parity drill needs the FBX reader's composition provenance, including a merged second source.
    internal static HafModel ReadForVehicle(string path, out string leave, out HashSet<int> composedImages)
    {
        var model = Read(path, out leave, out composedImages);
        if (model != null) leave = VehicleImportFallback(path, model);
        return leave == null ? model : null;
    }

    public static HafModel ReadForVehicleOrThrow(string path)
    {
        var model = ReadForVehicle(path, out string leave);
        if (model == null) throw new NotSupportedException(leave);
        return model;
    }

    // The rig route (BlenderRigAnimInProcess) has the same limit (2026-11-03, the light assault mech): rig_anim.py on the
    // Factory's FBX route imports the .fbx DIRECTLY, the reader writes Blender's glTF round trip of it, and the rig drill's
    // oracle for an .fbx is that round trip too (tools/riganim_drill.sh, step 6f: oracle_fbx_glb) - so a drill PASS says the
    // port equals the round trip, not the FBX route. On the mech the two scenes differ (9 against 8 material slots, the missing
    // texture's placeholder image dropped, placement lifted 1.63 against 0.04, the root bone's rest 1.6 against 0.38, the mesh
    // 4.3x its bones): the GLB route baked scattered pieces where the FBX route bakes the mech. A skinned or animated .fbx
    // stays on the FBX route by name until the rig drill's route row (step 6g, tools/riganim-drill/route_rows.py: the
    // script's stage 4 and export on the .fbx against the same on its round trip) holds the two equal for it - the row
    // FAILS a job this method takes whose two differ, and NOTES a left job whose two are equal (2026-11-06: the mech
    // differs in 3,863 rows of stage 4 and the export; a different joined mesh, every bone's rest, the channels' keys).
    internal static string RigImportFallback(string path, HafModel model)
        => IsFbx(path) && (model.Skins.Count > 0 || model.Animations.Count > 0)
            ? FbxRigLeavePrefix + "a skinned or animated FBX (rig_anim.py imports the .fbx directly; the reader's glTF round trip of it is not the same rig - the light assault mech, 2026-11-03)" : null;

    /// <summary>The model for the rig route, or null with `leave`: the FBX reader's named limit, or the direct-import limit above.</summary>
    public static HafModel ReadForRig(string path, out string leave)
    {
        var model = Read(path, out leave);
        if (model != null) leave = RigImportFallback(path, model);
        return leave == null ? model : null;
    }

    /// <summary>Read, with a named FBX limit thrown as NotSupportedException (for the callers that take a reader's refusal as
    /// "Blender then" already).</summary>
    public static HafModel ReadOrThrow(string path)
    {
        var m = Read(path, out string leave);
        if (m == null) throw new NotSupportedException(leave);
        return m;
    }

    /// <summary>True for a reason this loader made for an .fbx the FBX reader leaves by name - an EXPECTED Blender fallback, not
    /// C# coverage lost (BlenderVehicleRigInProcess.ExpectedFallback). This also includes the named direct-FBX vehicle convention limit.</summary>
    public static bool IsNamedFbxLeave(string reason) => reason != null && (reason.StartsWith(FbxLeavePrefix, StringComparison.Ordinal) || reason.StartsWith(FbxVehicleLeavePrefix, StringComparison.Ordinal) || reason.StartsWith(FbxRigLeavePrefix, StringComparison.Ordinal));
}
