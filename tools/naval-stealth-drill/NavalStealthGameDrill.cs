using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using HumankindAssetFramework;
using R = HumankindAssetFramework.NavalStealthRules;

// Drive the naval stealth hooks (Patches/NavalStealthPatch.cs) on the installed game's own assemblies, without
// launching the game.
//
// What is the game's code here: the property engine (SimulationController, its descriptors, compounds and
// references), every entity class, StealthAncillary.GetBestStealthDetection, and the methods under test as HAF
// rewrote them: the stealth loss of a turn, the under-detection test, the turns-left counts, the regeneration shown
// for a territory.
// What is NOT: the descriptors (the drill's own: a unit's detection and stealth pool, and a copy of the game's
// formula for a territory's detection, since the game's data bundles are not loaded), the unit and district
// definitions (bare objects with a name), the world (one tile), and three stubs: an entity registering itself with
// the sandbox, the refresh callback, and the invisible status a stealth change sets.
// What it cannot show: the two warning passes and the infiltration experience are rewritten and compiled but not
// RUN (they need the diplomacy and notification services); the Intelligence screen's three hooks are applied to the
// real widgets' methods but no widget is drawn.
//
//   <exe> <Humankind_Data/Managed> <a scratch folder>      HAF_DRILL_STAGE=nofile: the hooks applied WITHOUT a file
static class NavalStealthGameDrill
{
    const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const string SIM = "Amplitude.Mercury.Simulation.", DATA = "Amplitude.Mercury.Data.Simulation.", FWS = "Amplitude.Framework.Simulation.";
    static string Managed;
    static int fails, checks;
    static readonly List<string> log = new List<string>();
    static void Check(string what, bool ok, string detail = "")
    {
        checks++;
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + (detail != "" ? "   [" + detail + "]" : ""));
        if (!ok) fails++;
    }

    static Assembly framework, firstpass, dataAsm;
    static Assembly amplitude;
    static Type T(string full) => firstpass.GetType(full, false) ?? framework.GetType(full, false) ?? dataAsm.GetType(full, false) ?? amplitude.GetType(full, true);
    static Type tController, tStaticString, tFixed, tAncillary;
    static object repository, ancillary;

    static FieldInfo Field(Type t, string name)
    {
        for (var cur = t; cur != null; cur = cur.BaseType)
        {
            var f = cur.GetField(name, ALL | BindingFlags.DeclaredOnly);
            if (f != null) return f;
        }
        throw new InvalidOperationException(t.Name + "." + name + " not found");
    }
    static object Get(object o, string name) => Field(o.GetType(), name).GetValue(o);
    static void Set(object o, string name, object value) => Field(o.GetType(), name).SetValue(o, value);
    static object Call(object o, string name, params object[] args)
    {
        foreach (var m in o.GetType().GetMethods(ALL))
            if (m.Name == name && m.GetParameters().Length == args.Length) return m.Invoke(o, args);
        throw new InvalidOperationException(o.GetType().Name + "." + name + "/" + args.Length + " not found");
    }
    static object SS(string s) => Activator.CreateInstance(tStaticString, new object[] { s });
    static object FP(int raw) => tFixed.GetMethod("FixedPointFromRawValue", ALL).Invoke(null, new object[] { raw });
    static int Raw(object fixedPoint) => (int)Field(tFixed, "RawValue").GetValue(fixedPoint);
    static int Value(object entity, string property) => Raw(entity.GetType().GetMethod("GetPropertyValue", new[] { typeof(string) }).Invoke(entity, new object[] { property }));
    static void Refresh() => repository.GetType().GetMethod("RefreshAll", ALL).Invoke(repository, null);

    public static bool Skip() => false;   // a Harmony prefix: the game's method body does not run

    // ---- entities, through the game's own allocator ----
    static ulong nextId = 1000;
    static object New(string type)
    {
        object e = tController.GetMethod("AllocateSimulationEntity").MakeGenericMethod(T(SIM + type)).Invoke(null, null);
        // the id the sandbox would hand out (its registration is stubbed): the engine's reference lists are keyed by it
        Set(e, "ClientUniqueId", nextId++);
        return e;
    }
    static void AddTo(object owner, string list, object element) => Call(Get(owner, list), "Add", element);
    static void Point(object owner, string reference, object target) => Call(Get(owner, reference), "SetEntity", target);
    static void Tag(object entity, string descriptor) => entity.GetType().GetMethod("AddDescriptor", new[] { tStaticString }).Invoke(entity, new[] { SS(descriptor) });

    // ---- descriptors: the drill's own data ----
    static object Effect(string target, int operation, string fromProperty, int constantRaw = 0)
    {
        var tEffect = T(FWS + "Description.PropertyEffect");
        var e = Activator.CreateInstance(tEffect);
        var tOperation = tEffect.GetField("ToTargetOperation").FieldType;
        Set(e, "TargetProperty", target);
        Set(e, "ToTargetOperation", Enum.Parse(tOperation, operation == 0 ? "Add" : "Mult"));
        var stack = Array.CreateInstance(tOperation, 1);
        stack.SetValue(Enum.Parse(tOperation, fromProperty != null ? "GetPropertyFromSource" : "GetFromConstantValue"), 0);
        Set(e, "RpnOperationStack", stack);
        Set(e, "PropertyLocalName", fromProperty != null ? new[] { fromProperty } : new string[0]);
        var constants = Array.CreateInstance(tFixed, fromProperty != null ? 0 : 1);
        if (fromProperty == null) constants.SetValue(FP(constantRaw), 0);
        Set(e, "ConstantStack", constants);
        return e;
    }
    static void SetName(object element, string name)
    {
        for (var c = element.GetType(); c != null; c = c.BaseType)
        {
            var p = c.GetProperty("Name", ALL | BindingFlags.DeclaredOnly);
            var set = p != null && p.PropertyType == tStaticString ? p.GetSetMethod(true) : null;
            if (set != null) { set.Invoke(element, new[] { SS(name) }); return; }
        }
        throw new InvalidOperationException(element.GetType().Name + ".Name has no setter");
    }
    static object Descriptor(string name, string startType, params object[] effects)
    {
        var tDescriptor = T(FWS + "Description.Descriptor");
        var d = FormatterServices.GetUninitializedObject(tDescriptor);
        SetName(d, name);
        Set(d, "StartingType", T(SIM + startType));
        var tEffect = tDescriptor.GetField("Effects").FieldType.GetElementType();
        var list = Array.CreateInstance(tEffect, effects.Length == 0 ? 0 : 1);
        if (effects.Length > 0)
        {
            object effect = Activator.CreateInstance(tEffect);
            var tPath = tEffect.GetField("Path").FieldType;
            object path = Activator.CreateInstance(tPath);
            tPath.GetField("PropertyToFollow").SetValue(path, new string[0]);
            tPath.GetField("Validations").SetValue(path, Array.CreateInstance(tPath.GetField("Validations").FieldType.GetElementType(), 0));
            tEffect.GetField("Path").SetValue(effect, path);
            var all = Array.CreateInstance(T(FWS + "Description.PropertyEffect"), effects.Length);
            for (int i = 0; i < effects.Length; i++) all.SetValue(effects[i], i);
            tEffect.GetField("PropertyEffects").SetValue(effect, all);
            list.SetValue(effect, 0);
        }
        Set(d, "Effects", list);
        return d;
    }
    // The game's own asset (StealthDetectionDescriptor): the three bests added, then multiplied by the factor.
    static object Formula(string name, int factorRaw) => Descriptor(name, "MajorEmpireTerritory",
        Effect("DetectionFactorBonus", 0, null, factorRaw),
        Effect("DetectionForTerritory", 0, "BestDetectionFromArmy"),
        Effect("DetectionForTerritory", 0, "BestDetectionFromDistrict"),
        Effect("DetectionForTerritory", 0, "BestDetectionFromSquadron"),
        Effect("DetectionForTerritory", 1, "DetectionFactorBonus"));

    // ---- the fixture ----
    const int E = 3, TERRITORIES = 3;
    static object[] empires = new object[E], territories = new object[TERRITORIES], records = new object[TERRITORIES * E];
    static readonly Dictionary<string, object> definitions = new Dictionary<string, object>();
    static object[,] embassy = new object[E, E];   // [of, toward]
    static object subArmy, spyArmy, corvetteArmy, mixedArmy, buoy, farSub, farSpy, seaplanes, bombers;
    static readonly List<object> hiddenUnits = new List<object>();

    static object Definition(string type, string name)
    {
        if (definitions.TryGetValue(name, out var have)) return have;
        var d = FormatterServices.GetUninitializedObject(type.IndexOf('.') >= 0 ? T(type) : T(DATA + type));
        SetName(d, name);
        return definitions[name] = d;
    }
    static object Unit(string definitionType, string definitionName, string descriptor)
    {
        object u = New("Unit");
        Set(u, "UnitDefinition", Definition(definitionType, definitionName));
        Tag(u, descriptor);
        return u;
    }
    static object Army(int empire, params object[] units) => Collection("Army", "Armies", empire, 0, units);
    static object Squadron(int empire, params object[] units) => Collection("Squadron", "Squadrons", empire, 0, units);
    static object Collection(string type, string list, int empire, int tile, object[] units)
    {
        object a = New(type);
        foreach (var u in units) AddTo(a, "Units", u);
        Point(a, "Empire", empires[empire]);
        Set(a, "WorldPosition", Tile(Field(a.GetType(), "WorldPosition").FieldType, tile));
        AddTo(empires[empire], list, a);
        return a;
    }
    // A world position on row 0: its tile index is its column (the game's width x row + column).
    static object Tile(Type worldPosition, int column)
    {
        object position = Activator.CreateInstance(worldPosition);
        var fHex = Field(worldPosition, "hexagonPosition");
        object hex = fHex.GetValue(position);
        Field(hex.GetType(), "Column").SetValue(hex, Convert.ChangeType(column, Field(hex.GetType(), "Column").FieldType));
        fHex.SetValue(position, hex);
        return position;
    }
    static object Hidden(string definitionType, string definitionName, string descriptor)
    {
        object u = Unit(definitionType, definitionName, descriptor);
        hiddenUnits.Add(u);
        return u;
    }
    static void ResetStealth()
    {
        foreach (var u in hiddenUnits)
            u.GetType().GetMethod("SetEditablePropertyValue", new[] { typeof(string), tFixed }).Invoke(u, new[] { "StealthValue", FP(21000) });
        Refresh();
    }
    static void Protect(int of, int toward, bool on)
    {
        var f = Field(embassy[of, toward].GetType(), "CurrentAbilities");
        f.SetValue(embassy[of, toward], Enum.ToObject(f.FieldType, on ? Convert.ToUInt64(Enum.Parse(f.FieldType, "ProtectAgainstDetection")) : 0UL));
    }

    static void BuildWorld()
    {
        var sandbox = T("Amplitude.Mercury.Sandbox.Sandbox");
        var compile = T(FWS + "Compiler").GetMethod("CompileDescriptors", ALL);
        var all = new[]
        {
            Descriptor("U_Sub", "Unit", Effect("StealthMax", 0, null, 30000), Effect("StealthRegen", 0, null, 3000)),
            Descriptor("U_Spy", "Unit", Effect("StealthMax", 0, null, 30000), Effect("StealthRegen", 0, null, 2000)),
            Descriptor("U_Destroyer", "Unit", Effect("StealthDetection", 0, null, 3000)),
            Descriptor("U_Scout", "Unit", Effect("StealthDetection", 0, null, 5000)),
            Descriptor("U_Hunter", "Unit", Effect("StealthDetection", 0, null, 1000)),
            Descriptor("U_Patrol", "Unit"),
            Descriptor("D_Buoy", "District", Effect("StealthDetection", 0, null, 1000)),
            Descriptor("GameEffect_DistrictStatus_None", "District"),
            Formula("Formula", 1000), Formula("FormulaBonus", 1500),
        };
        var typed = Array.CreateInstance(all[0].GetType(), all.Length);
        all.CopyTo(typed, 0);
        compile.Invoke(null, new object[] { typed });

        New("WorldConstants");   // the engine's world entity: every allocation reads its constants
        for (int i = 0; i < E; i++) { empires[i] = New("MajorEmpire"); Set(empires[i], "Index", i); }
        Field(sandbox, "MajorEmpires").SetValue(null, CastArray(empires, T(SIM + "MajorEmpire")));
        Field(sandbox, "NumberOfMajorEmpires").SetValue(null, E);
        for (int i = 0; i < E; i++) Set(empires[i], "DiplomaticRelationByOtherEmpireIndex", Array.CreateInstance(T(SIM + "DiplomaticRelation"), E));
        for (int i = 0; i < E; i++)
            for (int j = i + 1; j < E; j++)
            {
                object relation = New("DiplomaticRelation");
                Set(relation, "LeftEmpireIndex", i); Set(relation, "RightEmpireIndex", j);
                embassy[i, j] = New("DiplomaticAmbassy"); embassy[j, i] = New("DiplomaticAmbassy");
                Point(relation, "LeftAmbassy", embassy[i, j]); Point(relation, "RightAmbassy", embassy[j, i]);
                ((Array)Get(empires[i], "DiplomaticRelationByOtherEmpireIndex")).SetValue(relation, j);
                ((Array)Get(empires[j], "DiplomaticRelationByOtherEmpireIndex")).SetValue(relation, i);
            }

        for (int t = 0; t < TERRITORIES; t++)
        {
            territories[t] = New("Territory"); Set(territories[t], "Index", t);
            for (int e = 0; e < E; e++)
            {
                object record = records[t * E + e] = New("MajorEmpireTerritory");
                Point(record, "Territory", territories[t]); Point(record, "MajorEmpire", empires[e]);
                AddTo(territories[t], "MajorEmpireTerritoryPerEmpireIndex", record);
                Tag(record, t == 1 && e == 1 ? "FormulaBonus" : "Formula");
            }
        }
        ancillary = FormatterServices.GetUninitializedObject(tAncillary);
        Set(ancillary, "majorEmpireTerritories", CastArray(records, T(SIM + "MajorEmpireTerritory")));
        Set(ancillary, "mutex", new object());   // the lock of the game's own Dirtyfy (no constructor ran)
        Field(sandbox, "StealthAncillary").SetValue(null, ancillary);

        // two tiles: tile 0 in territory 0, tile 1 in territory 2; no district on either
        var tWorld = T(SIM + "World");
        object world = FormatterServices.GetUninitializedObject(tWorld);
        var fTiles = Field(tWorld, "TileInfo");
        object tiles = Activator.CreateInstance(fTiles.FieldType);
        var tTile = fTiles.FieldType.GetGenericArguments()[0];
        var tileData = Array.CreateInstance(tTile, 2);
        for (int i = 0; i < 2; i++)
        {
            object tile = Activator.CreateInstance(tTile);
            Field(tTile, "TerritoryIndex").SetValue(tile, (short)(i == 0 ? 0 : 2));
            tileData.SetValue(tile, i);
        }
        Field(fTiles.FieldType, "Data").SetValue(tiles, tileData);
        fTiles.SetValue(world, tiles);
        Field(sandbox, "World").SetValue(null, world);
        var maps = tWorld.GetNestedType("Maps", ALL);
        var fDistricts = Field(maps, "DistrictMap");
        fDistricts.SetValue(null, Array.CreateInstance(fDistricts.FieldType.GetElementType(), 2));

        // TERRITORY 0 - empire 1: a scout (regular 5) with a destroyer (regular 3), a sonar buoy (regular 1), a patrol plane.
        // The scout is the army's FIRST unit (the engine keeps a list in the order of the ids): the ship that gives the
        // naval value is not the first one read.
        object detectors = Army(1, Unit("LandUnitDefinition", "LandUnit_Scout", "U_Scout"), Unit("NavalUnitDefinition", "NavalUnit_Destroyer", "U_Destroyer"));
        AddTo(records[0 * E + 1], "ArmiesOnTerritory", detectors);
        buoy = New("District");
        Set(buoy, "DistrictDefinition", Definition(ConcreteDistrictDefinition(), "Extension_Buoy"));
        Tag(buoy, "D_Buoy"); Tag(buoy, "GameEffect_DistrictStatus_None");
        AddTo(records[0 * E + 1], "DistrictsOnTerritory", buoy);
        AddTo(records[0 * E + 1], "SquadronsOnTerritory", Unit("AirUnitDefinition", "AirUnit_Patrol", "U_Patrol"));
        // ... empire 2: a hunter (regular 1; naval 9 by the file)
        AddTo(records[0 * E + 2], "ArmiesOnTerritory", Army(2, Unit("NavalUnitDefinition", "NavalUnit_Hunter", "U_Hunter")));
        // TERRITORY 1 - empire 1, with a 1.5 detection factor: a scout and a destroyer, and a second buoy
        // (a value fixed in the file stands under the empire's factor like any other)
        AddTo(records[1 * E + 1], "ArmiesOnTerritory", Army(1, Unit("LandUnitDefinition", "LandUnit_Scout", "U_Scout"), Unit("NavalUnitDefinition", "NavalUnit_Destroyer", "U_Destroyer")));
        object buoy2 = New("District");
        Set(buoy2, "DistrictDefinition", Definition(ConcreteDistrictDefinition(), "Extension_Buoy"));
        Tag(buoy2, "D_Buoy"); Tag(buoy2, "GameEffect_DistrictStatus_None");
        AddTo(records[1 * E + 1], "DistrictsOnTerritory", buoy2);
        // TERRITORY 2 - empire 1: a scout alone
        AddTo(records[2 * E + 1], "ArmiesOnTerritory", Army(1, Unit("LandUnitDefinition", "LandUnit_Scout", "U_Scout")));

        // empire 0's hidden armies on tile 0 (territory 0)
        subArmy = Army(0, Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub"));
        spyArmy = Army(0, Hidden("LandUnitDefinition", "LandUnit_Spy", "U_Spy"));
        corvetteArmy = Army(0, Hidden("NavalUnitDefinition", "NavalUnit_Corvette", "U_Sub"));
        mixedArmy = Army(0, Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub"), Hidden("LandUnitDefinition", "LandUnit_Spy", "U_Spy"));
        // ... two hidden squadrons over tile 0: seaplanes (found by the naval value, by their own line) and bombers
        seaplanes = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_SeaPlane", "U_Sub"));
        bombers = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Bomber", "U_Sub"));
        // ... and on tile 1 (territory 2, where only a scout watches) a submarine and a spy
        farSub = Collection("Army", "Armies", 0, 1, new[] { Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub") });
        farSpy = Collection("Army", "Armies", 0, 1, new[] { Hidden("LandUnitDefinition", "LandUnit_Spy", "U_Spy") });
        Protect(0, 2, true);   // empire 0 and empire 2 have an agreement: 2's detection does not count against 0
        ResetStealth();
    }
    static Array CastArray(object[] items, Type element) { var a = Array.CreateInstance(element, items.Length); items.CopyTo(a, 0); return a; }
    static string ConcreteDistrictDefinition()
    {
        var baseType = T(DATA + "DistrictDefinition");
        return dataAsm.GetTypes().First(t => !t.IsAbstract && baseType.IsAssignableFrom(t)).FullName;
    }

    // ---- the game's methods under test ----
    static int Regen(object collection, int territory) =>
        Raw(tAncillary.GetMethod("GetUnitCollectionStealthRegenFromSpecificTerritory", ALL).Invoke(ancillary, new object[] { collection, (short)territory }));
    static int TurnsLeft(object collection, int territory) =>
        (int)tAncillary.GetMethod("GetNumberOfTurnBeforeStealthDepleted", ALL).Invoke(ancillary, new object[] { collection, (short)territory, FP(0) });
    static int TurnsToFull(object collection, int territory) =>
        (int)tAncillary.GetMethod("GetNumberOfTurnBeforeStealthReplenished", ALL).Invoke(ancillary, new object[] { collection, (short)territory, FP(3000) });
    static bool UnderDetection(object collection) =>
        (Convert.ToInt32(tAncillary.GetMethod("GetStealthRegenFailureFlag", ALL).Invoke(null, new object[] { collection, false })) & 8) != 0;
    static int Exhausts(object collection, object record) =>
        (int)tAncillary.GetMethod("GetTurnBeforeExhaustingStealth", ALL).Invoke(null, new object[] { collection, record });
    static void Turn()
    {
        var m = tAncillary.GetMethod("NewTurnBegin_UpdateStealth", ALL);
        m.Invoke(ancillary, new object[] { Activator.CreateInstance(m.GetParameters()[0].ParameterType), "drill" });
        Refresh();
    }
    static string Stealth(params object[] armies) => string.Join(" ", armies.Select(a => (Value(a, "StealthValue") / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture)));

    static string Vanilla()
    {
        ResetStealth();
        string before = $"regen {Regen(subArmy, 0)} {Regen(spyArmy, 0)} {Regen(spyArmy, 1)} | turns {TurnsLeft(subArmy, 0)} {TurnsLeft(spyArmy, 0)} {TurnsLeft(spyArmy, 1)}" +
                        $" | under {UnderDetection(subArmy)} {UnderDetection(spyArmy)} {UnderDetection(farSub)} {UnderDetection(farSpy)} {UnderDetection(seaplanes)}" +
                        $" | exhausts {Exhausts(subArmy, records[0 * E + 1])} | to full {TurnsToFull(subArmy, 0) == int.MaxValue} {TurnsToFull(farSub, 2) == int.MaxValue}";
        Turn();
        string after = Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) + " | far " + Stealth(farSub, farSpy) + " | air " + Stealth(seaplanes, bombers);
        ResetStealth();
        return before + " | after a turn " + after;
    }
    // every hidden army or squadron loses the regular 6 in territory 0 (empire 1: scout 5 + buoy 1), would lose 9
    // in territory 1 ((scout 5 + buoy 1) x 1.5), and loses 5 in territory 2 (a scout): whatever it is
    const string VanillaExpected = "regen -6000 -6000 -9000 | turns 4 4 3 | under True True True True True | exhausts 4 | to full True True" +
                                   " | after a turn 15 15 15 15 | far 16 16 | air 15 15";

    static int Main(string[] args)
    {
        if (args.Length < 2 || !Directory.Exists(args[0]) || !Directory.Exists(args[1])) { Console.WriteLine("usage: <Humankind_Data/Managed> <scratch folder>"); return 2; }
        Managed = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var f = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        try { return Run(args[1]); }
        catch (Exception ex)
        {
            Console.WriteLine("DRILL FAIL (unexpected: " + (ex is TargetInvocationException t && t.InnerException != null ? t.InnerException : ex) + ")");
            return 1;
        }
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string scratch)
    {
        bool mono = Type.GetType("Mono.Runtime") != null;
        Console.WriteLine("runtime: " + (mono ? "Mono" : ".NET Framework") + (IntPtr.Size == 8 ? " 64-bit" : " 32-bit"));
        if (!mono) { Console.WriteLine("DRILL FAIL (this drill runs on Mono only: .NET Framework cannot load every type of the game's simulation assembly, and the engine scans them all)"); return 1; }
        bool noFile = Environment.GetEnvironmentVariable("HAF_DRILL_STAGE") == "nofile";
        framework = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Framework.dll"));
        firstpass = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Firstpass.dll"));
        dataAsm = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Data.dll"));
        amplitude = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.dll"));
        Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));   // the Intelligence screen's widgets
        tController = T(FWS + "SimulationController"); tStaticString = T("Amplitude.StaticString"); tFixed = T("Amplitude.FixedPoint");
        tAncillary = T(SIM + "StealthAncillary");

        var logSource = new BepInEx.Logging.ManualLogSource("drill");
        logSource.LogEvent += (s, e) => { log.Add(e.Level + ": " + e.Data); Console.WriteLine("      log " + e.Level + ": " + e.Data); };
        Plugin.Log = logSource;
        typeof(BepInEx.Paths).GetProperty("ConfigPath", ALL).SetValue(null, scratch, null);
        string file = Path.Combine(scratch, R.FileName);
        if (File.Exists(file)) File.Delete(file);

        var h = new Harmony("drill");
        var skip = new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(Skip)));
        var tEntity = T(SIM + "SimulationEntity");
        h.Patch(tEntity.GetMethod("OnAllocated", ALL | BindingFlags.DeclaredOnly), prefix: skip);
        h.Patch(tEntity.GetMethod("OnRefreshed", ALL | BindingFlags.DeclaredOnly), prefix: skip);
        h.Patch(tAncillary.GetMethod("UpdateStealthStatus", ALL), prefix: skip);
        tController.GetMethod("Initialize", ALL).Invoke(null, null);
        repository = Field(tController, "EntityRepository").GetValue(null);
        BuildWorld();

        Console.WriteLine("--- CONTROL: the game's own code, HAF's hooks not applied ---");
        Check("the fixture: empire 1's detection is 6 in territory 0 (scout 5 + buoy 1), 9 in territory 1 ((scout 5 + buoy 1) x 1.5), 5 in territory 2; empire 2's is 1",
              Value(records[0 * E + 1], "DetectionForTerritory") == 6000 && Value(records[1 * E + 1], "DetectionForTerritory") == 9000
              && Value(records[2 * E + 1], "DetectionForTerritory") == 5000 && Value(records[0 * E + 2], "DetectionForTerritory") == 1000,
              $"{Value(records[0 * E + 1], "DetectionForTerritory")} {Value(records[1 * E + 1], "DetectionForTerritory")} {Value(records[2 * E + 1], "DetectionForTerritory")} {Value(records[0 * E + 2], "DetectionForTerritory")}");
        Check("the fixture: every hidden army and squadron holds 21 stealth of 30",
              Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy, farSub, farSpy, seaplanes, bombers) == "21 21 21 21 21 21 21 21" && Value(subArmy, "StealthMax") == 30000 && Value(seaplanes, "StealthMax") == 30000,
              Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy, farSub, farSpy, seaplanes, bombers));
        string vanilla = Vanilla();
        Check("vanilla: the submarine, the spy and both squadrons lose the same 6 a turn, the two where only a scout watches the same 5; all under detection", vanilla == VanillaExpected, vanilla);

        // ---- the hooks, as Plugin.cs applies them ----
        if (!noFile)
            File.WriteAllText(file, @"{
              ""revealedBy"": { ""land"": ""regular"", ""sea"": ""naval"", ""air"": ""regular"", ""units"": { ""NavalUnit_Corvette"": ""regular"", ""AirUnit_SeaPlane"": ""naval"" } },
              ""navalDetection"": { ""shareOfRegular"": { ""land"": 0, ""sea"": 1, ""air"": 0, ""districts"": 0 },
                                    ""units"": { ""NavalUnit_Hunter"": 9, ""AirUnit_Patrol"": 2, ""NavalUnit_Typo"": 1 }, ""districts"": { ""Extension_Buoy"": 2 } } }");
        int applied = 0;
        foreach (var hook in new[] { typeof(Hk_NavalStealthRule), typeof(Hk_NavalStealthTable), typeof(Hk_NavalStealthPin), typeof(Hk_NavalStealthLabels) })
        {
            var patched = h.CreateClassProcessor(hook).Patch();
            applied += patched?.Count ?? 0;
            Console.WriteLine($"      {hook.Name}: {patched?.Count ?? 0} method(s)");
        }
        Check("the four hook classes patched 9 + 2 + 1 + 2 methods of the game", applied == 14, applied.ToString());
        Check("eleven detection reads were rewritten, in nine methods", log.Any(l => l.Contains("hooked 11 detection reads in 9 methods")), string.Join(" / ", log));
        Check("no warning or error while hooking", !log.Any(l => l.StartsWith("Warning") || l.StartsWith("Error")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        if (noFile)
        {
            Console.WriteLine("--- HOOKED, NO FILE: every rewritten method must still be the game's ---");
            Check("without the file the feature is not live, and the log says why", !NavalStealth.Live && log.Any(l => l.Contains("no " + R.FileName + " in BepInEx/config")), string.Join(" / ", log));
            string same = Vanilla();
            Check("hooked without a file: the same numbers as the unhooked game, through the rewritten methods", same == VanillaExpected, same);
            NavalStealth.Publish(force: true);
            Check("no naval value is published", NavalStealth.Own(0, 1) == 0 && NavalStealth.Against(0, 0) == 0);
            return Finish();
        }

        Console.WriteLine("--- HOOKED, WITH THE FILE ---");
        Check("with the file the feature is live", NavalStealth.Live);
        Check("the file's settings were logged", log.Any(l => l.Contains("revealed by - land regular, sea naval, air regular, 2 unit line(s)") && l.Contains("3 unit and 1 district value(s)")), string.Join(" / ", log));
        // empire 1 in territory 0: regular 6; naval = destroyer 3 (sea: its whole regular value; the scout beside it is land: none)
        //                          + patrol plane 2 (its own value) + buoy 2 (its own value) = 7. Empire 2 is a protected partner.
        ResetStealth();
        Check("regeneration shown: the submarine -7 (naval), the spy -6 (regular), the corvette -6 (its own line: regular), the mixed army -7 (the higher)",
              Regen(subArmy, 0) == -7000 && Regen(spyArmy, 0) == -6000 && Regen(corvetteArmy, 0) == -6000 && Regen(mixedArmy, 0) == -7000,
              $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {Regen(corvetteArmy, 0)} {Regen(mixedArmy, 0)}");
        Check("turns left of 21: submarine 3 (21/7), spy 4 (21/6), corvette 4, mixed 3",
              TurnsLeft(subArmy, 0) == 3 && TurnsLeft(spyArmy, 0) == 4 && TurnsLeft(corvetteArmy, 0) == 4 && TurnsLeft(mixedArmy, 0) == 3,
              $"{TurnsLeft(subArmy, 0)} {TurnsLeft(spyArmy, 0)} {TurnsLeft(corvetteArmy, 0)} {TurnsLeft(mixedArmy, 0)}");
        Check("the countdown the warnings use: submarine 3, spy 4", Exhausts(subArmy, records[0 * E + 1]) == 3 && Exhausts(spyArmy, records[0 * E + 1]) == 4,
              $"{Exhausts(subArmy, records[0 * E + 1])} {Exhausts(spyArmy, records[0 * E + 1])}");
        Check("both are under detection in territory 0; where only a scout watches the spy is and the submarine is NOT",
              UnderDetection(subArmy) && UnderDetection(spyArmy) && UnderDetection(farSpy) && !UnderDetection(farSub),
              $"{UnderDetection(subArmy)} {UnderDetection(spyArmy)} {UnderDetection(farSpy)} {UnderDetection(farSub)}");
        Check("under detection nothing regenerates: turns to full is 'never' for both; the far submarine is full again in 3 turns (9 at 3 a turn)",
              TurnsToFull(subArmy, 0) == int.MaxValue && TurnsToFull(spyArmy, 0) == int.MaxValue && TurnsToFull(farSub, 2) == 3,
              $"{TurnsToFull(subArmy, 0)} {TurnsToFull(spyArmy, 0)} {TurnsToFull(farSub, 2)}");
        Turn();
        Check("THE TURN: the submarine falls 21 -> 14, the spy -> 15, the corvette -> 15, both units of the mixed army -> 14",
              Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) == "14 15 15 14", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy));
        Check("the turn pass itself published the table (no call from the drill): empire 1's naval value in territory 0 is 7",
              NavalStealth.Own(0, 1) == 7000 && NavalStealth.Against(0, 0) == 7000, $"{NavalStealth.Own(0, 1)} {NavalStealth.Against(0, 0)}");
        Check("THE TURN, where only a scout watches: the submarine is not found and REGAINS 3 (21 -> 24), the spy beside it falls to 16",
              Stealth(farSub, farSpy) == "24 16", Stealth(farSub, farSpy));
        Check("THE TURN, squadrons: the seaplanes (found by the naval value, their own line) fall to 14, the bombers to 15",
              Stealth(seaplanes, bombers) == "14 15", Stealth(seaplanes, bombers));
        Turn();
        Check("a second turn: 7, 9, 9, 7", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) == "7 9 9 7", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy));
        Turn(); Turn();
        Check("found, and never below 0: 0, 0, 0, 0", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) == "0 0 0 0", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy));
        // a turn start publishes at once, also within the half second in which the screen's own refresh would wait
        Protect(0, 2, false);
        Turn();
        Check("a turn start right after another publishes anew: the agreement ended, 9 against empire 0", NavalStealth.Against(0, 0) == 9000, NavalStealth.Against(0, 0).ToString());
        Protect(0, 2, true);
        ResetStealth();

        // territory 1: a scout, a destroyer and a buoy under a 1.5 factor. Regular (5 + 1) x 1.5 = 9, naval (3 + 2) x 1.5 = 7.5.
        Check("a territory with a 1.5 detection factor: the spy would lose 9 there, the submarine 7.5 (destroyer 3 + the buoy's fixed 2, both under the factor), the mixed army 9 (there the regular value is the higher)",
              Regen(spyArmy, 1) == -9000 && Regen(subArmy, 1) == -7500 && Regen(mixedArmy, 1) == -9000 && TurnsLeft(spyArmy, 1) == 3 && TurnsLeft(subArmy, 1) == 3,
              $"{Regen(spyArmy, 1)} {Regen(subArmy, 1)} {Regen(mixedArmy, 1)} | {TurnsLeft(spyArmy, 1)} {TurnsLeft(subArmy, 1)}");
        // territory 2: empire 1 has only a scout there. Regular 5, naval 0.
        Check("a territory with a scout only: the spy would lose 5 there, the submarine nothing, ever",
              Regen(spyArmy, 2) == -5000 && Regen(subArmy, 2) >= 0 && TurnsLeft(spyArmy, 2) == 5 && TurnsLeft(subArmy, 2) == int.MaxValue,
              $"{Regen(spyArmy, 2)} {Regen(subArmy, 2)} | {TurnsLeft(spyArmy, 2)} {TurnsLeft(subArmy, 2)}");

        // the agreement ends: empire 2's hunter (naval 9, regular 1) now counts. The regular best is still empire 1's 6.
        Protect(0, 2, false);
        Check("another empire leads the naval value: the submarine -9 (empire 2's hunter), the spy still -6 (empire 1)",
              Regen(subArmy, 0) == -9000 && Regen(spyArmy, 0) == -6000 && TurnsLeft(subArmy, 0) == 3 && Regen(mixedArmy, 0) == -9000,
              $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {TurnsLeft(subArmy, 0)} {Regen(mixedArmy, 0)}");
        NavalStealth.Publish(force: true);
        Check("the table: own naval value per empire in territory 0 is 0, 7, 9; in territory 1 only empire 1's 7.5; in territory 2 nothing",
              NavalStealth.Own(0, 0) == 0 && NavalStealth.Own(0, 1) == 7000 && NavalStealth.Own(0, 2) == 9000
              && NavalStealth.Own(1, 0) == 0 && NavalStealth.Own(1, 1) == 7500 && NavalStealth.Own(1, 2) == 0 && NavalStealth.Against(1, 0) == 7500
              && NavalStealth.Own(2, 0) + NavalStealth.Own(2, 1) + NavalStealth.Own(2, 2) + NavalStealth.Against(2, 0) == 0,
              $"{NavalStealth.Own(0, 0)} {NavalStealth.Own(0, 1)} {NavalStealth.Own(0, 2)} | {NavalStealth.Own(1, 1)} {NavalStealth.Against(1, 0)} | {NavalStealth.Own(2, 1)}");
        Check("the table: the best hostile naval value in territory 0 is 9 against empire 0, 9 against empire 1, 7 against empire 2",
              NavalStealth.Against(0, 0) == 9000 && NavalStealth.Against(0, 1) == 9000 && NavalStealth.Against(0, 2) == 7000,
              $"{NavalStealth.Against(0, 0)} {NavalStealth.Against(0, 1)} {NavalStealth.Against(0, 2)}");
        Protect(0, 2, true);
        NavalStealth.Publish(force: true);
        Check("the agreement back: 7 against empire 0, and an index outside the table is 0",
              NavalStealth.Against(0, 0) == 7000 && NavalStealth.Own(3, 1) == 0 && NavalStealth.Own(0, 3) == 0 && NavalStealth.Against(-1, 0) == 0 && NavalStealth.Own(0, -1) == 0,
              NavalStealth.Against(0, 0).ToString());
        // the screen redraws its pins only when the game's stealth frame moves: a changed table moves it, an equal one does not
        var fSandboxFrame = Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "Frame");
        Func<int> stealthFrame = () => (int)Get(ancillary, "frame");
        fSandboxFrame.SetValue(null, 41);
        Protect(0, 2, false);
        NavalStealth.Publish(force: true);
        int moved = stealthFrame();
        fSandboxFrame.SetValue(null, 42);
        NavalStealth.Publish(force: true);
        int still = stealthFrame();
        Protect(0, 2, true);
        NavalStealth.Publish(force: true);
        Check("a changed table tells the game's stealth data it changed (its frame moves to the sandbox's), an unchanged one does not",
              moved == 41 && still == 41 && stealthFrame() == 42, $"{moved} {still} {stealthFrame()}");
        Check("a name in the file that is no unit of the game would be said: here the game's database is not loaded, so nothing is claimed",
              !log.Any(l => l.Contains("are not units of this game")), string.Join(" / ", log.Where(l => l.Contains("not units"))));

        // an inactive buoy gives nothing: the game counts a district's detection only while its status is None
        var fStatus = Field(buoy.GetType(), "DistrictStatus");
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 1));
        Check("the buoy inactive: the submarine -5 (destroyer 3 + patrol 2)", Regen(subArmy, 0) == -5000, Regen(subArmy, 0).ToString());
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 0));

        // ---- a game that changed is refused whole ----
        var bound = NavalStealth.BoundForTests;
        var turnMethod = bound.Targets.First(m => m.Name == "NewTurnBegin_UpdateStealth");
        var code = PatchProcessor.GetOriginalInstructions(turnMethod);
        Type army = T(SIM + "Army"), squadron = T(SIM + "Squadron");
        Check("the turn pass's two reads are found for an army, then a squadron", Throws(() => NavalStealth.FindSites(code, turnMethod, bound, new[] { army, squadron })) == "");
        string swapped = Throws(() => NavalStealth.FindSites(code, turnMethod, bound, new[] { squadron, army }));
        Check("the same method with the reads expected the other way round is refused", swapped.Contains("detection read 1 is for the type Army, expected the type Squadron"), swapped);
        string fewer = Throws(() => NavalStealth.FindSites(code, turnMethod, bound, new[] { army }));
        Check("... and with one read too many", fewer.Contains("expected no further read"), fewer);
        string more = Throws(() => NavalStealth.FindSites(code, turnMethod, bound, new[] { army, squadron, army }));
        Check("... and with one read too few", more.Contains("2 detection read(s), expected 3"), more);

        // ---- what a read costs while the feature is live (a measurement, not a check: it depends on the machine) ----
        ResetStealth();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        const int rounds = 200000;
        int sum = 0;
        for (int i = 0; i < rounds; i++) sum += NavalStealth.RawAgainst(records[0 * E + 1], subArmy);
        double navalNs = watch.Elapsed.TotalMilliseconds * 1e6 / rounds;
        watch.Restart();
        for (int i = 0; i < rounds; i++) sum += NavalStealth.RawAgainst(records[0 * E + 1], spyArmy);
        double regularNs = watch.Elapsed.TotalMilliseconds * 1e6 / rounds;
        Console.WriteLine(FormattableString.Invariant($"      measured: one read for a submarine {navalNs:F0} ns, for a spy {regularNs:F0} ns (this fixture: 3 empires, 2 hostile armies of 3 units, 1 district, 1 patrol unit in the territory)"));
        if (sum == 0) Console.WriteLine("      (the measured reads returned nothing)");

        // ---- a rewrite that fails later switches the whole feature off, and it stays off ----
        NavalStealth.Settle(new InvalidOperationException("planted by the drill"));
        Check("a failure reported after the feature went live switches it off, with one warning", !NavalStealth.Live && log.Count(l => l.StartsWith("Warning") && l.Contains("switched OFF for this launch")) == 1, string.Join(" / ", log.Where(l => l.StartsWith("Warning"))));
        Check("... and every rewritten method is the game's again: the submarine loses the regular 6", Regen(subArmy, 0) == -6000 && TurnsLeft(subArmy, 0) == 4, $"{Regen(subArmy, 0)} {TurnsLeft(subArmy, 0)}");
        NavalStealth.Settle(null);
        Check("... and a later success does not switch it back on", !NavalStealth.Live);
        return Finish();
    }

    static string Throws(Action a) { try { a(); return ""; } catch (Exception ex) { return ex.Message; } }

    static int Finish()
    {
        Console.WriteLine($"{checks} checks, {fails} failed");
        Console.WriteLine(fails == 0 ? "DRILL PASS" : "DRILL FAIL");
        return fails == 0 ? 0 : 1;
    }
}
