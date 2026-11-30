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

    // the last read of each .fbx: the line of a texture search that was stopped (null: none), for the caller about to hand the file to
    // Blender - whose importer has no budget and searches the whole directory tree for every such texture
    static readonly Dictionary<string, string> searchCut = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Non-null when the read of this .fbx stops a texture search at its budget: what Blender's importer would
    /// search without end (FbxImport.Scene.SearchCutLine). The last read's answer; a file this session has not read is
    /// read now. Null for another kind of file, and for an .fbx the reader cannot read (Blender's to judge).</summary>
    public static string SearchCutOf(string path)
    {
        if (!IsFbx(path)) return null;
        string key; try { key = Path.GetFullPath(path.Trim()); } catch (Exception e) when (e is ArgumentException || e is NotSupportedException || e is PathTooLongException) { return null; }
        lock (searchCut) if (searchCut.TryGetValue(key, out string known)) return known;
        try { Read(key, out _, out _); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException || e is NotSupportedException) { return null; }
        lock (searchCut) return searchCut.TryGetValue(key, out string line) ? line : null;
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
        var scene = FbxImport.Read(path);
        string cut = scene.SearchCutLine();
        lock (searchCut) searchCut[Path.GetFullPath(path.Trim())] = cut;   // null: read, and no search was stopped
        if (cut != null) Notice?.Invoke(Path.GetFileName(path) + ": " + cut);
        var m = FbxModel.Build(scene, out string why, out composedImages);
        if (m == null) { leave = FbxLeavePrefix + why; return null; }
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
