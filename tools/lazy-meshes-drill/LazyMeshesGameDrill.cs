using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using HumankindAssetFramework;

// [Buffers] LoadOnFirstUse (Patches/LazyMeshes.cs) inside the installed game's own code, without launching the game:
// AnimationManager.RegisterMeshCollection, FxLoad and FxUnload, Skeleton.Load/LoadIFN, FxComponentMeshContentManager.
// GetMeshIndex and ContentLayer.Apply and Unload, on objects built without their constructors.
//
// NOT the game's code here: the layer already knows every mesh by its Guid (its lookup table is filled by hand), so a
// load answers with that number and nothing is encoded; the layer's three buffers are empty, so Apply sends nothing. What a
// first use costs, and the picture, are the game's to show.
//
//   <exe> <Humankind_Data/Managed> <a scratch folder>
static class LazyMeshesGameDrill
{
    const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static string Managed;
    static int checks, fails, nextId = 1000;
    static readonly List<string> log = new List<string>();
    static void Check(string what, bool ok, string detail = "")
    {
        checks++;
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + (detail != "" ? "   [" + detail + "]" : ""));
        if (!ok) fails++;
    }

    static FieldInfo Field(Type t, string name)
    {
        for (var c = t; c != null; c = c.BaseType) { var f = c.GetField(name, ALL | BindingFlags.DeclaredOnly); if (f != null) return f; }
        throw new InvalidOperationException(t.Name + "." + name + " not found");
    }
    static object Get(object o, string name) => Field(o.GetType(), name).GetValue(o);
    static void Set(object o, string name, object v) => Field(o.GetType(), name).SetValue(o, v);
    static object Call(object o, string name, params object[] args)
    {
        for (var c = o.GetType(); c != null; c = c.BaseType)
        {
            var m = c.GetMethods(ALL | BindingFlags.DeclaredOnly).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == args.Length);
            if (m != null) return m.Invoke(o, args);
        }
        throw new InvalidOperationException(o.GetType().Name + "." + name + " not found");
    }
    // Without its native half a Unity object is "== null" to Unity, so each gets a pointer of its own; nothing here follows it.
    static object Alive(Type t)
    {
        var o = FormatterServices.GetUninitializedObject(t);
        Set(o, "m_CachedPtr", new IntPtr(nextId++));
        return o;
    }

    static Type tSkeleton, tCollection, tManager, tInfo, tGuid, tContent;
    static object layer, mcm;
    static IDictionary known;   // the layer's own table: mesh Guid -> mesh number

    static object MakeGuid(int n) => Activator.CreateInstance(tGuid, n, 2, 3, 4);
    static object Collection(Type t, params int[] meshes)
    {
        var s = Alive(t);
        var infos = Array.CreateInstance(tInfo, meshes.Length);
        for (int i = 0; i < meshes.Length; i++)
        {
            var guid = MakeGuid(meshes[i]);
            known[guid] = meshes[i];
            object content = Activator.CreateInstance(tContent), info = Activator.CreateInstance(tInfo);
            Set(content, "Guid", guid); Set(info, "MeshName", "mesh" + meshes[i]); Set(info, "FxMeshContent", content);
            infos.SetValue(info, i);
        }
        Set(s, "skinnedMeshInfos", infos);
        if (t == tSkeleton) Set(s, "SkeletonId", -1);
        return s;
    }
    static object Manager(bool fxLoaded)
    {
        var m = Alive(tManager);
        Set(m, "skeletons", Activator.CreateInstance(Field(tManager, "skeletons").FieldType));
        Set(m, "meshCollections", Activator.CreateInstance(Field(tManager, "meshCollections").FieldType));
        Set(m, "fxMeshLayerIndex", 2);
        Set(m, "fxComponentMeshContentManager", mcm);
        Set(m, "fxLoadingStatus", Status(fxLoaded ? "Loaded" : "NotLoaded"));
        return m;
    }
    static object Status(string name) => Enum.Parse(Field(tManager, "fxLoadingStatus").FieldType, name);
    static void Register(object manager, object collection) => Call(manager, "RegisterMeshCollection", collection);
    // the two lines of UniversalInject.EnsureRegistered around its RegisterMeshCollection call
    static void RegisterOurs(object manager, object skeleton, bool on)
    {
        Set(skeleton, "loadingStatus", Status("NotLoaded")); Set(skeleton, "SkeletonId", -1);
        LazyMeshes.Registering(skeleton, on);
        Register(manager, skeleton);
    }
    static string State(object s)
    {
        string numbers = string.Join(",", ((Array)Get(s, "skinnedMeshInfos")).Cast<object>().Select(i => Get(i, "MeshIndex").ToString()));
        return (s.GetType() == tSkeleton ? "id " + Get(s, "SkeletonId") + " " : "") + "meshes " + numbers;
    }
    static void Is(string what, object s, string expected) { string got = State(s); Check(what, got == expected, got); }

    static object NewLayer(string name, FieldInfo tableField)
    {
        var l = FormatterServices.GetUninitializedObject(GameBinding.ContentLayer);
        tableField.SetValue(l, Activator.CreateInstance(tableField.FieldType));
        Set(l, "name", name);
        return l;
    }

    static int Main(string[] args)
    {
        if (args.Length < 2 || !Directory.Exists(args[0])) { Console.WriteLine("usage: <Humankind_Data/Managed> <scratch folder>"); return 2; }
        Managed = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var f = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        try { return Run(); }
        catch (Exception ex) { Console.WriteLine("EXCEPTION " + ex); Console.WriteLine("DRILL FAIL"); return 1; }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run()
    {
        bool mono = Type.GetType("Mono.Runtime") != null;
        Console.WriteLine("runtime: " + (mono ? "Mono" : ".NET Framework") + (IntPtr.Size == 8 ? " 64-bit" : " 32-bit"));
        if (!mono) { Console.WriteLine("DRILL FAIL (Mono only: the runtime of the game)"); return 1; }
        foreach (var dll in new[] { "Assembly-CSharp", "Amplitude.Mercury.Firstpass", "Amplitude.Graphics", "Amplitude.Mercury.Animation" })
            if (File.Exists(Path.Combine(Managed, dll + ".dll"))) Assembly.LoadFrom(Path.Combine(Managed, dll + ".dll"));
        var logSource = new BepInEx.Logging.ManualLogSource("drill");
        logSource.LogEvent += (s, e) => { log.Add(e.Level + ": " + e.Data); Console.WriteLine("      log " + e.Level + ": " + e.Data); };
        Plugin.Log = logSource;

        tSkeleton = GameBinding.SkeletonAsset; tCollection = tSkeleton.BaseType; tManager = GameBinding.AnimationManager;
        tInfo = GameBinding.SkinnedMeshInfo; tContent = Field(tInfo, "FxMeshContent").FieldType; tGuid = Field(tContent, "Guid").FieldType;
        layer = FormatterServices.GetUninitializedObject(GameBinding.ContentLayer);
        var tableField = Field(GameBinding.ContentLayer, "hxFxMeshToMeshStructIndex");
        known = (IDictionary)Activator.CreateInstance(tableField.FieldType); tableField.SetValue(layer, known);
        Set(layer, "name", BufferRules.PawnLayer); Set(layer, "hxFxOneMeshComputeBuffer", FormatterServices.GetUninitializedObject(Field(GameBinding.ContentLayer, "hxFxOneMeshComputeBuffer").FieldType));
        mcm = Alive(Field(tManager, "fxComponentMeshContentManager").FieldType);
        var layers = Array.CreateInstance(GameBinding.ContentLayer, 3); layers.SetValue(layer, 2); Set(mcm, "layers", layers);

        Console.WriteLine("--- CONTROL: the game's own code, no hook ---");
        var m0 = Manager(true);
        var plain = Collection(tSkeleton, 11, 12);
        LazyMeshes.Registering(plain, true);
        Register(m0, plain);
        Is("registering a skeleton stores its meshes at once, held or not", plain, "id 0 meshes 11,12");
        Call(m0, "FxUnload");
        Is("the game's unload takes the number back and LEAVES the mesh numbers (why a held skeleton's are cleared)", plain, "id -1 meshes 11,12");
        LazyMeshes.Release(plain);

        Console.WriteLine("--- the hooks, applied as the plugin applies them ---");
        var h = new Harmony("drill");
        foreach (var hook in new[] { typeof(Hk_LazyMeshes), typeof(Hk_LazyMeshUpload), typeof(Hk_LazyMeshLayerGone) })
        {
            var applied = h.CreateClassProcessor(hook).Patch();
            Check(hook.Name + " patched exactly one method", applied != null && applied.Count == 1);
        }

        var m = Manager(true);
        var vanilla = Collection(tSkeleton, 21); var prop = Collection(tCollection, 22);
        var ours = Collection(tSkeleton, 31, 32); var second = Collection(tSkeleton, 41); var off = Collection(tSkeleton, 51);
        Register(m, vanilla); RegisterOurs(m, ours, true); RegisterOurs(m, second, true); RegisterOurs(m, off, false); Register(m, prop);
        Is("a skeleton of the game itself: stored as always", vanilla, "id 0 meshes 21");
        Is("a prop's mesh collection: stored as always", prop, "meshes 22");
        Is("ours with the setting on: its place in the skeleton list, and no mesh", ours, "id 1 meshes 0,0");
        Is("the next one too", second, "id 2 meshes 0");
        Is("ours with the setting off: stored as always", off, "id 3 meshes 51");
        var list = (IList)Get(m, "skeletons");
        Check("the numbers are the skeletons' places in the list the bones are built from",
              new[] { vanilla, ours, second, off }.Select((s, i) => ReferenceEquals(list[i], s)).All(x => x) && list.Count == 4);
        Check("the game's own question for a mesh of a held skeleton: 0, which it draws as nothing", (uint)Call(ours, "GetFxMeshIndex", "mesh31") == 0u);

        Console.WriteLine("--- the unit appears: UniversalInject.EnsureUploaded ---");
        log.Clear();
        var entry = new ModelEntry { resourceName = "Ours", skeleton = ours };
        UniversalInject.EnsureUploaded(entry, m);
        Is("both meshes are stored, the skeleton keeps its number", ours, "id 1 meshes 31,32");
        Is("the other model still waits", second, "id 2 meshes 0");
        Check("    said once, with the count that still waits", log.Count == 1 && log[0].Contains("'Ours' loaded on first use: 2 mesh(es)") && log[0].Contains("; 1 model(s) still waiting"), string.Join(" || ", log));
        Set(layer, "dirty", true); log.Clear();
        Call(layer, "ApplyIFN", false);
        Check("    the layer's upload that follows is timed and said", log.Count == 1 && log[0].Contains("sent to the GPU again for 1 model(s)"), string.Join(" || ", log));
        Set(layer, "dirty", true); log.Clear();
        Call(layer, "ApplyIFN", false);
        Check("    the next upload is not", log.Count == 0 && !(bool)Get(layer, "dirty"), string.Join(" || ", log));
        UniversalInject.EnsureUploaded(entry, m);
        Check("    the unit's next load does nothing", log.Count == 0 && State(ours) == "id 1 meshes 31,32", State(ours));

        Console.WriteLine("--- the pawn manager goes and comes back on the SAME layer: FxUnload, FxLoad, then our registration again ---");
        Call(m, "FxUnload");
        Set(m, "fxComponentMeshContentManager", mcm);
        Call(m, "FxLoad");
        Is("the model that was seen is stored again", ours, "id 1 meshes 31,32");
        Is("the one that was not still waits, under its own number", second, "id 2 meshes 0");
        Is("the game's own skeleton is stored again", vanilla, "id 0 meshes 21");
        RegisterOurs(m, ours, true); RegisterOurs(m, second, true);
        Is("registered again: the seen one stored, with its new number", ours, "id 4 meshes 31,32");
        Is("    the other waits, with its new number", second, "id 5 meshes 0");

        RegisterOurs(m, off, true);
        Is("a model stored in the first game, held from now on: its old mesh numbers are cleared", off, "id 6 meshes 0");

        Console.WriteLine("--- registered before the game's effects are ready (the first start) ---");
        var early = Manager(false); var e1 = Collection(tSkeleton, 61); var e2 = Collection(tSkeleton, 62);
        RegisterOurs(early, e1, true); RegisterOurs(early, e2, true);
        LazyMeshes.Release(e1);   // its unit came first
        Call(early, "FxLoad");
        Is("the model whose unit came before the effects: stored by the game's own pass", e1, "id 0 meshes 61");
        Is("the other waits", e2, "id 1 meshes 0");

        Console.WriteLine("--- a skeleton the hook cannot clear ---");
        var broken = Collection(tSkeleton, 71); Set(broken, "skinnedMeshInfos", null);
        RegisterOurs(m, broken, true);
        Check("the game loads it: numbered by the game's own code", (int)Get(broken, "SkeletonId") == 7, Get(broken, "SkeletonId").ToString());

        Console.WriteLine("--- the game is left and another one starts: FxUnload, the layer's own Unload, a new layer, FxLoad ---");
        var next = Manager(true); var seen = Collection(tSkeleton, 81, 82); var unseen = Collection(tSkeleton, 91); var own = Collection(tSkeleton, 95);
        Register(next, own); RegisterOurs(next, seen, true); RegisterOurs(next, unseen, true);
        var seenEntry = new ModelEntry { resourceName = "Seen", skeleton = seen };
        UniversalInject.EnsureUploaded(seenEntry, next);
        Is("the first game: the model whose unit appeared is stored", seen, "id 1 meshes 81,82");
        var other = NewLayer("Visual", tableField); Call(other, "Unload");
        Check("another layer's end changes nothing", !LazyMeshes.IsHeld(seen));
        Call(next, "FxUnload");
        var copy = new Hashtable(known); log.Clear();
        Call(layer, "Unload");
        Check("the pawn layer's end: the game's own table is gone, and the log says that the stored models wait again",
              tableField.GetValue(layer) == null && log.Count == 1 && log[0].Contains("stored model(s) wait for their unit again"), string.Join(" || ", log));
        layer = NewLayer(BufferRules.PawnLayer, tableField); known = (IDictionary)tableField.GetValue(layer);
        foreach (DictionaryEntry k in copy) known[k.Key] = k.Value;
        layers.SetValue(layer, 2);
        Set(next, "fxComponentMeshContentManager", mcm);
        Call(next, "FxLoad");
        Is("the next game: the model seen in the first one waits, its old mesh numbers cleared", seen, "id 1 meshes 0,0");
        Is("    the other one still does", unseen, "id 2 meshes 0");
        Is("    the game's own skeleton is stored", own, "id 0 meshes 95");
        log.Clear();
        UniversalInject.EnsureUploaded(seenEntry, next);
        Is("its unit appears in this game too: stored, a first use again", seen, "id 1 meshes 81,82");
        Check("    and said so", log.Count == 1 && log[0].Contains("'Seen' loaded on first use: 2 mesh(es)"), string.Join(" || ", log));

        RegisterOurs(next, seen, false);   // the setting off
        UniversalInject.EnsureUploaded(seenEntry, next);
        Call(next, "FxUnload"); copy = new Hashtable(known); log.Clear();
        Call(layer, "Unload");
        layer = NewLayer(BufferRules.PawnLayer, tableField); known = (IDictionary)tableField.GetValue(layer);
        foreach (DictionaryEntry k in copy) known[k.Key] = k.Value;
        layers.SetValue(layer, 2); Set(next, "fxComponentMeshContentManager", mcm);
        Call(next, "FxLoad");
        Is("with the setting off the next game stores it at start, as always", seen, "id 1 meshes 81,82");   // in the list twice by now; the game numbers it at the first place
        Check("    and nothing is said", log.Count == 0, string.Join(" || ", log));

        Console.WriteLine($"{checks} checks, {fails} failed");
        Console.WriteLine(fails == 0 ? "DRILL PASS" : "DRILL FAIL");
        return fails == 0 ? 0 : 1;
    }
}
