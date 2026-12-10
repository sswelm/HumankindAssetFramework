using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Serialization;
using HarmonyLib;
using HumankindAssetFramework;
using C = HumankindAssetFramework.YieldClusterRules;

// Small amounts as icons, against the installed game's own assemblies, without launching the game.
//
//   A. The hook. Tiles packed by the game's own FxComponentFIMS.EncodeTileValue go through the game's
//      SetTileEncodedContent with Hk_YieldClusterRecode applied as Plugin.cs applies it. What reaches the buffer is
//      read back the way the kernel reads it and compared with expectations written here from the amounts.
//      NOT the game's code: ReadWriteBuffer1D.SetData, which ends in a GPU call, is replaced by a stub that keeps
//      the array it was given.
//   B. Our cell table. YieldIconClusters.FillAtlas fills an object of the game's atlas type, and the game's own
//      FxComponentTextureAtlasManager.AddMapping and GetAssetIndex consume it: each cell must come back with a place
//      of its own that holds its rectangle. The manager is built without its constructor, with the three fields
//      those two methods read.
//   C. The shapes the game side relies on and nothing else checks: the buffer's constructor, the sizes, the types.
//   D. What painting our sheet costs, at the default settings and at the sliders' ends.
//
// What this cannot run: the copy of the layer, its registration in the renderer, the swap of the type table and
// the materials. Those need the running game.
static class YieldClusterGameDrill
{
    const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static string Managed;
    static int fails, checks;
    static void Check(string what, bool ok, string detail = "")
    {
        checks++;
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + (detail != "" ? "   [" + detail + "]" : ""));
        if (!ok) fails++;
    }

    static Array captured;                 // what the stubbed SetData was handed
    static bool SetDataStub(object[] __args) { captured = (Array)__args[0]; return false; }

    static int Main(string[] args)
    {
        if (args.Length < 1 || !Directory.Exists(args[0])) { Console.WriteLine("usage: <Humankind_Data/Managed> [<game sheet .png> <its atlas .json> <out .png>]"); return 2; }
        Managed = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var f = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        int rc = Run(args);
        Console.WriteLine(fails == 0 && rc == 0 ? "DRILL PASS" : "DRILL FAIL");
        return fails == 0 ? rc : 1;
    }

    static T Field<T>(Type t, string name, object o) => (T)AccessTools.Field(t, name).GetValue(o);
    static void Set(Type t, string name, object o, object v) => AccessTools.Field(t, name).SetValue(o, v);

    // The game's packing order (PresentationFimsController.SetEncodedFims): Food, Industry, Money, Science,
    // PublicOrder, Faith, Influence, with the type indices 0, 1, 2, 3, 5, 6, 4.
    static readonly int[] SlotType = { 0, 1, 2, 3, 5, 6, 4 };

    // The kernel's reading of a tile (CSAddFIMSParticle): amount = 10 bits at 16 or 0, minus 100; type = 6 bits above it.
    static (int type, int amount) Slot(int[] words, int tile, int slot)
    {
        uint w = (uint)words[tile * 4 + slot / 2];
        int shift = slot % 2 == 0 ? 16 : 0;
        return ((int)((w >> (shift + 10)) & 0x3F), (int)((w >> shift) & 0x3FF) - 100);
    }

    static int[] Words(Array tiles)
    {
        var words = new int[tiles.Length * 4];
        var pin = GCHandle.Alloc(tiles, GCHandleType.Pinned);
        try { Marshal.Copy(pin.AddrOfPinnedObject(), words, 0, words.Length); } finally { pin.Free(); }
        return words;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string[] args)
    {
        Console.WriteLine("runtime: " + (Type.GetType("Mono.Runtime") != null ? "Mono" : ".NET Framework") + (IntPtr.Size == 8 ? " 64-bit" : " 32-bit"));
        var terrain = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Terrain.dll"));
        Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Graphics.dll"));
        Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));
        // GameBinding looks a type up among the assemblies that are loaded: the renderer's type is derived from the
        // animation manager's, which nothing above pulls in on Mono
        Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Animation.dll"));
        var log = new BepInEx.Logging.ManualLogSource("drill");
        log.LogEvent += (s, e) => Console.WriteLine("      log " + e.Level + ": " + e.Data);
        Plugin.Log = log;

        var tFims = terrain.GetType("Amplitude.Mercury.Terrain.Fx.FxComponentFIMS", true);
        Check("the plugin binds the same renderer type", GameBinding.FxComponentFIMS == tFims);
        var K = typeof(YieldIconClusters);
        Check("the plugin's reflection binds", (bool)K.GetMethod("Bind", ALL).Invoke(null, null));

        HookStage(tFims, K);
        LifecycleStage(tFims, K);
        AtlasStage(K);
        ShapeStage(tFims, K);
        PaintStage();
        if (args.Length >= 4) SheetStage(args[1], args[2], args[3]);
        Console.WriteLine(checks + " checks, " + fails + " failed");
        return 0;
    }

    // ---- A. the hook ----

    static void HookStage(Type tFims, Type K)
    {
        Console.WriteLine("--- A. the hook on the game's SetTileEncodedContent ---");
        var encode = tFims.GetMethod("EncodeTileValue", ALL);
        var setContent = tFims.GetMethod("SetTileEncodedContent", ALL);
        var tContent = setContent.GetParameters()[0].ParameterType.GetElementType();
        var contentField = AccessTools.Field(tFims, "contentBuffer");
        var tableField = AccessTools.Field(tFims, "fimsiEvolverMaterialInfoBuffer");
        Check("a packed tile is 16 bytes", Marshal.SizeOf(tContent) == 16, Marshal.SizeOf(tContent).ToString());

        object fims = FormatterServices.GetUninitializedObject(tFims);
        // A Unity object built this way has no native half, and Unity's own "== null" then calls it null: the
        // game's CopyToEncodedFims (below) would return at its first line. A non-zero native pointer is all that
        // test reads; nothing here dereferences it.
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(fims, new IntPtr(1));
        contentField.SetValue(fims, FormatterServices.GetUninitializedObject(contentField.FieldType));
        object table = FormatterServices.GetUninitializedObject(tableField.FieldType);
        tableField.SetValue(fims, table);

        // every yield at every amount from -3 to 12, four large ones, then tiles of mixed amounts
        const int Base = 14;
        var rng = new Random(20261210);
        var amounts = new List<int[]>();
        for (int a = -3; a <= 12; a++) amounts.Add(Enumerable.Repeat(a, 7).ToArray());
        foreach (int a in new[] { 40, 899, 900, 923 }) amounts.Add(Enumerable.Repeat(a, 7).ToArray());   // 900 is the shader's mark; 923 is the field's end
        for (int i = 0; i < 400; i++) amounts.Add(Enumerable.Range(0, 7).Select(_ => rng.Next(4) == 0 ? 0 : rng.Next(-2, 11)).ToArray());
        int n = amounts.Count;
        var tiles = Array.CreateInstance(tContent, n);
        for (int t = 0; t < n; t++)
        {
            var a = amounts[t];
            var packArgs = new object[15];
            for (int s = 0; s < 7; s++) { packArgs[s * 2] = SlotType[s]; packArgs[s * 2 + 1] = a[s]; }
            packArgs[14] = (uint)(t & 0xFF);
            tiles.SetValue(encode.Invoke(fims, packArgs), t);
        }
        var original = Words(tiles);
        // the game's packing is what this drill takes it for
        bool packed = true;
        for (int t = 0; t < n && packed; t++)
            for (int s = 0; s < 7; s++) packed &= Slot(original, t, s) == (SlotType[s], amounts[t][s]);
        Check("the game's EncodeTileValue packs type and amount where the kernel reads them (" + n + " tiles)", packed);

        var h = new Harmony("drill");
        var setData = contentField.FieldType.GetMethod("SetData", new[] { tiles.GetType() });
        h.Patch(setData, prefix: new HarmonyMethod(typeof(YieldClusterGameDrill).GetMethod(nameof(SetDataStub), ALL)));

        // control: the game's method without our hook hands the buffer the game's own array
        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        Check("control, no hook: the buffer gets the game's own array", ReferenceEquals(captured, tiles));

        var applied = h.CreateClassProcessor(typeof(Hk_YieldClusterRecode)).Patch();
        Check("the hook class patches one method, as Plugin.cs applies it", applied != null && applied.Count == 1);

        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        Check("hooked, clusters off: the buffer gets the game's own array", ReferenceEquals(captured, tiles));

        // clusters on, as YieldIconClusters.Step leaves its state once the layer and the table are in place
        Set(K, "fims", null, fims); Set(K, "ourBuffer", null, table); Set(K, "baseTypes", null, Base); Set(K, "pushedMax", null, 5);
        YieldIconClusters.Active = true;
        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        Check("hooked, clusters on: the buffer gets another array of the game's own element type",
              captured != null && !ReferenceEquals(captured, tiles) && captured.GetType() == tiles.GetType() && captured.Length == n);
        Check("the game's own array is not written", Words(tiles).SequenceEqual(original));
        var got = captured != null ? Words(captured) : new int[n * 4];
        int wrong = 0, clusters = 0; string first = "";
        for (int t = 0; t < n; t++)
        {
            for (int s = 0; s < 7; s++)
            {
                int amount = amounts[t][s], type = SlotType[s];
                var expect = amount >= 1 && amount <= 5 ? (Base + type * 5 + amount - 1, 900) : (type, amount);
                if (amount >= 1 && amount <= 5) clusters++;
                if (Slot(got, t, s) != expect) { wrong++; if (first == "") first = $"tile {t} slot {s} amount {amount}: got {Slot(got, t, s)}, expected {expect}"; }
            }
            if (((uint)got[t * 4 + 3] & 0xFFFF) != (uint)(t & 0xFF)) { wrong++; if (first == "") first = $"tile {t}: flags {(uint)got[t * 4 + 3] & 0xFFFF}"; }
        }
        Check($"every slot of {n} tiles reads as expected: {clusters} small amounts are cluster types carrying the mark 900, the rest and the flags are the game's", wrong == 0, first);
        Check("the count the dialog shows is the number recoded", Field<int>(K, "lastChanged", null) == clusters, Field<int>(K, "lastChanged", null) + " vs " + clusters);
        Check("the hook itself records that the renderer holds recoded tiles", Field<bool>(K, "recodedOnGpu", null));

        // THE GAME'S OWN CALLER. Everything above reaches SetTileEncodedContent through reflection; the game does
        // not. PresentationFimsController.CopyToEncodedFims ends in a plain compiled call of that 13-byte method,
        // which a JIT could inline past the hook. The controller is built without its constructor, with the two
        // fields that call reads; its status is "nothing shown", so the method does nothing but that call.
        var tCtrl = GameBinding.PresentationFimsController;
        object ctrl = FormatterServices.GetUninitializedObject(tCtrl);
        Set(tCtrl, "fimsRenderer", ctrl, fims);
        Set(tCtrl, "encodedRenderFims", ctrl, tiles);
        var copyToEncoded = AccessTools.Method(tCtrl, "CopyToEncodedFims");
        // control first: with the renderer taken away the game's method returns at its first line and sends nothing,
        // so a "sent" below is that method's own last line and not something this drill did
        Set(tCtrl, "fimsRenderer", ctrl, null);
        captured = null;
        copyToEncoded.Invoke(ctrl, null);
        Check("control: the game's CopyToEncodedFims without a renderer sends nothing", captured == null);
        Set(tCtrl, "fimsRenderer", ctrl, fims);
        captured = null;
        copyToEncoded.Invoke(ctrl, null);
        var direct = captured != null ? Words(captured) : new int[0];
        Check("the game's own CopyToEncodedFims, calling directly, reaches the hook: the buffer gets the recoded tiles",
              captured != null && !ReferenceEquals(captured, tiles) && direct.SequenceEqual(got));
        YieldIconClusters.Active = false;
        captured = null;
        copyToEncoded.Invoke(ctrl, null);
        Check("and with clusters off the same call hands over the game's own array, and the hook records it", ReferenceEquals(captured, tiles) && !Field<bool>(K, "recodedOnGpu", null));
        YieldIconClusters.Active = true;

        // a limit of 2
        Set(K, "pushedMax", null, 2);
        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        got = Words(captured);
        wrong = 0;
        for (int t = 0; t < n; t++)
            for (int s = 0; s < 7; s++)
            {
                int amount = amounts[t][s], type = SlotType[s];
                var expect = amount >= 1 && amount <= 2 ? (Base + type * 5 + amount - 1, 900) : (type, amount);
                if (Slot(got, t, s) != expect) wrong++;
            }
        Check("with a limit of 2 only amounts 1 and 2 are recoded", wrong == 0, wrong + " slots");
        Set(K, "pushedMax", null, 5);

        // HAF's shader draws our layer (level 3): a cluster carries the mark 900, and a larger amount goes to its
        // yield's large icon, type Base + 35 + yield, with its amount kept for the shader to write
        Set(K, "pushedNumbers", null, true);
        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        got = Words(captured);
        wrong = 0; first = ""; int larger = 0, small = 0;
        for (int t = 0; t < n; t++)
        {
            for (int s = 0; s < 7; s++)
            {
                int amount = amounts[t][s], type = SlotType[s];
                var expect = amount >= 1 && amount <= 5 ? (Base + type * 5 + amount - 1, 900) : amount > 5 && amount < 900 ? (Base + 35 + type, amount) : (type, amount);
                if (amount >= 1 && amount <= 5) small++; else if (amount > 5 && amount < 900) larger++;
                if (Slot(got, t, s) != expect) { wrong++; if (first == "") first = $"tile {t} slot {s} amount {amount}: got {Slot(got, t, s)}, expected {expect}"; }
            }
            if (((uint)got[t * 4 + 3] & 0xFFFF) != (uint)(t & 0xFF)) { wrong++; if (first == "") first = $"tile {t}: flags {(uint)got[t * 4 + 3] & 0xFFFF}"; }
        }
        Check($"for HAF's shader: {small} small amounts are cluster types at the mark 900, {larger} larger ones their yield's large icon with the amount kept, the rest and the flags the game's", wrong == 0 && larger > 0 && small > 0, first);
        Check("and the count the dialog shows is both kinds", Field<int>(K, "lastChanged", null) == small + larger, Field<int>(K, "lastChanged", null) + " vs " + (small + larger));
        Check("the game's own array is still not written", Words(tiles).SequenceEqual(original));
        Set(K, "pushedNumbers", null, false);

        // another renderer object: not ours to touch
        object other = FormatterServices.GetUninitializedObject(tFims);
        contentField.SetValue(other, FormatterServices.GetUninitializedObject(contentField.FieldType));
        captured = null;
        setContent.Invoke(other, new object[] { tiles });
        Check("another renderer object: its array passes untouched", ReferenceEquals(captured, tiles) && YieldIconClusters.Active);

        // the game made its type table anew: our types have no rows in it
        tableField.SetValue(fims, FormatterServices.GetUninitializedObject(tableField.FieldType));
        captured = null;
        setContent.Invoke(fims, new object[] { tiles });
        Check("the game's table replaced: the array passes untouched and the recode switches itself off", ReferenceEquals(captured, tiles) && !YieldIconClusters.Active);
        tableField.SetValue(fims, table);

        // the hook's own failure: no buffer to send to. The game's call must go on (and fail as the game's own
        // would), the recode must be off and say why.
        YieldIconClusters.Active = true;
        var buffer = contentField.GetValue(fims);
        contentField.SetValue(fims, null);
        string thrown = "nothing";
        try { setContent.Invoke(fims, new object[] { tiles }); }
        catch (TargetInvocationException e) { thrown = e.InnerException.GetType().Name; }
        Check("a failure inside the hook does not reach the game: the game's own call goes on (its own NullReferenceException here), the recode is off and says so",
              thrown == "NullReferenceException" && !YieldIconClusters.Active && Field<string>(K, "failed", null) != null, thrown);
        contentField.SetValue(fims, buffer);
        Set(K, "failed", null, null);

        // a map of 150 x 88 tiles, the game's largest: what one call costs
        int big = 150 * 88;
        var map = Array.CreateInstance(tContent, big);
        for (int t = 0; t < big; t++) map.SetValue(tiles.GetValue(t % n), t);
        YieldIconClusters.Active = true;
        setContent.Invoke(fims, new object[] { map });   // sizes the scratch arrays
        var watch = Stopwatch.StartNew();
        const int Rounds = 50;
        for (int i = 0; i < Rounds; i++) setContent.Invoke(fims, new object[] { map });
        double ms = watch.Elapsed.TotalMilliseconds / Rounds;
        Console.WriteLine($"      {big} tiles: {ms:0.000} ms a call (copy out, recode, copy in, {Rounds} calls)");
        Check("one call on the largest map costs under 5 ms", ms < 5.0, ms.ToString("0.000") + " ms");
        YieldIconClusters.Active = false;
        Set(K, "fims", null, null); Set(K, "ourBuffer", null, null);
    }

    static int iconAttempts;
    static bool SkipIcons(ref bool __result) { iconAttempts++; __result = false; return false; }

    // Exercise the guard Step calls before repainting or swapping, with the real upload hook.
    static void ShaderTransitionStage(Type tFims, Type k, object fims, object ctrl, Array tiles)
    {
        var prepare = AccessTools.Method(k, "PrepareShaderChange");
        var s = YieldIconStyle.Live.Clusters;
        bool enabled = s.Enabled, shader = s.Shader;
        var content = AccessTools.Field(tFims, "contentBuffer");
        object buffer = content.GetValue(fims);
        var numberedTiles = (Array)tiles.Clone();
        numberedTiles.SetValue(AccessTools.Method(tFims, "EncodeTileValue").Invoke(fims,
            new object[] { 0, 3, 1, 12, 2, 0, 3, 0, 5, 0, 6, 0, 4, 0, 0u }), 0);
        try
        {
            s.Enabled = true; s.Shader = false;
            Set(k, "failed", null, null);
            foreach (bool missingTiles in new[] { true, false })
            {
                Set(ctrl.GetType(), "encodedRenderFims", ctrl, missingTiles ? null : numberedTiles);
                content.SetValue(fims, missingTiles ? buffer : null);
                YieldIconClusters.Active = true;
                Set(k, "pushedNumbers", null, true); Set(k, "recodedOnGpu", null, true);
                captured = null;
                bool ready = (bool)prepare.Invoke(null, new object[] { s });
                Check("shader downgrade waits before repainting or swapping when " + (missingTiles ? "the controller's tiles" : "the upload buffer") + " are absent",
                    !ready && captured == null && Field<bool>(k, "pushedNumbers", null) && Field<bool>(k, "recodedOnGpu", null));
            }
            Set(ctrl.GetType(), "encodedRenderFims", ctrl, numberedTiles);
            content.SetValue(fims, buffer);
            captured = null;
            bool recovered = (bool)prepare.Invoke(null, new object[] { s });
            Check("once upload is available the shader's larger amounts are removed before any sheet change",
                recovered && captured != null && !Field<bool>(k, "pushedNumbers", null) && Field<bool>(k, "recodedOnGpu", null)
                && Slot(Words(captured), 0, 0) == (C.ClusterType(14, 0, 3), C.Mark) && Slot(Words(captured), 0, 1) == (1, 12));
            YieldIconClusters.Active = false;
            Set(k, "pushedNumbers", null, true); Set(k, "recodedOnGpu", null, true);
            captured = null;
            recovered = (bool)prepare.Invoke(null, new object[] { s });
            Check("a stopped recode also replaces the old shader upload before permitting a sheet or material change",
                recovered && ReferenceEquals(captured, numberedTiles) && !Field<bool>(k, "recodedOnGpu", null));
        }
        finally
        {
            s.Enabled = enabled; s.Shader = shader;
            content.SetValue(fims, buffer);
            Set(ctrl.GetType(), "encodedRenderFims", ctrl, tiles);
        }
    }

    // The lifecycle guards can run without GPU resources too: real controller/renderer fields and the same
    // SetData stub as HookStage. Only icon loading is skipped so a recovered session stops before native APIs.
    static void LifecycleStage(Type tFims, Type K)
    {
        Console.WriteLine("--- lifecycle: missing dependencies and a new session after a failure ---");
        object fims = FormatterServices.GetUninitializedObject(tFims);
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(fims, new IntPtr(1));
        var contentField = AccessTools.Field(tFims, "contentBuffer");
        contentField.SetValue(fims, FormatterServices.GetUninitializedObject(contentField.FieldType));
        var tableField = AccessTools.Field(tFims, "fimsiEvolverMaterialInfoBuffer");
        object table = FormatterServices.GetUninitializedObject(tableField.FieldType);
        tableField.SetValue(fims, table);
        var tContent = AccessTools.Method(tFims, "SetTileEncodedContent").GetParameters()[0].ParameterType.GetElementType();
        var tiles = Array.CreateInstance(tContent, 1);
        tiles.SetValue(AccessTools.Method(tFims, "EncodeTileValue").Invoke(fims,
            new object[] { 0, 3, 1, 0, 2, 0, 3, 0, 5, 0, 6, 0, 4, 0, 0u }), 0);
        object ctrl = FormatterServices.GetUninitializedObject(GameBinding.PresentationFimsController);
        Set(ctrl.GetType(), "fimsRenderer", ctrl, fims);
        Set(ctrl.GetType(), "encodedRenderFims", ctrl, tiles);
        Set(K, "fims", null, fims); Set(K, "controller", null, ctrl); Set(K, "ourBuffer", null, table);
        Set(K, "baseTypes", null, 14); Set(K, "pushedMax", null, 5);
        var root = AccessTools.Field(GameBinding.PresentationRoot, "PresentationFimsController");
        object previousRoot = root.GetValue(null);
        root.SetValue(null, ctrl);
        foreach (string missing in new[] { "textureAtlasManager", "fxComponentRenderer" })
        {
            foreach (string name in new[] { "textureAtlasManager", "fxComponentRenderer" })
            {
                var field = AccessTools.Field(tFims, name);
                field.SetValue(fims, name == missing ? null : FormatterServices.GetUninitializedObject(field.FieldType));
            }
            YieldIconClusters.Active = true;
            AccessTools.Method(tFims, "SetTileEncodedContent").Invoke(fims, new object[] { tiles });
            bool recodedFirst = !ReferenceEquals(captured, tiles) && Field<bool>(K, "recodedOnGpu", null) && Field<int>(K, "lastChanged", null) == 1;
            captured = null;
            bool ready = (bool)AccessTools.Method(K, "FindSession").Invoke(null, null);
            Check("missing " + missing + ": recoding stops and the game's own tiles replace the recoded upload",
                  recodedFirst && !ready && !YieldIconClusters.Active && !Field<bool>(K, "recodedOnGpu", null) && ReferenceEquals(captured, tiles));
        }

        foreach (string name in new[] { "textureAtlasManager", "fxComponentRenderer" })
        {
            var field = AccessTools.Field(tFims, name);
            field.SetValue(fims, FormatterServices.GetUninitializedObject(field.FieldType));
        }
        // All seven pictures used to be custom PNGs, so no stock glyphs were cached. After the PNGs are removed,
        // the native sheet can be absent because clusters have kept the game's layer idle. Keeping the old cluster
        // upload would keep that layer idle forever; sending the originals lets the game load its sheet again.
        var oldIcons = Field<byte[][]>(K, "icons", null);
        try
        {
            Set(K, "icons", null, Enumerable.Range(0, 7).Select(_ => new byte[] { 1, 2, 3, 255 }).ToArray());
            YieldIconClusters.Active = true;
            AccessTools.Method(tFims, "SetTileEncodedContent").Invoke(fims, new object[] { tiles });
            bool recodedFirst = !ReferenceEquals(captured, tiles) && Field<bool>(K, "recodedOnGpu", null);
            captured = null;
            bool ready = (bool)AccessTools.Method(K, "WaitForGameIcons").Invoke(null, null);
            Check("waiting for stock glyphs after removing custom PNGs sends original tiles so the game can reload its sheet",
                  recodedFirst && !ready && !YieldIconClusters.Active && !Field<bool>(K, "recodedOnGpu", null) && ReferenceEquals(captured, tiles));
        }
        finally { Set(K, "icons", null, oldIcons); }
        ShaderTransitionStage(tFims, K, fims, ctrl, tiles);
        bool previousEnabled = YieldIconStyle.Live.Clusters.Enabled;
        var h = new Harmony("drill.lifecycle");
        var icons = AccessTools.Method(K, "EnsureIcons");
        h.Patch(icons, prefix: new HarmonyMethod(typeof(YieldClusterGameDrill).GetMethod(nameof(SkipIcons), ALL)));
        try
        {
            YieldIconClusters.Active = false; Set(K, "recodedOnGpu", null, false);
            YieldIconStyle.Live.Clusters.Enabled = true;
            iconAttempts = 0;
            const string failure = "previous renderer failed";
            Set(K, "failed", null, failure);
            root.SetValue(null, ctrl);
            YieldIconClusters.Step(null, true);
            Check("a failure stays latched for the same renderer", Field<string>(K, "failed", null) == failure && iconAttempts == 0);
            object next = FormatterServices.GetUninitializedObject(tFims);
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(next, new IntPtr(1));
            foreach (string name in new[] { "textureAtlasManager", "fxComponentRenderer" })
                AccessTools.Field(tFims, name).SetValue(next, AccessTools.Field(tFims, name).GetValue(fims));
            Set(ctrl.GetType(), "fimsRenderer", ctrl, next);
            YieldIconClusters.Step(null, true);
            Check("a new renderer clears the previous session's failure before trying its icons",
                  Field<string>(K, "failed", null) == null && ReferenceEquals(Field<object>(K, "fims", null), next) && iconAttempts == 1);
            Set(K, "failed", null, failure);
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(next, IntPtr.Zero);
            root.SetValue(null, null);
            YieldIconClusters.Step(null, true);
            Check("leaving the game clears a destroyed renderer's failure and reports no game loaded",
                  Field<string>(K, "failed", null) == null && ReferenceEquals(Field<object>(K, "fims", null), null) && YieldIconClusters.Status == "no game loaded");
        }
        finally
        {
            h.Unpatch(icons, HarmonyPatchType.All, h.Id);
            root.SetValue(null, previousRoot);
            YieldIconStyle.Live.Clusters.Enabled = previousEnabled;
            AccessTools.Method(K, "Unbind").Invoke(null, null);
        }
    }

    // ---- B. our cell table through the game's own consumer ----

    static void AtlasStage(Type K)
    {
        Console.WriteLine("--- B. our cell table through the game's FxComponentTextureAtlasManager ---");
        var tAtlas = GameBinding.FxTextureAtlas;
        var tManager = GameBinding.FxComponentTextureAtlasManager;
        var tGuid = GameBinding.Guid;
        object atlas = FormatterServices.GetUninitializedObject(tAtlas);
        Check("FillAtlas fills the game's atlas type", YieldIconClusters.FillAtlas(atlas, null));

        object manager = FormatterServices.GetUninitializedObject(tManager);
        var fMap = AccessTools.Field(tManager, "textureMappingCP");
        object map = FormatterServices.GetUninitializedObject(fMap.FieldType);
        var uv = new UnityEngine.Vector4[4096];
        AccessTools.Field(fMap.FieldType, "writeContent").SetValue(map, uv);
        AccessTools.Field(fMap.FieldType, "size").SetValue(map, uv.Length);
        fMap.SetValue(manager, map);
        var fGuids = AccessTools.Field(tManager, "guidToIndices");
        fGuids.SetValue(manager, Array.CreateInstance(fGuids.FieldType.GetElementType(), 0));
        Set(tManager, "unboundTextureToIndices", manager, new int[0]);
        const int Layer = 3, First = 500;
        var fInfos = AccessTools.Field(tManager, "atlasInfos");
        var infos = Array.CreateInstance(fInfos.FieldType.GetElementType(), Layer + 1);
        infos.SetValue(FormatterServices.GetUninitializedObject(fInfos.FieldType.GetElementType()), Layer);
        fInfos.SetValue(manager, infos);

        var addMapping = AccessTools.Method(tManager, "AddMapping");
        object nullGuid = Activator.CreateInstance(tGuid);
        int last = (int)addMapping.Invoke(manager, new[] { Layer, atlas, First, nullGuid });
        Check("the game's AddMapping gives our 42 cells the places " + First + " to " + (First + 41), last == First + 41, "last " + last);

        Set(K, "getAssetIndex", null, AccessTools.Method(tManager, "GetAssetIndex"));
        var assetIndex = K.GetMethod("AssetIndex", ALL);
        var seen = new HashSet<int>();
        int bad = 0; string first = "";
        // the 35 cluster cells (yield * 5 + count - 1), then the seven large icons (35 + yield)
        for (int cell = 0; cell < 42; cell++)
        {
            int index = (int)assetIndex.Invoke(null, new object[] { manager, C.CellGuid(cell), Layer });
            // the sheet's layout, written out: seven cells a row, 256 px cells with 8 px clear round each, 1904 px
            float u0 = (cell % 7 * 272 + 8) / 1904f, v0 = (cell / 7 * 272 + 8) / 1904f, u1 = (cell % 7 * 272 + 264) / 1904f, v1 = (cell / 7 * 272 + 264) / 1904f;
            bool ok = index >= First && index <= First + 41 && seen.Add(index) && uv[index] == new UnityEngine.Vector4(u0, v0, u1, v1);
            if (!ok) { bad++; if (first == "") first = $"cell {cell}: place {index}, rectangle {(index >= 0 && index < uv.Length ? uv[index].ToString("0.0000") : "-")}"; }
        }
        if (C.Cell(6, 5) != 34 || C.BigCell(0) != 35 || C.BigCell(6) != 41) { bad++; if (first == "") first = "the rule's cell numbers are not 0 to 34 and 35 to 41"; }
        Check("the game's GetAssetIndex finds every cell by its name, each at its own place, holding its rectangle on our sheet", bad == 0, first);
        int none = (int)assetIndex.Invoke(null, new object[] { manager, "48414659ffffffffffffffffffffffff", Layer });
        Check("a name that is no cell of ours has no place (the plugin refuses under 2)", none < 2, none.ToString());
        int otherLayer = (int)assetIndex.Invoke(null, new object[] { manager, C.CellGuid(0), Layer - 1 });
        Check("asked on a layer without a table, a cell gets the game's 'whole texture' place 1, which the plugin refuses", otherLayer == 1, otherLayer.ToString());
    }

    // ---- C. shapes ----

    static void ShapeStage(Type tFims, Type K)
    {
        Console.WriteLine("--- C. the shapes the game side relies on ---");
        var tableField = AccessTools.Field(tFims, "fimsiEvolverMaterialInfoBuffer");
        var rowsField = AccessTools.Field(tFims, "fimsiEvolverMaterialBufferContent");
        var rowType = rowsField.FieldType.GetElementType();
        var bufferType = tableField.FieldType;
        var ctor = bufferType.GetConstructors().FirstOrDefault(c => c.GetParameters().Length == 4);
        Check("the type table's buffer has one constructor of four arguments", ctor != null && bufferType.GetConstructors().Count(c => c.GetParameters().Length == 4) == 1);
        var ps = ctor.GetParameters();
        Check("its arguments are name, size, a row, options", ps[0].ParameterType == typeof(string) && ps[1].ParameterType == typeof(int) && ps[2].ParameterType == rowType && ps[3].ParameterType.IsEnum);
        Check("option 1 is CPUWritable, as the game makes this buffer", Enum.GetName(ps[3].ParameterType, 1) == "CPUWritable");
        object buffer = ctor.Invoke(new object[] { "FIMSIEvolverMaterialInfo", 56, Activator.CreateInstance(rowType), Enum.ToObject(ps[3].ParameterType, 1) });
        Check("the constructor runs outside the game and takes the size", (int)AccessTools.Property(bufferType, "Size").GetValue(buffer) == 56);
        Check("a row is 44 bytes, the stride the kernel reads", Marshal.SizeOf(rowType) == 44, Marshal.SizeOf(rowType).ToString());
        Check("Create(bool), SetData(row[]) and Release() are there",
              bufferType.GetMethod("Create", new[] { typeof(bool) }) != null && bufferType.GetMethod("SetData", new[] { rowType.MakeArrayType() }) != null && bufferType.GetMethod("Release", Type.EmptyTypes) != null);
        Check("a row's TextureIndex and OutputLayer are whole numbers", AccessTools.Field(rowType, "TextureIndex").FieldType == typeof(int) && AccessTools.Field(rowType, "OutputLayer").FieldType == typeof(int));

        var tRenderer = GameBinding.FxComponentRenderer;
        var add = AccessTools.Method(tRenderer, "GetLayerIndexAddItIFN");
        Check("the renderer's GetLayerIndexAddItIFN takes a layer and answers its index", add != null && add.ReturnType == typeof(int) && add.GetParameters().Length == 1 && add.GetParameters()[0].ParameterType == GameBinding.FxOutputLayer);
        Check("the renderer the yields use is the one the plugin finds the layer in", AccessTools.Field(tFims, "fxComponentRenderer").FieldType == tRenderer);
        var get = AccessTools.Method(GameBinding.FxComponentTextureAtlasManager, "GetAssetIndex");
        Check("GetAssetIndex takes a name and a layer index", get != null && get.ReturnType == typeof(int) && get.GetParameters().Length == 2 && get.GetParameters()[0].ParameterType == GameBinding.Guid && get.GetParameters()[1].ParameterType == typeof(int));
        Check("a name is made from 32 hexadecimal digits and two cells' names differ",
              !Activator.CreateInstance(GameBinding.Guid, new object[] { C.CellGuid(0) }).Equals(Activator.CreateInstance(GameBinding.Guid, new object[] { C.CellGuid(1) }))
              && !Activator.CreateInstance(GameBinding.Guid, new object[] { C.CellGuid(34) }).Equals(Activator.CreateInstance(GameBinding.Guid)));

        var tLayer = GameBinding.FxOutputLayer;
        var tPass = GameBinding.FxRenderOutput;
        Check("a layer's passes, its stand-in switch and its cell table are fields the plugin can set",
              AccessTools.Field(tLayer, "renderOutputs")?.FieldType == tPass.MakeArrayType() && AccessTools.Field(tLayer, "useProxys")?.FieldType == typeof(bool) && AccessTools.Field(tLayer, "atlas")?.FieldType == GameBinding.FxTextureAtlas);
        Check("a pass names its keyword in a text field", AccessTools.Field(tPass, "materialKeyword")?.FieldType == typeof(string));
        Check("a layer answers Loaded and LayerIndex", AccessTools.Property(tLayer, "Loaded")?.PropertyType == typeof(bool) && AccessTools.Property(tLayer, "LayerIndex")?.PropertyType == typeof(int));
        Check("the atlas manager counts its loads", AccessTools.Property(GameBinding.FxComponentTextureAtlasManager, "LoadIndex")?.PropertyType == typeof(int));

        var tCtrl = GameBinding.PresentationFimsController;
        Check("the controller keeps the packed tiles in the element type the renderer takes",
              AccessTools.Field(tCtrl, "encodedRenderFims")?.FieldType == AccessTools.Method(tFims, "SetTileEncodedContent").GetParameters()[0].ParameterType
              && AccessTools.Field(tCtrl, "fimsRenderer")?.FieldType == tFims);
        var root = AccessTools.Field(GameBinding.PresentationRoot, "PresentationFimsController");
        Check("the controller is held in a static of the presentation root", root != null && root.IsStatic && root.FieldType == tCtrl);
        // the controller's own constants: the order of the types this feature recodes
        // each of the controller's constants must be the place of that yield's name in the rule's table
        string order = "";
        bool named = true;
        foreach (var name in new[] { "Food", "Industry", "Money", "Science", "Influence", "PublicOrder", "Faith" })
        {
            object v = AccessTools.Field(tCtrl, name + "Index")?.GetValue(null);
            order += (order.Length > 0 ? "," : "") + name + "=" + (v ?? "?");
            named &= v is int i && i >= 0 && i < C.TypeNames.Length && C.TypeNames[i] == name;
        }
        Check("each of the controller's type constants is the place of its yield's name in YieldClusterRules.TypeNames", named && C.TypeNames.Length == 7, order);
        var fx = tFims;
        Check("the game's packing constants are the rule's: amount + 100 in 10 bits, type above it, two a word",
              (int)AccessTools.Field(fx, "EncodedFIMSIValueDelta").GetValue(null) == 100 && (int)AccessTools.Field(fx, "EncodedFIMSIValueOffset1").GetValue(null) == 0
              && (int)AccessTools.Field(fx, "EncodedFIMSITypeOffset1").GetValue(null) == 10 && (int)AccessTools.Field(fx, "EncodedFIMSIValueOffset2").GetValue(null) == 16
              && (int)AccessTools.Field(fx, "EncodedFIMSITypeOffset2").GetValue(null) == 26 && (int)AccessTools.Field(fx, "MaxEncodedFimsValue").GetValue(null) == 923);
    }

    // ---- D. what painting the sheet costs ----

    static void PaintStage()
    {
        Console.WriteLine("--- D. painting the cluster sheet ---");
        // a 128 px picture with soft edges, as a paint tool writes one: seven of them, 35 cluster cells, 7 large icons, the digits
        const int n = 128;
        var icon = new byte[n * n * 4];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                double d = Math.Sqrt((x - 63.5) * (x - 63.5) + (y - 63.5) * (y - 63.5));
                int o = (y * n + x) * 4;
                icon[o] = 230; icon[o + 1] = (byte)(x * 2); icon[o + 2] = (byte)(y * 2);
                icon[o + 3] = (byte)Math.Max(0, Math.Min(255, (52 - d) * 64));
            }
        foreach (var (label, s, limit) in new[]
        {
            ("the defaults", new C.Settings(), 400.0),
            ("the defaults with the large icons of HAF's shader", new C.Settings { Shader = true }, 600.0),
            ("the sliders' ends (icon 0.7, rim 0.08)", new C.Settings { IconSize = 0.7f, Outline = C.MaxOutline }, 1000.0),
            ("the file's ends (icon 1.0, rim 0.08)", new C.Settings { IconSize = C.MaxIconSize, Outline = C.MaxOutline }, 1500.0),
        })
        {
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            var best = double.MaxValue;
            for (int round = 0; round < 3; round++)
            {
                var watch = Stopwatch.StartNew();
                var sheet = C.PaintSheet(Enumerable.Repeat(icon, C.Yields).ToArray(), Enumerable.Repeat(n, C.Yields).ToArray(), Enumerable.Repeat(n, C.Yields).ToArray(), s, out int unscaled);
                if (sheet == null) Check($"the sheet is painted at {label}", false, "yield " + unscaled);
                best = Math.Min(best, watch.Elapsed.TotalMilliseconds);
            }
            Console.WriteLine($"      {label}: {best:0} ms (icon {iconPx} px, rim {rimPx} px; the best of three)");
            Check($"painting the sheet at {label} takes under {limit:0} ms", best < limit, best.ToString("0") + " ms");
        }
    }

    // ---- optional: the sheet from the game's real pixels, to look at ----

    static void SheetStage(string sheetPng, string atlasJson, string outPng)
    {
        Console.WriteLine("--- the cluster sheet from the game's own icons ---");
        byte[] px; int w, h;
        using (var bmp = new System.Drawing.Bitmap(sheetPng))
        {
            w = bmp.Width; h = bmp.Height; px = new byte[w * h * 4];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var c = bmp.GetPixel(x, h - 1 - y);   // rows from the bottom, as a texture's
                    int o = (y * w + x) * 4; px[o] = c.R; px[o + 1] = c.G; px[o + 2] = c.B; px[o + 3] = c.A;
                }
        }
        var root = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(atlasJson));
        var entries = new List<YieldIconRules.Entry>();
        var names = (Newtonsoft.Json.Linq.JArray)root["atlasEntries"]; var data = (Newtonsoft.Json.Linq.JArray)root["elementData"];
        foreach (var e in names)
        {
            var u = data[(int)e["Index"]]["Uvs"];
            entries.Add(new YieldIconRules.Entry { ShortPath = (string)e["ShortPath"], U0 = (float)u["x"], V0 = (float)u["y"], U1 = (float)u["z"], V1 = (float)u["w"] });
        }
        var s = new C.Settings();
        var watch = Stopwatch.StartNew();
        C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
        var icons = new byte[C.Yields][]; var widths = new int[C.Yields]; var heights = new int[C.Yields];
        for (int t = 0; t < C.Yields; t++)
        {
            string sheetName = YieldIconRules.Cells.First(c => c.File == C.TypeNames[t]).SheetName;
            int e = YieldIconRules.FindEntry(entries, sheetName);
            YieldIconRules.PixelRect(entries[e], w, h, out int x, out int y, out widths[t], out heights[t]);
            icons[t] = YieldIconRules.Crop(px, w, h, x, y, widths[t], heights[t]);
        }
        var sheet = C.PaintSheet(icons, widths, heights, s, out int _);
        Console.WriteLine($"      composed in {watch.ElapsedMilliseconds} ms (icon {iconPx} px, rim {rimPx} px, sheet {C.SheetPx} px)");
        Check("the sheet is composed in under 2 seconds", watch.ElapsedMilliseconds < 2000, watch.ElapsedMilliseconds + " ms");
        // over a mid-green ground, so the rim and the transparent parts can be judged by eye
        using (var bmp = new System.Drawing.Bitmap(C.SheetPx, C.SheetPx))
        {
            for (int y = 0; y < C.SheetPx; y++)
                for (int x = 0; x < C.SheetPx; x++)
                {
                    int o = (y * C.SheetPx + x) * 4; int a = sheet[o + 3];
                    int r = (sheet[o] * a + 96 * (255 - a)) / 255, g = (sheet[o + 1] * a + 140 * (255 - a)) / 255, b = (sheet[o + 2] * a + 80 * (255 - a)) / 255;
                    bmp.SetPixel(x, C.SheetPx - 1 - y, System.Drawing.Color.FromArgb(255, r, g, b));
                }
            bmp.Save(outPng, System.Drawing.Imaging.ImageFormat.Png);
        }
        Console.WriteLine("      wrote " + outPng);
    }
}
