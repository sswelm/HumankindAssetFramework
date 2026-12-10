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
        if (Environment.GetEnvironmentVariable("HAF_DRILL_STAGE") == "load") { Console.WriteLine("LOADED"); return 0; }
        var log = new BepInEx.Logging.ManualLogSource("drill");
        log.LogEvent += (s, e) => Console.WriteLine("      log " + e.Level + ": " + e.Data);
        Plugin.Log = log;

        var tFims = terrain.GetType("Amplitude.Mercury.Terrain.Fx.FxComponentFIMS", true);
        Check("the plugin binds the same renderer type", GameBinding.FxComponentFIMS == tFims);
        var K = typeof(YieldIconClusters);
        Check("the plugin's reflection binds", (bool)K.GetMethod("Bind", ALL).Invoke(null, null));

        HookStage(tFims, K);
        AtlasStage(K);
        ShapeStage(tFims, K);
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
        contentField.SetValue(fims, FormatterServices.GetUninitializedObject(contentField.FieldType));
        object table = FormatterServices.GetUninitializedObject(tableField.FieldType);
        tableField.SetValue(fims, table);

        // every yield at every amount from -3 to 12, then tiles of mixed amounts
        const int Base = 14;
        var rng = new Random(20261210);
        var amounts = new List<int[]>();
        for (int a = -3; a <= 12; a++) amounts.Add(Enumerable.Repeat(a, 7).ToArray());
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
                var expect = amount >= 1 && amount <= 5 ? (Base + type * 5 + amount - 1, 9) : (type, amount);
                if (amount >= 1 && amount <= 5) clusters++;
                if (Slot(got, t, s) != expect) { wrong++; if (first == "") first = $"tile {t} slot {s} amount {amount}: got {Slot(got, t, s)}, expected {expect}"; }
            }
            if (((uint)got[t * 4 + 3] & 0xFFFF) != (uint)(t & 0xFF)) { wrong++; if (first == "") first = $"tile {t}: flags {(uint)got[t * 4 + 3] & 0xFFFF}"; }
        }
        Check($"every slot of {n} tiles reads as expected: {clusters} small amounts are cluster types at size amount 9, the rest and the flags are the game's", wrong == 0, first);
        Check("the count the dialog shows is the number recoded", Field<int>(K, "lastChanged", null) == clusters, Field<int>(K, "lastChanged", null) + " vs " + clusters);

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
                var expect = amount >= 1 && amount <= 2 ? (Base + type * 5 + amount - 1, 9) : (type, amount);
                if (Slot(got, t, s) != expect) wrong++;
            }
        Check("with a limit of 2 only amounts 1 and 2 are recoded", wrong == 0, wrong + " slots");
        Set(K, "pushedMax", null, 5);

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
        Check("the game's AddMapping gives our 35 cells the places " + First + " to " + (First + 34), last == First + 34, "last " + last);

        Set(K, "getAssetIndex", null, AccessTools.Method(tManager, "GetAssetIndex"));
        var assetIndex = K.GetMethod("AssetIndex", ALL);
        var seen = new HashSet<int>();
        int bad = 0; string first = "";
        for (int y = 0; y < C.Yields; y++)
            for (int c = 1; c <= C.MaxCount; c++)
            {
                int cell = C.Cell(y, c);
                int index = (int)assetIndex.Invoke(null, new object[] { manager, C.CellGuid(cell), Layer });
                C.CellUv(cell, out float u0, out float v0, out float u1, out float v1);
                bool ok = index >= First && index <= First + 34 && seen.Add(index) && uv[index] == new UnityEngine.Vector4(u0, v0, u1, v1);
                if (!ok) { bad++; if (first == "") first = $"cell {cell}: place {index}, rectangle {(index >= 0 && index < uv.Length ? uv[index].ToString("0.0000") : "-")}"; }
            }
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
        object buffer = ctor.Invoke(new object[] { "FIMSIEvolverMaterialInfo", 49, Activator.CreateInstance(rowType), Enum.ToObject(ps[3].ParameterType, 1) });
        Check("the constructor runs outside the game and takes the size", (int)AccessTools.Property(bufferType, "Size").GetValue(buffer) == 49);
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
        string order = string.Join(",", new[] { "FoodIndex", "IndustryIndex", "MoneyIndex", "ScienceIndex", "InfluenceIndex", "PublicOrderIndex", "FaithIndex" }.Select(f => AccessTools.Field(tCtrl, f)?.GetValue(null)?.ToString() ?? "?"));
        Check("the controller's type constants are Food 0 ... Faith 6, the order of YieldClusterRules.TypeNames", order == "0,1,2,3,4,5,6", order);
        var fx = tFims;
        Check("the game's packing constants are the rule's: amount + 100 in 10 bits, type above it, two a word",
              (int)AccessTools.Field(fx, "EncodedFIMSIValueDelta").GetValue(null) == 100 && (int)AccessTools.Field(fx, "EncodedFIMSIValueOffset1").GetValue(null) == 0
              && (int)AccessTools.Field(fx, "EncodedFIMSITypeOffset1").GetValue(null) == 10 && (int)AccessTools.Field(fx, "EncodedFIMSIValueOffset2").GetValue(null) == 16
              && (int)AccessTools.Field(fx, "EncodedFIMSITypeOffset2").GetValue(null) == 26 && (int)AccessTools.Field(fx, "MaxEncodedFimsValue").GetValue(null) == 923);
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
        var sheet = new byte[C.SheetPx * C.SheetPx * 4];
        for (int t = 0; t < C.Yields; t++)
        {
            string sheetName = YieldIconRules.Cells.First(c => c.File == C.TypeNames[t]).SheetName;
            int e = YieldIconRules.FindEntry(entries, sheetName);
            YieldIconRules.PixelRect(entries[e], w, h, out int x, out int y, out int cw, out int ch);
            var icon = YieldIconRules.Crop(px, w, h, x, y, cw, ch);
            var stamp = C.Stamp(icon, cw, ch, iconPx, rimPx, out int size);
            for (int n = 1; n <= C.MaxCount; n++) C.PaintCell(sheet, C.Cell(t, n), stamp, size, iconPx, n, s);
        }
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
