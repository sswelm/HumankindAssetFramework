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
// for a territory, the two warnings of a new turn (through the game's own Notify, into the empire's own list), the
// experience of an infiltration, and the step of an air strike that notes whether the squadron is hidden, with what
// follows when a squadron is found (the message to its owner, the ship that loses its stealth with it).
// What is NOT: the descriptors (the drill's own: a unit's detection and stealth pool, and a copy of the game's
// formula for a territory's detection, since the game's data bundles are not loaded), the unit, district and infrastructure
// definitions (bare objects with a name, in a database object of the game's own class), the world (three tiles), and
// five stubs: an entity registering itself with the sandbox, the refresh callback, the invisible status a stealth
// change sets (for a squadron in an air strike only the status itself: the rest of that method is the game's), the question for that status (answered here by "has any stealth left", which is when the game sets it),
// and the formula that turns an infiltration's detection into experience (it is game data; the detection it is handed
// is what is checked).
// What it cannot show: nothing is drawn. The Intelligence screen's DATA is the game's own code (the round over the
// snapshots, the copy of the detection values, the hand-over that tells the screen to redraw), and so are the methods
// that write the pin's, the popup's and the selected line's labels; the text each label is given is what is checked.
// The popup goes the game's whole way: it fills its request, the answer comes, the game clears the request, the
// labels are written. The game's language files are not there: a sentence is its English default.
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
    static Assembly amplitude, screens;
    static Type T(string full) => firstpass.GetType(full, false) ?? framework.GetType(full, false) ?? dataAsm.GetType(full, false) ?? screens.GetType(full, false) ?? amplitude.GetType(full, true);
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

    static bool striking;   // true: the game's own UpdateStealthStatus runs, for a squadron (an army's also moves it off forbidden ground, which this world does not have)
    public static bool Status(object unitCollection) => striking && unitCollection.GetType().Name == "Squadron";
    public static bool Skip() => false;   // a Harmony prefix: the game's method body does not run
    public static bool Invisible(object __instance, ref bool __result) { __result = Value(__instance, "StealthValue") > 0; return false; }

    // ---- entities, through the game's own allocator ----
    static ulong nextId = 1000;
    static object New(string type)
    {
        object e = tController.GetMethod("AllocateSimulationEntity").MakeGenericMethod(T(SIM + type)).Invoke(null, null);
        // the id the sandbox would hand out (its registration is stubbed): the engine's reference lists are keyed by it
        var guid = AccessTools.Field(e.GetType(), "GUID");   // the world's constants have none
        guid?.SetValue(e, Activator.CreateInstance(guid.FieldType, new object[] { nextId }));   // the detectors' rolls are told apart by this one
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
    const int E = 3, TERRITORIES = 4;
    static object[] empires = new object[E], territories = new object[TERRITORIES], records = new object[TERRITORIES * E];
    static readonly Dictionary<string, object> definitions = new Dictionary<string, object>();
    static object[,] embassy = new object[E, E];   // [of, toward]
    static object subArmy, spyArmy, corvetteArmy, mixedArmy, buoy, farSub, farSpy, seaplanes, bombers;
    static object missileBoat, missiles;   // a submarine with a squadron of missiles aboard, where only a scout watches
    static object ghost, phantom, balloon; // found by the air value: a squadron, one found by the higher of naval and air, and an army
    static object wing;                    // two aircraft found by the air value, of which one strikes
    static object cruiseBoat, cruise;      // a submarine with missiles aboard that the air value finds
    static object city;                    // empire 1's, every territory belongs to it
    static object lone, loneWing;          // a submarine and seaplanes where the regular detection is 0 and a fixed naval value is all there is
    static object register;                // the sandbox's register of entities by id
    static object snapshot; static Type tSnapshots;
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
    static void ResetStealth() => SetStealth(21000);
    static void SetStealth(int raw)
    {
        foreach (var u in hiddenUnits)
            u.GetType().GetMethod("SetEditablePropertyValue", new[] { typeof(string), tFixed }).Invoke(u, new[] { "StealthValue", FP(raw) });
        Refresh();
    }
    static void SetOne(object unit, int raw)
    {
        unit.GetType().GetMethod("SetEditablePropertyValue", new[] { typeof(string), tFixed }).Invoke(unit, new[] { "StealthValue", FP(raw) });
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
            Descriptor("GameEffect_DistrictStatus_None", "District"), Descriptor("Effect_Unit_Bombarding", "Unit"),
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

        // three tiles: tile 0 in territory 0, tile 1 in territory 2, tile 2 in territory 3; no district on any
        var tWorld = T(SIM + "World");
        object world = FormatterServices.GetUninitializedObject(tWorld);
        var fTiles = Field(tWorld, "TileInfo");
        object tiles = Activator.CreateInstance(fTiles.FieldType);
        var tTile = fTiles.FieldType.GetGenericArguments()[0];
        var tileData = Array.CreateInstance(tTile, 3);
        for (int i = 0; i < 3; i++)
        {
            object tile = Activator.CreateInstance(tTile);
            Field(tTile, "TerritoryIndex").SetValue(tile, (short)(i == 0 ? 0 : i + 1));
            tileData.SetValue(tile, i);
        }
        Field(fTiles.FieldType, "Data").SetValue(tiles, tileData);
        fTiles.SetValue(world, tiles);
        Field(sandbox, "World").SetValue(null, world);
        var maps = tWorld.GetNestedType("Maps", ALL);
        var fDistricts = Field(maps, "DistrictMap");
        fDistricts.SetValue(null, Array.CreateInstance(fDistricts.FieldType.GetElementType(), 3));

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

        // TERRITORY 3 - empire 1: a patrol plane alone (regular 0; naval 2 by the file)
        AddTo(records[3 * E + 1], "SquadronsOnTerritory", Unit("AirUnitDefinition", "AirUnit_Patrol", "U_Patrol"));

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
        // ... and there a submarine with missiles aboard (an air unit with no line of its own: found by the regular value)
        missileBoat = Collection("Army", "Armies", 0, 1, new[] { Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub") });
        missiles = Collection("Squadron", "Squadrons", 0, 1, new[] { Hidden("AirUnitDefinition", "AirUnit_Missile", "U_Sub") });
        Aboard(true);
        lone = Collection("Army", "Armies", 0, 2, new[] { Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub") });
        loneWing = Collection("Squadron", "Squadrons", 0, 2, new[] { Hidden("AirUnitDefinition", "AirUnit_SeaPlane", "U_Sub") });
        ghost = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Ghost", "U_Sub"));
        phantom = Collection("Squadron", "Squadrons", 0, 1, new[] { Hidden("AirUnitDefinition", "AirUnit_Phantom", "U_Sub") });
        balloon = Army(0, Hidden("LandUnitDefinition", "LandUnit_Balloon", "U_Sub"));
        wing = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Ghost", "U_Sub"), Hidden("AirUnitDefinition", "AirUnit_Ghost", "U_Sub"));
        cruiseBoat = Army(0, Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub"));
        cruise = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Cruise", "U_Sub"));
        Point(cruiseBoat, "DependentSquadron", cruise);
        Point(cruise, "AircraftCarrierArmy", cruiseBoat);
        foreach (var name in new[] { "Infrastructure_Radar1", "Infrastructure_Radar2", "Infrastructure_Listening", "Infrastructure_Plain" }) Definition("SettlementImprovementDefinition", name);
        BuildServices();
        Protect(0, 2, true);   // empire 0 and empire 2 have an agreement: 2's detection does not count against 0
        ResetStealth();
    }
    // what the warnings and the infiltration ask for: the register of entities, the list of relations, a scenario
    // controller that is not editing, every empire's notification list, and an owner (empire 1) for every territory
    static object relations;
    static void BuildServices()
    {
        var sandbox = T("Amplitude.Mercury.Sandbox.Sandbox");
        register = Activator.CreateInstance(Field(sandbox, "SimulationEntityRepository").FieldType, true);
        Field(sandbox, "SimulationEntityRepository").SetValue(null, register);
        foreach (var (_, collection) in Named()) Call(register, "RegisterSimulationEntity", collection);
        foreach (var striker in new[] { wing, cruise, cruiseBoat }.Concat(hiddenUnits)) Call(register, "RegisterSimulationEntity", striker);   // a strike names its units by id
        var tDiplomacy = Field(sandbox, "DiplomaticAncillary").FieldType;
        relations = FormatterServices.GetUninitializedObject(tDiplomacy);
        // the game's order: 0-1, 0-2, 1-2
        Func<int, int, object> between = (i, j) => ((Array)Get(empires[i], "DiplomaticRelationByOtherEmpireIndex")).GetValue(j);
        Set(relations, "DiplomaticRelations", CastArray(new[] { between(0, 1), between(0, 2), between(1, 2) }, T(SIM + "DiplomaticRelation")));
        Field(sandbox, "DiplomaticAncillary").SetValue(null, relations);
        Field(sandbox, "ScenarioController").SetValue(null, FormatterServices.GetUninitializedObject(Field(sandbox, "ScenarioController").FieldType));
        var fMail = Field(empires[0].GetType(), "DepartmentOfCommunication");
        for (int i = 0; i < E; i++) Set(empires[i], "DepartmentOfCommunication", Activator.CreateInstance(fMail.FieldType, new[] { empires[i] }));
        var priorities = (IDictionary)Field(fMail.FieldType, "notificationPriorityByNotificationType").GetValue(null);
        foreach (var name in new[] { "StealthActivityNotificationData", "StealthSoonOutOfStealthNotificationData", "StealthCollectionRevealedNotificationData" })
        {
            var data = firstpass.GetTypes().Single(t => t.Name == name);
            if (!priorities.Contains(data)) priorities.Add(data, Activator.CreateInstance(priorities.GetType().GetGenericArguments()[1]));
        }
        city = New("Settlement");
        Point(city, "Empire", empires[1]);
        object centre = New("District");
        Point(centre, "Settlement", city);
        foreach (var t in territories) Point(t, "AdministrativeDistrict", centre);
    }
    // one family of the city's infrastructure with these steps built, in the game's own list
    static void Build(string family, params string[] steps)
    {
        object families = Get(city, "SettlementImprovements");
        object row = Activator.CreateInstance(families.GetType().GetGenericArguments()[0]);
        var built = (IList)Activator.CreateInstance(Field(row.GetType(), "BuiltImprovements").FieldType);
        foreach (var step in steps) built.Add(definitions[step]);
        Set(row, "Family", SS(family)); Set(row, "BuiltImprovements", built);
        Call(families, "Add", row);
    }
    static int Own(int territory, int empire) => NavalStealth.Own(R.NavalValue, territory, empire);
    static int Against(int territory, int empire) => NavalStealth.Against(R.NavalValue, territory, empire);
    static int OwnAir(int territory, int empire) => NavalStealth.Own(R.AirValue, territory, empire);
    static int AgainstAir(int territory, int empire) => NavalStealth.Against(R.AirValue, territory, empire);
    static IEnumerable<(string, object)> Named() => new[]
    {
        ("sub", subArmy), ("spy", spyArmy), ("corvette", corvetteArmy), ("mixed", mixedArmy), ("farSub", farSub), ("farSpy", farSpy),
        ("missileBoat", missileBoat), ("lone", lone), ("seaplanes", seaplanes), ("bombers", bombers), ("missiles", missiles), ("loneWing", loneWing),
        ("ghost", ghost), ("phantom", phantom), ("balloon", balloon),
    };
    static void Pass(string name)
    {
        var m = tAncillary.GetMethod(name, ALL);
        m.Invoke(ancillary, new object[] { Activator.CreateInstance(m.GetParameters()[0].ParameterType), "drill" });
    }
    static List<object> Mail(int empire, string dataType)
    {
        var list = (IList)Get(Get(empires[empire], "DepartmentOfCommunication"), "Notifications");
        var found = list.Cast<object>().Select(n => Get(n, "Data")).Where(d => d.GetType().Name == dataType).ToList();
        list.Clear();
        return found;
    }
    // the warning to the OWNER of a territory with this hidden army in it: "territory:turns left"
    static string Activity(params (int territory, object army)[] where)
    {
        ResetStealth();
        foreach (var t in territories) { Set(t, "IsUnderStealthActivity", false); Call(Get(t, "Armies"), "RemoveAll"); }
        foreach (var (t, army) in where) AddTo(territories[t], "Armies", army);
        Pass("NewTurnBegin_SendNotificationForStealthActivity");
        return string.Join(" ", Mail(1, "StealthActivityNotificationData").Select(d => Get(d, "TerritoryIndex") + ":" + Get(d, "TurnCountdown")));
    }
    // the warning to the hidden army's OWN empire, one turn before it is found, with this much stealth left
    static string Soon(int stealthRaw)
    {
        SetStealth(stealthRaw);
        Pass("NewTurnBegin_SendNotificationForArmiesWillBeRevealedSoon");
        var ids = Mail(0, "StealthSoonOutOfStealthNotificationData").Select(d => Get(d, "CollectionGUID").ToString()).ToList();
        ResetStealth();
        return string.Join(" ", Named().Where(n => ids.Contains(Id(n.Item2).ToString())).Select(n => n.Item1));
    }
    const string Revealed = "StealthCollectionRevealedNotificationData";
    static object Id(object entity) => Get(entity, "GUID");
    // the detection an infiltration's experience is computed from, for this army on this tile
    static int handed;
    public static bool Experience(object variableValues) { handed = Raw(((Array)variableValues).GetValue(1)); return false; }
    static int Infiltration(object army, int tile)
    {
        handed = -1;
        var m = T(SIM + "AgentAncillary").GetMethod("GiveInfiltrationExperienceGainFor", ALL);
        object info = Activator.CreateInstance(m.GetParameters()[0].ParameterType.GetElementType());
        Set(info, "InfiltrationType", Enum.Parse(Field(info.GetType(), "InfiltrationType").FieldType, "ExploitDistrict"));
        Set(info, "ArmyGUID", Id(army));
        Set(info, "TileIndex", tile);
        m.Invoke(null, new[] { info });
        return handed;
    }
    // the four reads outside the turn itself: both warnings (the second one for armies and for squadrons) and the experience
    static string Warnings() =>
        $"owner {Activity((0, subArmy), (2, farSub), (3, lone))} / {Activity((0, spyArmy), (2, farSpy))} / {Activity((0, balloon))} | soon at 7: {Soon(7000)} | soon at 5: {Soon(5000)} | soon at 2: {Soon(2000)}" +
        $" | infiltration {Infiltration(subArmy, 0)} {Infiltration(spyArmy, 0)} {Infiltration(farSub, 1)} {Infiltration(farSpy, 1)} {Infiltration(lone, 2)} {Infiltration(balloon, 0)}";
    // regular detection: 6 in territory 0, 5 in territory 2, 0 in territory 3
    const string WarningsVanilla = "owner 0:4 2:5 / 0:4 2:5 / 0:4 | soon at 7:  | soon at 5: sub spy corvette mixed farSub farSpy missileBoat seaplanes bombers missiles ghost phantom balloon | soon at 2: sub spy corvette mixed farSub farSpy missileBoat seaplanes bombers missiles ghost phantom balloon | infiltration 6000 6000 5000 5000 0 6000";
    // with the file: naval 7 in territory 0, 0 in territory 2, 2 in territory 3; air 8, 3 and 1
    const string WarningsNaval = "owner 0:3 3:11 / 0:4 2:5 / 0:3 | soon at 7: sub mixed seaplanes ghost balloon | soon at 5: sub spy corvette mixed farSpy seaplanes bombers ghost balloon | soon at 2: sub spy corvette mixed farSpy lone seaplanes bombers loneWing ghost phantom balloon | infiltration 7000 6000 0 5000 2000 8000";

    // ---- an air strike: the game's own AirStrike.IncludeAttackerParticipant ----
    static object ItemOf(object collection, int i) => collection.GetType().GetMethod("get_Item", new[] { typeof(int) }).Invoke(collection, new object[] { i });
    static object UnitOf(object collection, int i) => ItemOf(Get(collection, "Units"), i);
    static int mapRow;
    static void BuildStrikes()
    {
        object world = Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "World").GetValue(null);
        var f = Field(world.GetType(), "SquadronInfo");
        object rows = Activator.CreateInstance(f.FieldType, 16);
        var row = f.FieldType.GetProperty("Item", ALL);
        int at = mapRow = (int)Call(rows, "Allocate");   // one row, shared: only its lock and its list of aircraft on the map (none) are touched
        object info = row.GetValue(rows, new object[] { at });
        Set(info, "AirUnitIndexes", new int[0]);
        row.SetValue(rows, info, new object[] { at });
        f.SetValue(world, rows);
    }
    // The squadron strikes with n consecutive units. Report whether it was seen and each unit's remaining stealth.
    static string Strike(object squadron, int tile, int n = 1, int first = 0)
    {
        object strike = StrikeOf(squadron, tile, n, first);
        int units = (int)Get(squadron, "Units").GetType().GetProperty("Count").GetValue(Get(squadron, "Units"), null);
        return ((bool)Get(strike, "IsInvisible") ? "hidden " : "seen ") + string.Join("+", Enumerable.Range(0, units).Select(i => Stealth(UnitOf(squadron, i))));
    }
    // The report of a strike, made by the game's own AirStrike.Begin when anti-air fires (what the fire does is left out: the
    // one that fires is no unit and no district here), or not made because there is none.
    static string Report(object squadron, int tile, bool antiAir = true)
    {
        object strike = StrikeOf(squadron, tile, 1, 0);
        var fGroup = Field(strike.GetType(), "DefenderGroup");
        object group = Activator.CreateInstance(fGroup.FieldType, Enum.Parse(T("Amplitude.Mercury.Interop.BattleGroupRoleType"), "Defender"));
        fGroup.SetValue(strike, group);
        if (antiAir) ((IList)Get(group, "GroundToAirEntities")).Add(corvetteArmy);
        var begin = strike.GetType().GetMethod("Begin", ALL);
        var state = begin.GetParameters()[1].ParameterType;
        foreach (string next in new[] { "DogfightResolution", "Return" })   // the second must leave the report alone
            begin.Invoke(null, new[] { strike, Enum.Parse(state, "Preparation"), Enum.Parse(state, next) });
        int at = (int)Get(strike, "BombardmentAftermathIndex");
        if (at < 0) return "no report";
        object pool = Get(reports, "BombardmentAftermathInfo"), report = pool.GetType().GetProperty("Item").GetValue(pool, new object[] { at });
        return ((bool)Get(report, "IsStealthy") ? "anonymous" : "named") + (Equals(Get(report, "StrikerEmpireIndex"), 0) && Equals(Get(report, "TileIndex"), tile) ? "" : " (and its other entries are lost)");
    }
    static object reports;
    static void BuildReports(Harmony h)
    {
        var f = Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "BombardmentAftermathManager");
        f.SetValue(null, reports = Activator.CreateInstance(f.FieldType, true));
        var helper = T(SIM + "BombardmentHelper");
        foreach (var part in new[] { "FillWorldDogfightAftermathInfoBefore", "FillWorldDogfightAftermathInfoAfter", "ComputeWorldDogfightAftermathResults" })
            h.Patch(helper.GetMethod(part, ALL), prefix: Stub(nameof(Skip)));
        foreach (var part in new[] { "ReportDogfightDamages", "ReportAirStrikeReturn" })
            h.Patch(T(SIM + "AirStrike").GetMethod(part, ALL), prefix: Stub(nameof(Skip)));
    }
    static ulong strikeId;   // 0 = the next free id, as in the game
    static object StrikeOf(object squadron, int tile, int n, int first)
    {
        var tStrike = T(SIM + "AirStrike");
        object strike = Activator.CreateInstance(tStrike, true);
        Set(strike, "PositionTileIndex", tile);
        var fId = Field(tStrike, "GUID");   // the sandbox gives a strike its id before the attackers are in it
        fId.SetValue(strike, Activator.CreateInstance(fId.FieldType, new object[] { strikeId != 0 ? strikeId : nextId++ }));
        var fGroup = Field(tStrike, "AttackerGroup");
        object group = Activator.CreateInstance(fGroup.FieldType, Enum.Parse(T("Amplitude.Mercury.Interop.BattleGroupRoleType"), "Attacker"));
        fGroup.SetValue(strike, group);
        var ids = Array.CreateInstance(Id(squadron).GetType(), n);
        for (int i = 0; i < n; i++) ids.SetValue(Id(UnitOf(squadron, first + i)), i);
        Set(squadron, "PoolAllocationIndex", mapRow);
        Set(squadron, "LastStealthValue", FP(Value(squadron, "StealthValue")));   // as the game leaves it at the last change
        striking = true;
        try { tStrike.GetMethod("IncludeAttackerParticipant", ALL).Invoke(strike, new[] { squadron, ids, group }); }
        finally { striking = false; }
        return strike;
    }

    // ---- the hint under the cursor: the game's own MouseMarkersWindow+BaseArmyCursorClient.Refresh ----
    static object cursor, presentationArmy, hintClient;
    static int hintTerritory;
    static readonly List<string> hint = new List<string>();
    sealed class HintDone : Exception { }
    public static bool HintTerritory(ref int __result) { __result = hintTerritory; return false; }
    public static bool Yes(ref bool __result) { __result = true; return false; }
    public static bool HintArmy(ref object __result) { __result = presentationArmy; return false; }
    public static bool HintName(ref string __result) { __result = "there"; return false; }
    public static bool HintStat(object value, bool appendSymbol, ref string __result)
    {
        __result = (Raw(value) / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        hint.Add(__result);
        if (appendSymbol) __result += " [StealthDetection]";
        return false;
    }
    public static bool HintTurns(int duration, ref string __result) { hint.Add(duration + " turns"); __result = ""; return false; }
    static bool hinting; static object localizer;
    public static bool HintText(ref object __result)
    {
        if (hinting) throw new HintDone();   // everything the hint says has been computed: the text itself needs the game's language files
        __result = localizer;
        return false;
    }
    public static bool English(string defaultValue, ref string __result) { __result = defaultValue; return false; }
    static HarmonyMethod Stub(string name) => new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(name));
    static void BuildHint(Harmony h)
    {
        var tWindow = T("Amplitude.Mercury.UI.MouseMarkersWindow+BaseArmyCursorClient");
        var tPresentation = T("Amplitude.Mercury.Presentation.Presentation");
        cursor = FormatterServices.GetUninitializedObject(T("Amplitude.Mercury.Presentation.ArmyMoveCursor"));
        var fParam = Field(cursor.GetType(), "LastArmyActionParam");
        object param = fParam.GetValue(cursor);
        Set(param, "ArmyActionAtPosition", Enum.Parse(Field(param.GetType(), "ArmyActionAtPosition").FieldType, "Move"));
        fParam.SetValue(cursor, param);
        foreach (var controller in new[] { "PresentationCursorController", "PresentationVisibilityController", "PresentationEntityFactoryController" })
            Field(tPresentation, controller).SetValue(null, FormatterServices.GetUninitializedObject(Field(tPresentation, controller).FieldType));
        Set(Field(tPresentation, "PresentationCursorController").GetValue(null), "CurrentCursor", cursor);
        presentationArmy = FormatterServices.GetUninitializedObject(T("Amplitude.Mercury.Presentation.PresentationArmy"));
        hintClient = FormatterServices.GetUninitializedObject(tWindow);
        // nothing is wrong with the move, so no failure text is asked for: one empty translator, as the game keeps them
        var tFailures = T("Amplitude.Mercury.UI.Helpers.FailureUtils");
        var tAction = Field(param.GetType(), "ArmyActionAtPosition").FieldType;
        var translator = Activator.CreateInstance(tFailures.GetNestedType("FailureTranslator`1", ALL).MakeGenericType(tAction), new object[] { null, null });
        ((IDictionary)Field(tFailures, "workerPerFlagType").GetValue(null))[tAction] = translator;
        object game = FormatterServices.GetUninitializedObject(T("Amplitude.Mercury.Interop.GameSnapshot"));
        var tData = Field(game.GetType(), "data").FieldType.GetElementType();
        Set(game, "data", CastArray(new[] { FormatterServices.GetUninitializedObject(tData) }, tData));   // read at index 0
        Field(tSnapshots, "GameSnapshot").SetValue(null, game);
        var utils = T("Amplitude.Mercury.UI.Utils");
        foreach (var helper in new[] { "GameUtils", "FormatUtils", "TextUtils" })
            Field(utils, helper).SetValue(null, FormatterServices.GetUninitializedObject(Field(utils, helper).FieldType));
        h.Patch(AccessTools.Method(tData, "GetTerritoryIndexAt", new[] { typeof(int) }), prefix: Stub(nameof(HintTerritory)));
        h.Patch(AccessTools.Method(Field(tPresentation, "PresentationVisibilityController").FieldType, "IsTileExplored", new[] { typeof(int) }), prefix: Stub(nameof(Yes)));
        h.Patch(AccessTools.Method(Field(tPresentation, "PresentationEntityFactoryController").FieldType, "GetArmy", new[] { typeof(ulong) }), prefix: Stub(nameof(HintArmy)));
        h.Patch(Field(utils, "GameUtils").FieldType.GetMethods(ALL).Single(m => m.Name == "GetTerritoryName" && m.GetParameters()[0].ParameterType == typeof(int)), prefix: Stub(nameof(HintName)));
        h.Patch(Field(utils, "FormatUtils").FieldType.GetMethods(ALL).Single(m => m.Name == "FormatMilitaryStat" && m.GetParameters().Length == 3 && m.GetParameters()[1].ParameterType == tFixed), prefix: Stub(nameof(HintStat)));
        h.Patch(AccessTools.Method(Field(utils, "FormatUtils").FieldType, "FormatDuration", new[] { typeof(int), typeof(bool) }), prefix: Stub(nameof(HintTurns)));
        h.Patch(AccessTools.Method(Field(utils, "TextUtils").FieldType, "StartLocalize", new[] { typeof(string), typeof(int) }), prefix: Stub(nameof(HintText)));
        h.Patch(AccessTools.Method(Field(utils, "TextUtils").FieldType, "StartLocalize", new[] { typeof(string) }), prefix: Stub(nameof(HintText)));
        BuildLabels(h, utils);
    }

    // ---- the three widgets that show a territory's detection: the game's objects, their labels empty, nothing drawn ----
    static object pin, popup, selectedLine;
    static object Bare(Type t) => FormatterServices.GetUninitializedObject(t);
    static object Fill(object widget, params string[] members)
    {
        foreach (var m in members) Set(widget, m, Bare(Field(widget.GetType(), m).FieldType));
        return widget;
    }
    static string Text(object widget, string label) { object l = Get(widget, label); return (string)l.GetType().GetProperty("Text").GetValue(l, null); }
    static void BuildLabels(Harmony h, Type utils)
    {
        localizer = Activator.CreateInstance(AccessTools.Method(Field(utils, "TextUtils").FieldType, "StartLocalize", new[] { typeof(string) }).DeclaringType.GetNestedType("LocalizationWorker", ALL)
                                             ?? firstpass.GetTypes().Single(t => t.Name == "LocalizationWorker"));
        h.Patch(AccessTools.Method(localizer.GetType(), "Translate", new[] { typeof(string) }), prefix: Stub(nameof(English)));

        pin = Fill(Bare(T("Amplitude.Mercury.UI.TerritoryStealthDetectionPin_Core")), "toggleLabel", "toggleBackground", "toggle", "selectedShowable");
        h.Patch(Field(utils, "GameUtils").FieldType.GetMethods(ALL).Single(m => m.Name == "FillEmpireGradient" && m.GetParameters().Length == 3), prefix: Stub(nameof(Skip)));
        h.Patch(AccessTools.PropertyGetter(Get(pin, "toggleBackground").GetType(), "OuterBorderGradient"), prefix: Stub(nameof(Skip)));
        h.Patch(AccessTools.PropertySetter(Get(pin, "toggle").GetType(), "State"), prefix: Stub(nameof(Skip)));
        Fill(Get(pin, "toggle"), "UITransform");
        h.Patch(AccessTools.PropertySetter(Get(Get(pin, "toggle"), "UITransform").GetType(), "InteractiveSelf"), prefix: Stub(nameof(Skip)));
        h.Patch(AccessTools.Method(Get(pin, "selectedShowable").GetType(), "UpdateVisibility", new[] { typeof(bool), typeof(bool) }), prefix: Stub(nameof(Skip)));

        popup = Fill(Bare(T("Amplitude.Mercury.UI.Tooltips.StealthTerritoryDetectionDetailsTooltipBrick")), "hostileDetectionValueLabel", "hostileDetectionValueDescription", "myDetectionValueValueLabel", "allDetectionDescription");
        foreach (var line in PopupLines) DressAsInTheGame(Get(popup, line));
        h.Patch(AccessTools.PropertySetter(GameBinding.UiTransform, "VisibleSelf"), prefix: Stub(nameof(SetVisible)));
        Set(popup, "allDetectionItems", Array.CreateInstance(Field(popup.GetType(), "allDetectionItems").FieldType.GetElementType(), 0));
        Set(popup, "requestsPool", Activator.CreateInstance(Field(popup.GetType(), "requestsPool").FieldType));

        selectedLine = Fill(Bare(T("Amplitude.Mercury.UI.AllMilitaryForcesStealthLayerWindow_SelectedTerritory")), "territoryCityShield", "territoryCampShield", "territoryEmptyShield", "territoryNameLabel", "territoryStealthDetectionLabel");
        foreach (var shield in new[] { "territoryCityShield", "territoryCampShield" }) Fill(Get(selectedLine, shield), "UITransform");
    }
    // the popup's two number lines as their prefab has them: letters of 22, a margin of 28 on the right and the detection sign,
    // a picture of its own, in it
    static readonly string[] PopupLines = { "hostileDetectionValueLabel", "myDetectionValueValueLabel" };
    static void DressAsInTheGame(object line)
    {
        Set(line, "fontSize", 22u);
        object margins = Get(line, "margins"); Set(margins, "Right", 28f); Set(line, "margins", margins);
        Fill(line, "UITransform");
        object box = Get(line, "UITransform"), sign = Bare(box.GetType()), children = Get(box, "children");
        Set(sign, "visibleSelf", true);
        var data = Array.CreateInstance(box.GetType(), 4); data.SetValue(sign, 0);   // room for more than there is, as the game's list
        Set(children, "Data", data); Set(children, "Count", 1); Set(box, "children", children);
    }
    public static bool SetVisible(object __instance, bool value) { Set(__instance, "visibleSelf", value); return false; }
    // margin on the right, widest, smallest letter, is the sign there: one text when both lines have the same
    static string Lines() => string.Join(" & ", PopupLines.Select(name =>
    {
        object line = Get(popup, name), first = ((Array)Get(Get(Get(line, "UITransform"), "children"), "Data")).GetValue(0);
        return FormattableString.Invariant($"{Get(Get(line, "margins"), "Right")} {Get(line, "autoAdjustWidthMax")} {Get(line, "autoAdjustFontSizeMin")} {((bool)Get(first, "visibleSelf") ? "sign" : "no sign")}");
    }).Distinct());
    const string LinesOfTheGame = "28 0 0 sign", LinesWithRoom = "0 344 14 no sign";
    static object ScreenData() => snapshot.GetType().GetProperty("PresentationData").GetValue(snapshot, null);
    // the round pin of a territory, for a regular value of 6: what its label says after the game refreshed it
    static string Pin(int territory, bool against, int player)
    {
        object data = ScreenData();
        int was = (int)Get(data, "LocalEmpireIndex");
        Set(data, "ShowDetectionAgainstPlayer", against); Set(data, "LocalEmpireIndex", player);
        Set(pin, "territoryIndex", territory);
        object row = Activator.CreateInstance(T("Amplitude.Mercury.Interop.StealthPerTerritoryInfo").GetNestedType("StealthTerritoryInfo", ALL));
        Set(row, "DetectionForTerritory", FP(6000));
        try { Call(pin, "RefreshToggle", row, -1); }
        finally { Set(data, "LocalEmpireIndex", was); }
        return Text(pin, "toggleLabel").Replace("\n", "/");
    }
    static string SelectedLine(int territory, int player)
    {
        object data = ScreenData();
        int was = (int)Get(data, "LocalEmpireIndex"), selected = (int)Get(data, "SelectedTerritoryIndex");
        Set(data, "LocalEmpireIndex", player); Set(data, "SelectedTerritoryIndex", territory);
        object info = Activator.CreateInstance(T("Amplitude.Mercury.Interop.TerritoryInfo"));
        Set(info, "TerritoryIndex", Convert.ChangeType(territory, Field(info.GetType(), "TerritoryIndex").FieldType));
        try { Call(selectedLine, "RefreshSelectedTerritory", data, info); }
        finally { Set(data, "LocalEmpireIndex", was); Set(data, "SelectedTerritoryIndex", selected); }
        return Text(selectedLine, "territoryStealthDetectionLabel");
    }
    // the pin's popup, the game's whole way: asked for a territory, answered (regular: hostile 0, own 4), the request
    // cleared by the game, the labels written. askedAgain: another popup object asks in between
    static string about;
    static string Popup(int territory, int player, bool otherPopupAsks = false)
    {
        object game = Field(tSnapshots, "GameSnapshot").GetValue(null);
        object data = game.GetType().GetProperty("PresentationData").GetValue(game, null);
        object local = Get(data, "LocalEmpireInfo");
        Set(local, "EmpireIndex", Convert.ChangeType(player, Field(local.GetType(), "EmpireIndex").FieldType));
        Set(data, "LocalEmpireInfo", local);
        object target = Activator.CreateInstance(pin.GetType().GetNestedType("TooltipTarget", ALL));
        Set(target, "TerritoryIndex", (short)territory);
        object request = Activator.CreateInstance(T("Amplitude.Mercury.Interop.StealthTerritoryDetectionDetailsRequest"));
        if (!(bool)Call(popup, "TryBindRequest", "", target, null, request)) return "not asked";
        if (otherPopupAsks)
        {
            Set(target, "TerritoryIndex", (short)2);
            Call(Bare(popup.GetType()), "TryBindRequest", "", target, null, Activator.CreateInstance(request.GetType()));
        }
        Set(request, "HostileDetection", FP(0)); Set(request, "EmpireDetection", FP(4000));
        object operation = Activator.CreateInstance(T("Amplitude.Mercury.UI.Tooltips.RequestTooltipAsyncOperation"), new object[] { new Action<object>(o => { }) });
        Set(operation, "currentRequest", request);
        MethodInfo completed = null;
        for (var t = popup.GetType(); t != null && completed == null; t = t.BaseType) completed = t.GetMethod("OnRequestTooltipAsyncOperationCompleted", ALL | BindingFlags.DeclaredOnly);
        completed.Invoke(popup, new[] { operation });
        if ((int)Get(request, "TerritoryIndex") != -1) throw new InvalidOperationException("the game no longer clears the popup's request before it fills the labels: the drill's order is not the game's");
        about = Text(popup, "allDetectionDescription");
        return Text(popup, "hostileDetectionValueLabel") + " | " + Text(popup, "myDetectionValueValueLabel");
    }
    const string NoOther = "No other Empire is providing [StealthDetection] Detection.";
    // what the hint says when this army (with its 21 stealth) is given a move into that territory
    static string Hint(object army, int territory)
    {
        hint.Clear();
        hintTerritory = territory;
        Set(cursor, "selectedArmyGuid", Id(army));
        var fInfo = Field(presentationArmy.GetType(), "ArmyInfo");
        object info = fInfo.GetValue(presentationArmy);
        Set(info, "IsInvisible", true);
        Set(info, "StealthValue", FP(Value(army, "StealthValue")));
        fInfo.SetValue(presentationArmy, info);
        hinting = true;
        try { hintClient.GetType().GetMethod("Refresh", ALL | BindingFlags.DeclaredOnly).Invoke(hintClient, new object[] { new System.Text.StringBuilder() }); }
        catch (TargetInvocationException ex) when (ex.InnerException is HintDone) { }
        finally { hinting = false; }
        return hint.Count == 0 ? "-" : string.Join(" ", hint);
    }
    // into territory 0 (a scout, a destroyer, a buoy, a patrol plane), 2 (a scout) and 3 (a patrol plane)
    static string Hints() => string.Join(" | ", new[] { ("sub", subArmy), ("spy", spyArmy), ("corvette", corvetteArmy), ("mixed", mixedArmy), ("balloon", balloon) }
        .Select(a => $"{a.Item1}: {Hint(a.Item2, 0)}, {Hint(a.Item2, 2)}, {Hint(a.Item2, 3)}"));
    const string HintsVanilla = "sub: 6 4 turns, 5 5 turns, - | spy: 6 4 turns, 5 5 turns, - | corvette: 6 4 turns, 5 5 turns, - | mixed: 6 4 turns, 5 5 turns, - | balloon: 6 4 turns, 5 5 turns, -";
    const string HintsNaval = "sub: 7 3 turns, -, 2 11 turns | spy: 6 4 turns, 5 5 turns, - | corvette: 6 4 turns, 5 5 turns, - | mixed: 7 3 turns, 5 5 turns, 2 11 turns | balloon: 8 3 turns, 3 7 turns, 1 21 turns";

    static void Aboard(bool on)
    {
        Point(missileBoat, "DependentSquadron", on ? missiles : null);
        Point(missiles, "AircraftCarrierArmy", on ? missileBoat : null);
    }

    // ---- the screen's data: the game's own round over its snapshots, with the detection screen's the only one in it ----
    static void BuildScreen()
    {
        var sandbox = T("Amplitude.Mercury.Sandbox.Sandbox");
        object world = Field(sandbox, "World").GetValue(null);
        Set(world, "Territories", CastArray(territories, T(SIM + "Territory")));
        var manager = T("Amplitude.Mercury.Sandbox.SandboxManager");
        object running = FormatterServices.GetUninitializedObject(sandbox);   // LocalEmpireIndex 0: empire 0 is the player
        Field(manager, "Sandbox").SetValue(null, running);
        tSnapshots = T("Amplitude.Mercury.Interop.Snapshots");
        snapshot = Activator.CreateInstance(T("Amplitude.Mercury.Interop.StealthCursorSnapshot"), true);
        Field(tSnapshots, "StealthCursorSnapshot").SetValue(null, snapshot);
        var list = Array.CreateInstance(T("Amplitude.Mercury.Interop.Snapshot"), 1);
        list.SetValue(snapshot, 0);
        Field(tSnapshots, "snapshots").SetValue(null, list);
        snapshot.GetType().BaseType.BaseType.GetMethod("InitializeOnLoad", ALL | BindingFlags.DeclaredOnly).Invoke(snapshot, null);
    }
    // one round of the game's synchronization at a simulation frame, then the main thread's side of it: true = the
    // screen was told that its data changed (which is what makes it redraw)
    static bool Round(int frame)
    {
        Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "Frame").SetValue(null, frame);
        long before = (long)Get(snapshot, "PresentationSynchronizeCount");
        tSnapshots.GetMethod("Synchronize", ALL).Invoke(null, null);
        tSnapshots.GetMethod("Present", ALL).Invoke(null, null);
        return (long)Get(snapshot, "PresentationSynchronizeCount") != before;
    }
    // the game says that detection changed, in a frame the screens have not copied yet
    static void Changed(int frame) { Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "Frame").SetValue(null, frame); Call(ancillary, "Dirtyfy"); }
    // runs behind HAF's own prefix of the round, in front of the first screen's copy
    static int frameAtRoundStart; static bool openInsideRound;
    public static void RoundStarts()
    {
        frameAtRoundStart = (int)Get(ancillary, "frame");
        if (openInsideRound) { openInsideRound = false; Call(snapshot, "Start"); }
    }
    // the definitions of this drill in the game's own database class, where the game keeps every unit and district
    static void LoadDefinitions()
    {
        var databases = T("Amplitude.Framework.Databases");
        var element = T(DATA + "ConstructibleDefinition");
        var make = databases.GetMethods(ALL).First(m => m.Name == "GetDatabase" && m.IsGenericMethodDefinition).MakeGenericMethod(element);
        object database = make.Invoke(null, new object[] { true });
        foreach (var d in definitions.Values) Call(database, "Add", d);
    }
    static int frameNumber = 100;
    static void Publish() => NavalStealth.Publish(++frameNumber);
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
        string after = Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) + " | far " + Stealth(farSub, farSpy) + " | air " + Stealth(seaplanes, bombers) + " | aboard " + Stealth(missileBoat, missiles) + " | patrol only " + Stealth(lone, loneWing) + " | ghosts " + Stealth(ghost, phantom, balloon);
        ResetStealth();
        return before + " | after a turn " + after;
    }
    // every hidden army or squadron loses the regular 6 in territory 0 (empire 1: scout 5 + buoy 1), would lose 9
    // in territory 1 ((scout 5 + buoy 1) x 1.5), and loses 5 in territory 2 (a scout): whatever it is; in territory 3
    // (a plane that detects nothing) it regains its 3
    const string VanillaExpected = "regen -6000 -6000 -9000 | turns 4 4 3 | under True True True True True | exhausts 4 | to full True True" +
                                   " | after a turn 15 15 15 15 | far 16 16 | air 15 15 | aboard 16 16 | patrol only 24 24 | ghosts 15 16 15";

    // each from a full 21, on the first tile (a scout, a destroyer, a buoy, a patrol plane) and on the second (a scout)
    static string Strikes()
    {
        var said = new List<string>();
        foreach (var (name, squadron) in new[] { ("ghost", ghost), ("bombers", bombers), ("phantom", phantom), ("cruise", cruise) })
        {
            ResetStealth(); string near = Strike(squadron, 0);
            ResetStealth(); said.Add($"{name}: {near}, {Strike(squadron, 1)}");
        }
        ResetStealth();
        return string.Join(" | ", said);
    }
    const string StrikesVanilla = "ghost: hidden 21, hidden 21 | bombers: hidden 21, hidden 21 | phantom: hidden 21, hidden 21 | cruise: hidden 21, hidden 21";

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
        string stage = Environment.GetEnvironmentVariable("HAF_DRILL_STAGE");
        bool noFile = stage == "nofile", critical = stage == "critical" || stage == "critical-quantity", quantity = stage == "quantity" || stage == "critical-quantity", police = stage == "security", harder = stage == "threshold";   // critical: the same world and file, and every detector rolls; quantity: the same, and the number of units counts; security: the same, and spies are found by police; threshold: the same, and some hidden units are harder to find
        framework = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Framework.dll"));
        firstpass = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Firstpass.dll"));
        dataAsm = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.Mercury.Data.dll"));
        amplitude = Assembly.LoadFrom(Path.Combine(Managed, "Amplitude.dll"));
        screens = Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));   // the Intelligence screen's widgets
        tController = T(FWS + "SimulationController"); tStaticString = T("Amplitude.StaticString"); tFixed = T("Amplitude.FixedPoint");
        tAncillary = T(SIM + "StealthAncillary");

        var logSource = new BepInEx.Logging.ManualLogSource("drill");
        logSource.LogEvent += (s, e) => { log.Add(e.Level + ": " + e.Data); Console.WriteLine("      log " + e.Level + ": " + e.Data); };
        Plugin.Log = logSource;
        typeof(BepInEx.Paths).GetProperty("ConfigPath", ALL).SetValue(null, scratch, null);
        string file = settings = Path.Combine(scratch, R.FileName);
        if (File.Exists(file)) File.Delete(file);

        var h = new Harmony("drill");
        var skip = new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(Skip)));
        var tEntity = T(SIM + "SimulationEntity");
        h.Patch(tEntity.GetMethod("OnAllocated", ALL | BindingFlags.DeclaredOnly), prefix: skip);
        h.Patch(tEntity.GetMethod("OnRefreshed", ALL | BindingFlags.DeclaredOnly), prefix: skip);
        h.Patch(tAncillary.GetMethod("UpdateStealthStatus", ALL), prefix: new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(Status))));
        h.Patch(AccessTools.Method(tEntity, "TryRemoveStatus", new[] { tStaticString, Field(tEntity, "GUID").FieldType }), prefix: skip);
        var tCollection = T(SIM + "UnitCollection");
        h.Patch(AccessTools.Method(tCollection, "HasStatus", new[] { tStaticString }), prefix: new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(Invisible))));
        h.Patch(AccessTools.Method(tController, "ExecuteRpnDefintion", new[] { tStaticString, T(FWS + "BaseSimulationEntity"), T(FWS + "BaseSimulationEntity"), tFixed.MakeArrayType() }),
                prefix: new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(Experience))));
        tController.GetMethod("Initialize", ALL).Invoke(null, null);
        repository = Field(tController, "EntityRepository").GetValue(null);
        BuildWorld();
        BuildScreen();
        BuildStrikes(); BuildReports(h);
        BuildHint(h);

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
        string warnings = Warnings();
        Check("vanilla: both warnings of a new turn and the infiltration's detection follow the regular value for every army and squadron", warnings == WarningsVanilla, warnings);

        string strikes = Strikes();
        Check("vanilla: a hidden squadron strikes hidden, whatever watches the target, and loses nothing", strikes == StrikesVanilla, strikes);
        SetStealth(0);
        strikes = Strike(ghost, 0);
        Check("vanilla: a squadron that is found already strikes seen", strikes == "seen 0", strikes);
        ResetStealth(); strikes = $"{Report(bombers, 0)}, {Report(bombers, 0, false)}";
        Check("vanilla: the report of a hidden strike that anti-air fired at names the striker; without anti-air it is made later", strikes == "named, no report", strikes);
        ResetStealth();
        Set(cruise, "LastStealthValue", FP(21000));
        SetOne(UnitOf(cruise, 0), 0);
        striking = true;
        try { tAncillary.GetMethod("UpdateStealthStatus", ALL).Invoke(null, new[] { cruise, true }); } finally { striking = false; }
        Check("vanilla: the moment missiles aboard a submarine are found the game takes the submarine's stealth too", Stealth(cruiseBoat) == "0", Stealth(cruiseBoat));
        ResetStealth(); Mail(0, "");

        Call(snapshot, "Start");
        Round(100);
        string hints = Hints();
        Check("vanilla: the hint under the cursor counts with the regular value for every army", hints == HintsVanilla, hints);
        Call(snapshot, "Stop");

        // ---- the hooks, as Plugin.cs applies them ----
        if (!noFile)
            File.WriteAllText(file, @"{
              ""revealedBy"": { ""land"": ""land"", ""sea"": ""naval"", ""air"": ""land"", ""units"": { ""NavalUnit_Corvette"": ""land"", ""AirUnit_SeaPlane"": ""naval"",
                                              ""AirUnit_Ghost"": ""air"", ""AirUnit_Phantom"": [ ""naval"", ""air"" ], ""AirUnit_Cruise"": ""air"", ""LandUnit_Balloon"": ""air"" @SPY@ } },
              ""navalDetection"": { ""shareOfRegular"": { ""land"": 0, ""sea"": 1, ""air"": 0, ""districts"": 0 },
                                    ""units"": { ""NavalUnit_Hunter"": 9, ""AirUnit_Patrol"": 2, ""NavalUnit_Typo"": 1 }, ""districts"": { ""Extension_Buoy"": 2 }, ""infrastructure"": { ""Infrastructure_Listening"": 5 } },
              ""airDetection"": { ""shareOfRegular"": { ""air"": 1 }, ""units"": { ""LandUnit_Scout"": 3, ""AirUnit_Patrol"": 1, ""NavalUnit_Hunter"": 6 }, ""districts"": { ""Extension_Buoy"": 4 },
                                  ""infrastructure"": { ""Infrastructure_Radar1"": 2, ""Infrastructure_Radar2"": 4, ""Infrastructure_Typo"": 9 } } @QUANTITY@ @CRITICAL@ }"
                .Replace("@CRITICAL@", critical ? @", ""criticalDetection"": { ""failureChance"": 0.25, ""successChance"": 0.25, ""successMultiplier"": 3 }" : "")
                .Replace("@SPY@", police ? @", ""LandUnit_Spy"": ""security""" : "")
                .Replace("@QUANTITY@", quantity ? @", ""unitQuantity"": { ""diminishingFactor"": 0.5 }" : police ? @", ""securityDetection"": { ""units"": { ""NavalUnit_Hunter"": 3, ""LandUnit_Typo"": 1 },
                    ""districts"": { ""Extension_Buoy"": 2 }, ""infrastructure"": { ""Infrastructure_Plain"": 4 } }" : harder ? Thresholds : ""));
        int applied = 0;
        foreach (var hook in new[] { typeof(Hk_NavalStealthRule), typeof(Hk_NavalStealthAirStrike), typeof(Hk_NavalStealthStrikeReport), typeof(Hk_NavalStealthLandShown), typeof(Hk_NavalStealthTable), typeof(Hk_NavalStealthPin), typeof(Hk_NavalStealthPopupAsk), typeof(Hk_NavalStealthLabels), typeof(Hk_NavalStealthMoveHint) })
        {
            var patched = h.CreateClassProcessor(hook).Patch();
            applied += patched?.Count ?? 0;
            Console.WriteLine($"      {hook.Name}: {patched?.Count ?? 0} method(s)");
        }
        Check("the nine hook classes patched 9 + 1 + 1 + 4 + 2 + 1 + 1 + 2 + 1 methods of the game", applied == 22, applied.ToString());
        Check("eleven detection reads were rewritten, in nine methods", log.Any(l => l.Contains("hooked 11 detection reads in 9 methods")), string.Join(" / ", log));
        Check("no warning or error while hooking", !log.Any(l => l.StartsWith("Warning") || l.StartsWith("Error")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        if (noFile)
        {
            Console.WriteLine("--- HOOKED, NO FILE: every rewritten method must still be the game's ---");
            Check("without the file the feature is not live, and the log says why", !NavalStealth.Live && log.Any(l => l.Contains("no " + R.FileName + " in BepInEx/config")), string.Join(" / ", log));
            string same = Vanilla();
            Check("hooked without a file: the same numbers as the unhooked game, through the rewritten methods", same == VanillaExpected, same);
            same = Warnings();
            Check("... and the same warnings and infiltration detection", same == WarningsVanilla, same);
            same = Strikes();
            Check("... and the same air strikes", same == StrikesVanilla, same);
            Call(snapshot, "Start");
            Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "Frame").SetValue(null, 200);
            Call(ancillary, "Dirtyfy");   // the game's own word that detection changed (the control has shown the screen once already)
            bool copied = Round(200);
            Check("no naval value is published, and the game's own copy for the screen still runs", copied && Own(0, 1) == 0 && Against(0, 0) == 0 && OwnAir(0, 1) == 0 && AgainstAir(0, 0) == 0);
            hints = Hints();
            Check("... and the hint under the cursor is the game's", hints == HintsVanilla, hints);
            string plain = $"{Pin(0, true, 0)}; {SelectedLine(0, 1)}; {Popup(0, 0)}; {about}";
            Check("... and so are the pin, the selected territory's line and the popup", plain == "6 [StealthDetection]; 0; 0 | 4; " + NoOther, plain);
            Check("... with the sign on the popup's two lines", Lines() == LinesOfTheGame, Lines());
            return Finish();
        }

        if (critical) return Critical(quantity);
        if (quantity) return Quantity();
        if (police) return Security();
        if (harder) return Threshold();

        Console.WriteLine("--- HOOKED, WITH THE FILE ---");
        Check("with the file the feature is live", NavalStealth.Live);
        Check("the file's settings were logged", log.Any(l => l.Contains("revealed by - land land, sea naval, air land, 6 unit line(s)") && l.Contains("own values - naval 3 unit(s), 1 district(s), 1 infrastructure(s), air 3 unit(s), 1 district(s), 3 infrastructure(s)")), string.Join(" / ", log));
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
        Check("THE TURN, where only a scout watches: the submarine is not found and REGAINS 3 (21 -> 24), the spy beside it falls to 16",
              Stealth(farSub, farSpy) == "24 16", Stealth(farSub, farSpy));
        Check("THE TURN, squadrons: the seaplanes (found by the naval value, their own line) fall to 14, the bombers to 15",
              Stealth(seaplanes, bombers) == "14 15", Stealth(seaplanes, bombers));
        Check("THE TURN, where the regular detection is 0 and a patrol plane's fixed naval 2 is all there is: the submarine and the seaplanes fall to 19", Stealth(lone, loneWing) == "19 19", Stealth(lone, loneWing));
        // the air value of empire 1 in territory 0: scout 3 + patrol plane 1 + buoy 4, each by its own line = 8; in territory 2 the scout's 3
        Check("THE TURN, found by the air value: the ghosts fall to 13 (scout 3 + patrol 1 + buoy 4), the balloon army too; the phantoms, found by naval or air, to 18 where only the scout's air 3 is",
              Stealth(ghost, balloon, phantom) == "13 13 18", Stealth(ghost, balloon, phantom));
        Check("... and a unit with two values is found by the higher of them, whichever it is: -8 in territory 0 (naval 7, air 8), -2 under the patrol plane (naval 2, air 1)",
              Regen(phantom, 0) == -8000 && Regen(phantom, 3) == -2000 && Regen(ghost, 3) == -1000, $"{Regen(phantom, 0)} {Regen(phantom, 3)} {Regen(ghost, 3)}");
        Turn();
        Check("a second turn: 7, 9, 9, 7", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) == "7 9 9 7", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy));
        Turn(); Turn();
        Check("found, and never below 0: 0, 0, 0, 0", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy) == "0 0 0 0", Stealth(subArmy, spyArmy, corvetteArmy, mixedArmy));
        ResetStealth();

        warnings = Warnings();
        Check("the warnings and the infiltration: the owner reads 3 turns for the submarine, nothing where only a scout watches it, 11 under the patrol plane; at 7 stealth left the submarine, the mixed army and the seaplanes are warned and the spies are not; at 2 the ones under the patrol plane are too; an infiltration is rated by the same value",
              warnings == WarningsNaval, warnings);

        // MISSILES ABOARD: the game strips a ship of its stealth the moment the squadron on board is found
        for (int i = 0; i < 6; i++) Turn();
        Check("six turns where only a scout watches: the submarine with missiles aboard is still hidden, and so are they (both full again, 30); the spy beside them is found",
              Stealth(missileBoat, missiles, farSpy) == "30 30 0", Stealth(missileBoat, missiles, farSpy));
        ResetStealth();
        Aboard(false);
        Check("the same missiles off the ship are an air unit again: they would lose the regular 5 there", Regen(missiles, 2) == -5000, Regen(missiles, 2).ToString());
        Aboard(true);
        Check("aboard they follow the ship where sonar watches too: -7 in territory 0, like the submarine", Regen(missiles, 0) == -7000 && Regen(missileBoat, 0) == -7000, $"{Regen(missiles, 0)} {Regen(missileBoat, 0)}");
        ResetStealth();

        // ---- AN AIR STRIKE is looked at where it strikes. Air 8 on the first tile, 3 on the second, 1 on the third ----
        strikes = Strikes();
        Check("AN AIR STRIKE that air detection finds at the target is SEEN at once, however much stealth is left: the ghosts lose 21 -> 13 and 21 -> 18 by it (they are based on the first tile both times), the phantoms (found by naval or air) the same, the missiles aboard a hidden submarine nothing; the bombers (found by land) stay hidden",
              strikes == "ghost: seen 13, seen 18 | bombers: hidden 21, hidden 21 | phantom: seen 13, seen 18 | cruise: seen 21, seen 21", strikes);
        Check("... said in the log with its numbers", log.Contains("Info: [NavalStealth] hidden aircraft strike territory 0: air detection 8 there - the strike by empire 0 is seen; its stealth goes from 21 to 13"), log.LastOrDefault(l => l.Contains("strike territory")) ?? "-");
        string only = Strike(phantom, 2);
        Check("only the AIR value counts against a strike: the phantoms lose 1 under the patrol plane, not its naval 2", only == "seen 20", only);
        ResetStealth(); strikes = $"{Report(ghost, 0)}, {Report(bombers, 0)}, {Report(bombers, 0, false)}";
        Check("ITS REPORT when anti-air fired: the ghosts, found, are named; the bombers, which nobody found, are anonymous; without anti-air nothing is made here", strikes == "named, anonymous, no report", strikes);
        ResetStealth(); Mail(0, "");
        strikes = $"{Strike(ghost, 0)}, {Strike(ghost, 0)}, {Mail(0, Revealed).Count}, {Strike(ghost, 0)}";
        int told0 = Mail(0, Revealed).Count;
        strikes += $", {told0}, {Strike(ghost, 0)}, {Mail(0, Revealed).Count}";
        Check("strike after strike: 13, 5, 0, every one of them seen; that the squadron itself is found the owner is told by the game once, at 0", strikes == "seen 13, seen 5, 0, seen 0, 1, seen 0, 0", strikes);
        SetStealth(8000); strikes = Strike(ghost, 0);
        SetStealth(8001); strikes += ", " + Strike(ghost, 0);
        Check("how much stealth is left has no say in it: 0 or a thousandth, both are seen", strikes == "seen 0, seen 0.001", strikes);
        ResetStealth(); strikes = Strike(wing, 0);
        ResetStealth(); strikes += $", {Strike(wing, 0, 2)}";
        SetStealth(8000); strikes += $", {Strike(wing, 0)}";
        Check("a wing of two: only the one that strikes loses stealth, both when both do; and the wing is found with its weakest", strikes == "seen 13+21, seen 13+13, seen 0+8", strikes);
        var mixedWing = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Bomber", "U_Sub"),
                                   Hidden("AirUnitDefinition", "AirUnit_Ghost", "U_Sub"));
        Call(register, "RegisterSimulationEntity", mixedWing);
        for (int i = 0; i < 2; i++) Call(register, "RegisterSimulationEntity", UnitOf(mixedWing, i));
        ResetStealth();
        strikes = Strike(mixedWing, 0);
        ResetStealth();
        strikes += ", " + Strike(mixedWing, 0, 2);
        Check("in a mixed wing, air detection applies to the participating aircraft it can find",
            strikes == "hidden 21+21, seen 21+13", strikes);
        ResetStealth();
        Point(wing, "AircraftCarrierArmy", cruiseBoat);
        SetOne(UnitOf(wing, 1), 8000);
        strikes = $"{Strike(wing, 0)} {Stealth(cruiseBoat)}, {Strike(wing, 0, first: 1)} {Stealth(cruiseBoat)}";
        Check("aboard a hidden carrier nothing is taken from the aircraft or the ship, whichever flies",
            strikes == "seen 21+8 21, seen 21+8 21", strikes);
        Point(wing, "AircraftCarrierArmy", null);
        ResetStealth();
        Point(mixedWing, "AircraftCarrierArmy", cruiseBoat);
        SetOne(UnitOf(mixedWing, 0), 1000);   // the bomber, found by land: the air value does not look at it
        strikes = $"{Strike(mixedWing, 0)} {Stealth(cruiseBoat)}, {Strike(mixedWing, 0, 2)} {Stealth(cruiseBoat)}";
        Check("... and of a mixed wing aboard it, only an aircraft that air detection can find gives the strike away", strikes == "hidden 1+21 21, seen 1+21 21", strikes);
        Point(mixedWing, "AircraftCarrierArmy", null);
        SetStealth(9000); strikes = $"{Strike(cruise, 0)} {Stealth(cruiseBoat)}";
        SetStealth(8000); strikes += $", {Strike(cruise, 0)} {Stealth(cruiseBoat)}";
        Check("MISSILES FROM A HIDDEN SUBMARINE: the strike is seen, the submarine and the missiles keep all of their stealth", strikes == "seen 9 9, seen 8 8", strikes);
        Check("... and the log says why nothing is taken", log.Any(l => l.EndsWith("air detection 8 there - the strike by empire 0 is seen; aboard a hidden ship, so nothing is taken from either")), log.LastOrDefault(l => l.Contains("strike territory")) ?? "-");
        ResetStealth(); SetOne(UnitOf(cruiseBoat, 0), 0);
        strikes = Strike(cruise, 0);
        Check("from a ship that is found already there is nothing to give away: the missiles lose their stealth like any squadron", strikes == "seen 13", strikes);
        // missiles: ability 18 is a missile strike, 17 a nuclear one (which the game announces with its sender)
        ResetStealth(); var abilities = (bool[])Get(UnitOf(ghost, 0), "TagAsAbilities");
        abilities[18] = true; strikes = Strike(ghost, 0); abilities[18] = false;
        ResetStealth(); abilities[17] = true; strikes += ", " + Strike(ghost, 0); abilities[17] = false;
        Check("a missile strike costs stealth like a bomber's; a nuclear one, which every empire is told of, costs nothing", strikes == "seen 13, hidden 21", strikes);
        ResetStealth(); Protect(0, 1, true);
        int lines = log.Count;
        strikes = Strike(ghost, 0);
        Check("an agreement with everyone who watches there: nothing is taken, and nothing is said", strikes == "hidden 21" && log.Count == lines, strikes);
        Protect(0, 1, false);
        Check("no warning or error in any of it", !log.Any(l => l.Contains("could not be looked at") || l.Contains("detection update failed") || l.Contains("could not be made anonymous")));
        ResetStealth(); Mail(0, "");

        // ---- the screen's data, through the game's own round over its snapshots ----
        h.Patch(tSnapshots.GetMethod("Synchronize", ALL), prefix: new HarmonyMethod(typeof(NavalStealthGameDrill).GetMethod(nameof(RoundStarts))) { priority = Priority.Last });
        Round(300);
        Check("nobody looks at detection: a round of the game's synchronization makes no table", Own(0, 1) == 0 && Against(0, 0) == 0);
        Check("a file name that is no unit is not claimed while the game's definitions are not there", !log.Any(l => l.Contains("are not units of this game")));
        LoadDefinitions();
        Round(301); Round(302);
        Check("the definitions there: the one wrong name is said, once, without the screen being open", log.Count(l => l.StartsWith("Warning") && l.Contains("1 unit name(s)") && l.EndsWith("(no effect): NavalUnit_Typo")) == 1 && !log.Any(l => l.Contains("district name(s)")),
              string.Join(" / ", log.Where(l => l.Contains("name(s)"))));
        Check("... and the wrong name of an infrastructure likewise", log.Count(l => l.StartsWith("Warning") && l.Contains("1 infrastructure name(s)") && l.EndsWith("(no effect): Infrastructure_Typo")) == 1, string.Join(" / ", log.Where(l => l.Contains("name(s)"))));
        Call(snapshot, "Start");
        bool told = Round(302);
        Check("the screen opens, in a frame that has passed already: the table is there and the screen is told", told && Own(0, 1) == 7000 && Against(0, 0) == 7000, $"{told} {Own(0, 1)} {Against(0, 0)}");
        ResetStealth();
        hints = Hints();
        Check("the hint under the cursor, for a move into each territory: the submarine 7 and 3 turns, nothing where only a scout watches, 2 and 11 turns under the patrol plane; the spy as before; the mixed army the higher of both",
              hints == HintsNaval, hints);
        // ---- what the labels say, written by the game's own methods ----
        string said = $"{Pin(0, true, 0)}; {Pin(0, false, 1)}; {Pin(2, true, 0)}; {Pin(2, false, 0)}";
        Check("the pin: the hostile naval 7 and air 8 on a second line under the regular 6; with the switch the other way the player's own; 0 and 3 where only a scout watches; and the game's text alone where there is neither",
              said == "<c=D08F70>6</c>/<c=6EC6FF>7</c>  <c=F2C14E>8</c>; <c=D08F70>6</c>/<c=6EC6FF>7</c>  <c=F2C14E>8</c>; <c=D08F70>6</c>/<c=6EC6FF>0</c>  <c=F2C14E>3</c>; 6 [StealthDetection]", said);
        said = $"{SelectedLine(0, 1)}; {SelectedLine(2, 1)}";
        Check("the selected territory's line: your own naval 7 and air 8, and a naval 0 said where only a scout watches", said == "<c=D08F70>Land 0</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c>; <c=D08F70>Land 0</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 3</c>", said);
        Popup(99, 0); string untouched = Lines();
        said = Popup(0, 0);
        Check("the popup, though the game cleared its request before it wrote the labels: hostile naval 7 and air 8, your own 0 and 0", said == "<c=D08F70>Land 0</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c> | <c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c>", said);
        Check("... in lines without the detection sign and its margin, that get smaller letters when they are wider than the popup; a popup before it that had no values was left as it is",
              untouched == LinesOfTheGame && Lines() == LinesWithRoom, untouched + " / " + Lines());
        Check("... and it says what the three numbers are, behind the game's own sentence",
              about == NoOther + "\n<c=D08F70>Land</c> is the game's normal detection, from any unit or district. It finds hidden land units and aircraft. It alone finds hidden Corvette.\n<c=6EC6FF>Naval</c> comes from ships, certain units, certain districts and certain infrastructure. It finds hidden ships. It alone finds hidden Sea Plane.\n<c=F2C14E>Air</c> comes from aircraft, certain units, certain districts and certain infrastructure. It alone finds hidden Ghost, Cruise and Balloon. Hidden aircraft it finds striking here are named, and lose that much stealth.\nHidden Phantom are found by the highest of Naval and Air.", about);
        said = $"{Popup(0, 1)}; {Popup(2, 0)}";
        Check("the popup for the empire that watches: your own naval 7 and air 8, and 9 and 6 against it (the third empire's hunter); and for the territory where only a scout watches: air 3 alone",
              said == "<c=D08F70>Land 0</c> <c=6EC6FF>Naval 9</c> <c=F2C14E>Air 6</c> | <c=D08F70>Land 4</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c>; <c=D08F70>Land 0</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 3</c> | <c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c>", said);
        said = $"{Popup(99, 0)}; {about}; {Lines()}; {Popup(0, 0)}; {Lines()}; {Popup(0, 0, otherPopupAsks: true)}; {Lines()}";
        Check("a territory the table does not have, or a popup that was not the last to ask: the game's own text and sign, no number made up; and the values again in between",
              said == "0 | 4; " + NoOther + "; " + LinesOfTheGame + "; <c=D08F70>Land 0</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c> | <c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c>; " + LinesWithRoom + "; 0 | 4; " + LinesOfTheGame, said);
        Popup(0, 0);   // left with the values, for the switch-off at the end
        Check("nothing happened (the next frame is the same world): the screen is not told", !Round(303));
        // the agreement that shields empire 0 from empire 2 ends: the regular best stays empire 1's 6, the naval best becomes 9
        Protect(0, 2, false);
        told = Round(304);
        Check("a change of the naval value ALONE reaches the screen in the frame it happens in: 9, and the screen is told", told && Against(0, 0) == 9000, $"{told} {Against(0, 0)}");
        Check("... and is said before the FIRST screen of the round copies (the forces list copies ahead of the detection screen)", frameAtRoundStart == 304, frameAtRoundStart.ToString());
        Protect(0, 2, true);
        told = Round(305);
        Check("... and the next change right after it does too, with no wait: 7, and the screen is told", told && Against(0, 0) == 7000, $"{told} {Against(0, 0)}");
        Call(snapshot, "Stop");
        Protect(0, 2, false);
        Round(306);
        Check("the screen closed: no table is made any more", Against(0, 0) == 7000, Against(0, 0).ToString());
        openInsideRound = true;
        told = Round(307);
        Check("the screen opened just after a round began: its own copy in that round has the table", told && Against(0, 0) == 9000 && !openInsideRound, $"{told} {Against(0, 0)}");
        Call(snapshot, "Stop");
        int cleared = SessionState.Reset(SessionScope.Model);
        bool gone = Own(0, 1) == 0;
        Call(snapshot, "Start");
        Protect(0, 2, true);
        Round(307);
        Check("a new session zeroes the table, and it is made again even when its frame number is the last one's", cleared > 0 && gone && Own(0, 1) == 7000, $"{gone} {Own(0, 1)}");
        Call(snapshot, "Stop");
        frameNumber = 400;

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
        Check("another empire leads the naval value: the submarine -9 (empire 2's hunter), the spy still -6 and the ghosts still -8 (empire 1 leads the other two values)",
              Regen(ghost, 0) == -8000 && Regen(subArmy, 0) == -9000 && Regen(spyArmy, 0) == -6000 && TurnsLeft(subArmy, 0) == 3 && Regen(mixedArmy, 0) == -9000,
              $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {TurnsLeft(subArmy, 0)} {Regen(mixedArmy, 0)} {Regen(ghost, 0)}");
        Publish();
        Check("the table: own naval value per empire in territory 0 is 0, 7, 9; in territory 1 only empire 1's 7.5; in territory 2 nothing; in territory 3 empire 1's 2",
              Own(0, 0) == 0 && Own(0, 1) == 7000 && Own(0, 2) == 9000
              && Own(1, 0) == 0 && Own(1, 1) == 7500 && Own(1, 2) == 0 && Against(1, 0) == 7500
              && Own(2, 0) + Own(2, 1) + Own(2, 2) + Against(2, 0) == 0
              && Own(3, 1) == 2000 && Against(3, 0) == 2000,
              $"{Own(0, 0)} {Own(0, 1)} {Own(0, 2)} | {Own(1, 1)} {Against(1, 0)} | {Own(2, 1)}");
        Check("the table: the best hostile naval value in territory 0 is 9 against empire 0, 9 against empire 1, 7 against empire 2",
              Against(0, 0) == 9000 && Against(0, 1) == 9000 && Against(0, 2) == 7000,
              $"{Against(0, 0)} {Against(0, 1)} {Against(0, 2)}");
        Check("the table, air: own 0, 8, 6 in territory 0; empire 1's 10.5 in territory 1 ((scout 3 + buoy 4) x 1.5), 3 in territory 2, 1 in territory 3; the best hostile one in territory 0 is 8, 6 and 8",
              OwnAir(0, 0) == 0 && OwnAir(0, 1) == 8000 && OwnAir(0, 2) == 6000 && OwnAir(1, 1) == 10500 && OwnAir(2, 1) == 3000 && OwnAir(3, 1) == 1000
              && AgainstAir(0, 0) == 8000 && AgainstAir(0, 1) == 6000 && AgainstAir(0, 2) == 8000 && AgainstAir(1, 0) == 10500,
              $"{OwnAir(0, 0)} {OwnAir(0, 1)} {OwnAir(0, 2)} | {OwnAir(1, 1)} {OwnAir(2, 1)} {OwnAir(3, 1)} | {AgainstAir(0, 0)} {AgainstAir(0, 1)} {AgainstAir(0, 2)}");
        Protect(0, 2, true);
        Publish();
        Check("the agreement back: 7 against empire 0, and an index outside the table is 0",
              Against(0, 0) == 7000 && Own(TERRITORIES, 1) == 0 && Own(0, 3) == 0 && Against(-1, 0) == 0 && Own(0, -1) == 0,
              Against(0, 0).ToString());
        // the screen redraws its pins only when the game's stealth frame moves: a changed table moves it, an equal one does not
        var fSandboxFrame = Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "Frame");
        Func<int> stealthFrame = () => (int)Get(ancillary, "frame");
        fSandboxFrame.SetValue(null, 41);
        Protect(0, 2, false);
        Publish();
        int moved = stealthFrame();
        fSandboxFrame.SetValue(null, 42);
        Publish();
        int still = stealthFrame();
        Protect(0, 2, true);
        Publish();
        Check("a changed table tells the game's stealth data it changed (its frame moves to the sandbox's), an unchanged one does not",
              moved == 41 && still == 41 && stealthFrame() == 42, $"{moved} {still} {stealthFrame()}");

        // an inactive buoy gives nothing: the game counts a district's detection only while its status is None
        var fStatus = Field(buoy.GetType(), "DistrictStatus");
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 1));
        Check("the buoy inactive: the submarine -5 (destroyer 3 + patrol 2), the ghosts -4 (scout 3 + patrol 1)", Regen(subArmy, 0) == -5000 && Regen(ghost, 0) == -4000, $"{Regen(subArmy, 0)} {Regen(ghost, 0)}");
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 0));

        // ---- infrastructure: empire 1's city, to which every territory belongs, builds a radar in two steps (air 2 + 4), a
        // listening post (naval 5) and something the file does not name ----
        Func<string> built = () => { ResetStealth(); return $"{Regen(subArmy, 0)} {Regen(ghost, 0)} {Regen(spyArmy, 0)} | {Regen(subArmy, 1)} {Regen(ghost, 1)} | {Regen(farSub, 2)} {Regen(ghost, 2)} | {Regen(lone, 3)} {Regen(ghost, 3)}"; };
        string without = built();
        Build("Family_Radar", "Infrastructure_Radar1", "Infrastructure_Radar2");
        Build("Family_Plain", "Infrastructure_Plain");
        Build("Family_Listening", "Infrastructure_Listening");
        string with = built();
        Check("INFRASTRUCTURE: the city's radar (both steps, 2 + 4) and listening post (5) come on top in every territory of the city: naval 7 -> 12, 7.5 -> 15 (under the 1.5 factor), 0 -> 5, 2 -> 7; air 8 -> 14, 10.5 -> 19.5, 3 -> 9, 1 -> 7; the spy's 6 stays",
              without == "-7000 -8000 -6000 | -7500 -10500 | 3000 -3000 | -2000 -1000" && with == "-12000 -14000 -6000 | -15000 -19500 | -5000 -9000 | -7000 -7000", without + "  ->  " + with);
        Publish();
        Check("... and stand in the table, for the city's own empire alone", Own(0, 1) == 12000 && OwnAir(0, 1) == 14000 && Own(2, 1) == 5000 && OwnAir(3, 1) == 7000 && Own(0, 0) == 0 && Own(0, 2) == 9000 && OwnAir(0, 2) == 6000 && Own(2, 2) == 0,
              $"{Own(0, 1)} {OwnAir(0, 1)} {Own(2, 1)} {OwnAir(3, 1)} | {Own(0, 0)} {Own(0, 2)} {OwnAir(0, 2)} {Own(2, 2)}");
        Point(city, "Empire", empires[2]);
        with = built();
        Publish();
        Check("the city taken by empire 2 (which has an agreement with empire 0): the submarine and the ghosts are back to what empire 1 has standing there, and the infrastructure is empire 2's",
              with == without && Own(0, 1) == 7000 && Own(0, 2) == 14000 && OwnAir(0, 2) == 12000 && Own(3, 2) == 5000 && Against(0, 1) == 14000, $"{with} | {Own(0, 1)} {Own(0, 2)} {OwnAir(0, 2)} {Own(3, 2)} {Against(0, 1)}");
        Point(city, "Empire", empires[1]);
        object reference = Get(territories[3], "AdministrativeDistrict"), centre = reference.GetType().GetProperty("Entity", ALL).GetValue(reference, null);
        Point(territories[3], "AdministrativeDistrict", null);
        Check("a territory that belongs to no city gets nothing from it: naval 2 and air 1 there as before, the others keep theirs", Regen(lone, 3) == -2000 && Regen(ghost, 3) == -1000 && Regen(farSub, 2) == -5000, $"{Regen(lone, 3)} {Regen(ghost, 3)} {Regen(farSub, 2)}");
        Point(territories[3], "AdministrativeDistrict", centre);

        // ---- the file says nothing about the number of units: the game's rule, the best alone, for the added values too ----
        ResetStealth();
        object swarm = Swarm(1, 0, 1, "NavalUnit_Destroyer", "U_Destroyer", 2);
        Publish();
        Check("WITHOUT unitQuantity two more destroyers change nothing: naval 12, regular 6, and no land value in the table", Regen(subArmy, 0) == -12000 && Regen(spyArmy, 0) == -6000 && Own(0, 1) == 12000 && NavalStealth.Own(R.LandValue, 0, 1) == 0 && NavalStealth.Against(R.LandValue, 0, 0) == 0,
              $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {Own(0, 1)} {NavalStealth.Own(R.LandValue, 0, 1)}");
        Call(snapshot, "Start");
        Changed(900);
        string shown = $"{(Round(900) ? Copied(0) : "not told")}; {Copied(1)}; {Details(0, 0)}; {AtTile(0)}", own = GameSays();
        Call(snapshot, "Stop");
        Check("... and the screens' four rewritten methods give the game's own pick and value", shown == own, shown + "   the game: " + own);
        Call(Get(records[0 * E + 1], "ArmiesOnTerritory"), "Remove", swarm); Refresh();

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
        Console.WriteLine(FormattableString.Invariant($"      measured: one read for a submarine {navalNs:F0} ns, for a spy {regularNs:F0} ns (this fixture: 3 empires, 2 hostile armies of 3 units, 1 district, 1 patrol unit in the territory, 4 infrastructures in its city)"));
        if (sum == 0) Console.WriteLine("      (the measured reads returned nothing)");
        watch.Restart();
        for (int i = 0; i < 20000; i++) Publish();
        Console.WriteLine(FormattableString.Invariant($"      measured: one table for the screen {watch.Elapsed.TotalMilliseconds * 1000 / 20000:F1} us (3 empires x 4 territories, 6 units, 2 districts and 4 infrastructures that count)"));

        // A later mod can change the instruction sequence while preserving the game's behavior.
        var other = new Harmony("haf.drill.navalstealth.other");
        var regenMethod = bound.Targets.First(m => m.Name == "GetUnitCollectionStealthRegenFromSpecificTerritory");
        string repatch = Throws(() => other.Patch(regenMethod,
            transpiler: new HarmonyMethod(typeof(NavalStealthGameDrill), nameof(SplitDetectionRead))));
        Check("a later transpiler that changes the read can still install", repatch == "", repatch);
        Check("a changed read after going live switches the feature off with one warning", !NavalStealth.Live && log.Count(l => l.StartsWith("Warning") && l.Contains("switched OFF for this launch")) == 1, string.Join(" / ", log.Where(l => l.StartsWith("Warning"))));
        Check("... and every rewritten method is the game's again: the submarine loses the regular 6", Regen(subArmy, 0) == -6000 && TurnsLeft(subArmy, 0) == 4, $"{Regen(subArmy, 0)} {TurnsLeft(subArmy, 0)}");
        strikes = Strikes() + ", " + Report(bombers, 0);
        Check("... and an air strike and its report go by the game's own rule", strikes == StrikesVanilla + ", named", strikes);
        other.Unpatch(regenMethod, HarmonyPatchType.Transpiler, other.Id);
        NavalStealth.Settle(null);
        Check("... and restoring the original read does not switch it back on", !NavalStealth.Live);
        said = $"{Lines()}; {Pin(0, true, 0)}; {SelectedLine(0, 1)}; {Popup(0, 0)}; {about}; {Lines()}";
        Check("... and the pin, the line and the popup are the game's, the popup's sign too", said == LinesWithRoom + "; 6 [StealthDetection]; 0; 0 | 4; " + NoOther + "; " + LinesOfTheGame, said);
        return Finish();
    }

    // more units of one kind for an empire in a territory, as one army
    static object Swarm(int empire, int territory, int kind, string definition, string descriptor, int n)
    {
        var units = Enumerable.Range(0, n).Select(_ => Unit(kind == 0 ? "LandUnitDefinition" : "NavalUnitDefinition", definition, descriptor)).ToArray();
        object army = Army(empire, units);
        AddTo(records[territory * E + empire], "ArmiesOnTerritory", army);
        Refresh();
        return army;
    }
    // what the screen's own copy holds for the player (empire 0): the best hostile land value of a territory and who has it
    static string Copied(int territory)
    {
        object row = ((Array)Get(ScreenData(), "StealthPerTerritoryInfos")).GetValue(territory), hostile = Get(row, "StealthDataAgainstLocalPlayer");
        return Raw(Get(hostile, "DetectionForTerritory")) + " of " + Get(hostile, "EmpireIndex");
    }
    // what the popup's request comes back with, from the game's own method: hostile value, whose, your own, and everybody's
    static string Details(int territory, int empire)
    {
        object request = Activator.CreateInstance(T("Amplitude.Mercury.Interop.StealthTerritoryDetectionDetailsRequest"));
        Set(request, "DetectionPerMajorEmpireIndex", Array.CreateInstance(tFixed, E));
        Set(request, "TerritoryIndex", territory); Set(request, "MajorEmpireIndex", empire);
        Call(ancillary, "ProcessStealthTerritoryDetectionDetails", request);
        return $"{Raw(Get(request, "HostileDetection"))} of {Get(request, "HostileDetectionEmpireIndex")}, own {Raw(Get(request, "EmpireDetection"))}, all " +
               string.Join(" ", ((Array)Get(request, "DetectionPerMajorEmpireIndex")).Cast<object>().Select(Raw));
    }
    // the same four answers from the game's own records and its own pick, which nothing rewrites
    static string GameSays()
    {
        Func<int, object> pick = t => tAncillary.GetMethod("GetBestStealthDetection", ALL, null, new[] { empires[0].GetType(), typeof(int), typeof(int) }, null).Invoke(ancillary, new object[] { empires[0], t, -1 });
        Func<int, string> led = t => Value(pick(t), "DetectionForTerritory") + " of " + Array.IndexOf(records, pick(t)) % E;
        return $"{led(0)}; {led(1)}; {led(0)}, own {Value(records[0], "DetectionForTerritory")}, all {string.Join(" ", Enumerable.Range(0, E).Select(i => Value(records[i], "DetectionForTerritory")))}; {Value(pick(0), "DetectionForTerritory")} {Value(records[0], "DetectionForTerritory")}";
    }
    static string AtTile(int tile)
    {
        object request = Activator.CreateInstance(T("Amplitude.Mercury.Interop.StealthDetectionAtRequest"));
        Set(request, "TargetTileIndex", tile);
        Call(ancillary, "ProcessStealthDetectionAtRequest", request);
        return Raw(Get(request, "BestEnemyDetection")) + " " + Raw(Get(request, "LocalEmpireDetection"));
    }

    // SPIES ARE FOUND BY POLICE: the spies by the security value alone, which a buoy (2), a hunter (3) and one infrastructure (4) give
    static int Security()
    {
        Console.WriteLine("--- HOOKED, WITH THE FILE, AND SPIES ARE FOUND BY SECURITY ---");
        Check("the feature is live and the log names who gives security", NavalStealth.Live && log.Any(l => l.Contains(", security 2 unit(s), 1 district(s), 1 infrastructure(s);")), string.Join(" / ", log));
        ResetStealth();
        Func<string> now = () => { ResetStealth(); return $"{Regen(spyArmy, 0)} {Regen(spyArmy, 1)} {Regen(farSpy, 2)} {Regen(farSpy, 3)}"; };
        string said = now();
        Check("the spy loses the buoy's 2, 3 under the 1.5 factor, and where only a scout or a patrol plane watches it regains 2", said == "-2000 -3000 2000 2000", said);
        said = $"{Regen(subArmy, 0)} {Regen(corvetteArmy, 0)} {Regen(ghost, 0)} {Regen(mixedArmy, 0)} {Regen(farSub, 2)}";
        Check("everything else is found as before: submarine 7, corvette 6 by land, ghosts 8, the submarine with a spy the higher of naval 7 and security 2", said == "-7000 -6000 -8000 -7000 3000", said);
        said = $"{TurnsLeft(spyArmy, 0)} {Infiltration(spyArmy, 0)} {Activity((0, spyArmy))} {Activity((2, farSpy))}";
        Check("the counts of turns, the infiltration and the owner's warning follow: 21 / 2 = 11 turns; no warning for the spy nobody finds", said.StartsWith("11 2000 0:11"), said);
        ResetStealth(); Turn();
        said = Stealth(spyArmy, farSpy, corvetteArmy, subArmy);
        Check("THE TURN takes exactly that: the spy 21 -> 19, the one beside a scout 23, the corvette 15, the submarine 14", said == "19 23 15 14", said);

        Call(snapshot, "Start");
        LoadDefinitions();
        ResetStealth(); Round(300);
        said = $"{NavalStealth.Own(R.SecurityValue, 0, 1)} {NavalStealth.Own(R.SecurityValue, 0, 2)} {NavalStealth.Against(R.SecurityValue, 0, 0)} {NavalStealth.Against(R.SecurityValue, 1, 0)} {NavalStealth.Against(R.SecurityValue, 2, 0)} | {Against(0, 0)} {AgainstAir(0, 0)}";
        Check("the screen's table has it beside the others: own 2 and 3, against you 2 (an agreement with the third empire), 3 and 0", said == "2000 3000 2000 3000 0 | 7000 8000", said);
        said = Hint(spyArmy, 0) + "; " + Hint(spyArmy, 2) + "; " + Hint(mixedArmy, 0);
        Check("the hint under the cursor: 2 and 11 turns for the spy, none where only a scout watches, 7 and 3 for the mixed army", said == "2 11 turns; -; 7 3 turns", said);
        said = $"{Pin(0, true, 0)}; {Pin(2, true, 0)}; {SelectedLine(0, 1)}";
        Check("the pin has two rows of two, land and security above, naval and air below; the selected line has all four",
              said == "<c=D08F70>6</c>  <c=C9A0FF>2</c>/<c=6EC6FF>7</c>  <c=F2C14E>8</c>; <c=D08F70>6</c>  <c=C9A0FF>0</c>/<c=6EC6FF>0</c>  <c=F2C14E>3</c>; <c=D08F70>Land 0</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c> <c=C9A0FF>Security 2</c>", said);
        said = Popup(0, 0);
        Check("the popup has the fourth value on both lines and says what it is", said == "<c=D08F70>Land 0</c> <c=6EC6FF>Naval 7</c> <c=F2C14E>Air 8</c> <c=C9A0FF>Security 2</c> | <c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c> <c=C9A0FF>Security 0</c>" && about.Contains("<c=C9A0FF>Security</c> comes from certain units, certain districts and certain infrastructure."), said + " / " + about);

        Protect(0, 2, false);
        said = now();
        Check("the third empire is hostile now, and its hunter (3) leads there", said == "-3000 -3000 2000 2000", said);
        object hunters = Swarm(2, 0, 1, "NavalUnit_Hunter", "U_Hunter", 2);
        string written = File.ReadAllText(settings);
        Action<string> also = f => { NavalStealth.UseForTests(R.Parse(written.TrimEnd().TrimEnd('}') + f + "}", out _)); NavalStealth.Live = true; };
        string best = now();
        also(@", ""unitQuantity"": { ""diminishingFactor"": { ""security"": 0.5 } }");
        said = $"{best} | {now()} {Regen(subArmy, 0)} {Regen(corvetteArmy, 0)}";
        Check("A FACTOR FOR SECURITY ALONE: two hunters more change nothing without it; with 0.5 the spy -5.25 (3 + 1.5 + 0.75), the submarine 9 and the corvette 6 by the best alone",
              said == "-3000 -3000 2000 2000 | -5250 -3000 2000 2000 -9000 -6000", said);
        also("");
        Call(Get(records[0 * E + 2], "ArmiesOnTerritory"), "Remove", hunters); Refresh();
        Protect(0, 2, true);
        Round(301);
        Build("Drill_Police", "Infrastructure_Plain");
        Check("police alone, which the game's own detection does not feel, and the screen copies again; the next time not", Round(302) && NavalStealth.Against(R.SecurityValue, 0, 0) == 6000 && !Round(303), $"{NavalStealth.Against(R.SecurityValue, 0, 0)}");
        said = $"{NavalStealth.Own(R.SecurityValue, 0, 0)} {NavalStealth.Own(R.SecurityValue, 0, 1)} {NavalStealth.Own(R.SecurityValue, 0, 2)}";
        Check("the police are the city's owner's: 6 for that empire, the two others keep their 0 and 3", said == "0 6000 3000", said);
        said = now() + $" | {Regen(subArmy, 0)} {Regen(ghost, 0)} {Regen(corvetteArmy, 0)}";
        Check("THE CITY GETS POLICE (4): in every territory of the city, 6 with the buoy, 9 under the factor, 4 where no unit gives any; ships, aircraft and land units do not notice", said == "-6000 -9000 -4000 -4000 | -7000 -8000 -6000", said);
        ResetStealth(); Turn();
        said = Stealth(spyArmy, farSpy, corvetteArmy, subArmy);
        Check("... and the turn takes it: 15 and 17, the others as before", said == "15 17 15 14", said);
        NavalStealth.UseForTests(R.Parse(written.Replace("\"LandUnit_Spy\": \"security\"", "\"LandUnit_Spy\": [ \"land\", \"security\" ]"), out _)); NavalStealth.Live = true;
        said = now();
        Check("found by land AND security, whichever is higher: 6 (both), 9 (both), the scout's 5 over the police's 4, and the police's 4 where land has nothing", said == "-6000 -9000 -5000 -4000", said);
        also("");
        Check("the wrong name under securityDetection is said", log.Any(l => l.StartsWith("Warning") && l.Contains("LandUnit_Typo")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));
        Check("no other warning or error", !log.Any(l => l.StartsWith("Error") || l.StartsWith("Warning") && !l.Contains("(no effect)")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        NavalStealth.Settle(new InvalidOperationException("planted by the drill"));
        said = now();
        Check("SWITCHED OFF, the spy is found by the game's own value again", said == "-6000 -9000 -5000 0", said);
        return Finish();
    }

    // every ship 2, the spy 4, the ghosts 2, the corvette (a ship) nothing
    const string Thresholds = @", ""stealthThreshold"": { ""sea"": 2, ""units"": { ""LandUnit_Spy"": 4, ""AirUnit_Ghost"": 2, ""NavalUnit_Corvette"": 0, ""LandUnit_Typo"": 1 } }";
    // SOME HIDDEN UNITS ARE HARDER TO FIND: their threshold is taken off every single detector before anything is added up.
    // Empire 1 in territory 0: land scout 5, buoy 1; naval destroyer 3, patrol plane 2, buoy 2; air scout 3, patrol 1, buoy 4.
    static int Threshold()
    {
        Console.WriteLine("--- HOOKED, WITH THE FILE, AND SOME HIDDEN UNITS ARE HARDER TO FIND ---");
        Check("the feature is live and the log names the thresholds", NavalStealth.Live && log.Any(l => l.Contains("; taken off each detector first - land 0, sea 2, air 0, 4 unit line(s).")), string.Join(" / ", log));
        ResetStealth();
        string said = $"{Regen(subArmy, 0)} {Regen(subArmy, 1)} {Regen(farSub, 2)} {Regen(lone, 3)}";
        Check("the submarine (2): of 3, 2 and 2 only the destroyer has 1 left, 1.5 under the factor; the one under the patrol plane alone REGAINS 3, as where nobody watches", said == "-1000 -1500 3000 3000", said);
        said = $"{Regen(spyArmy, 0)} {Regen(spyArmy, 1)} {Regen(spyArmy, 2)} {Regen(spyArmy, 3)}";
        Check("the spy (4), by the land value, which the game does not keep per detector: the scout's 5 has 1 left, 1.5 under the factor, the buoy's 1 nothing (0 where nobody watches: it is found where it stands now, and regains nothing)", said == "-1000 -1500 -1000 0", said);
        said = $"{Regen(ghost, 0)} {Regen(ghost, 2)} {Regen(ghost, 3)} | {Regen(corvetteArmy, 0)} {Regen(phantom, 0)} {Regen(seaplanes, 0)}";
        Check("the ghosts (2): scout 1 + buoy 2 = 3, then 1, then none is taken; the corvette with its own 0, the phantoms and the seaplanes as before", said == "-3000 -1000 0 | -6000 -8000 -7000", said);
        said = $"{TurnsLeft(subArmy, 0)} {UnderDetection(lone)} {UnderDetection(subArmy)} {TurnsToFull(lone, 3)} {Infiltration(spyArmy, 0)}";
        Check("the turns left, the under-detection test and the infiltration go by the same number", said == $"21 False True 3 1000", said);
        Turn();
        said = Stealth(subArmy, spyArmy, farSpy, lone, ghost, corvetteArmy);
        Check("THE TURN takes exactly that", said == "20 20 20 24 18 15", said);
        ResetStealth();

        // an army with units of two thresholds: the easier one gives it away
        object pair = Army(0, Hidden("NavalUnitDefinition", "NavalUnit_Sub", "U_Sub"), Hidden("NavalUnitDefinition", "NavalUnit_OldSub", "U_Sub"));
        ResetStealth();
        string written = File.ReadAllText(settings);
        Action<string, string> with = (thresholds, more) => { NavalStealth.UseForTests(R.Parse(written.Replace(Thresholds, ", \"stealthThreshold\": " + thresholds) .TrimEnd().TrimEnd('}') + more + "}", out string wrong)); if (wrong != "") throw new Exception(wrong); NavalStealth.Live = true; };
        string both = Regen(pair, 0).ToString();
        with(@"{ ""sea"": 2, ""units"": { ""NavalUnit_OldSub"": 1 } }", "");
        both += " " + Regen(pair, 0) + " " + Regen(subArmy, 0);
        with(@"{ ""sea"": 1, ""units"": { ""NavalUnit_Sub"": 2 } }", "");
        both += " " + Regen(pair, 0) + " " + Regen(subArmy, 0);
        Check("a submarine beside an older one is found as the older one is (2 + 1 + 1 = 4), whichever stands first in the army; alone it loses 1", both == "-1000 -4000 -1000 -4000 -1000", both);
        with(@"{ ""units"": { ""LandUnit_Spy"": 4, ""NavalUnit_Sub"": 3 } }", "");
        said = $"{Regen(mixedArmy, 0)} {Regen(mixedArmy, 3)}";
        Check("a submarine (3) with a spy (4): each by its own value past its own threshold, the higher counts: 1 of the scout, then nothing", said == "-1000 0", said);

        with(@"{ ""units"": { ""LandUnit_Spy"": 0.5 } }", "");
        said = $"{Regen(spyArmy, 0)} {Regen(spyArmy, 1)}";
        object scoutPlane = Unit("AirUnitDefinition", "AirUnit_Watcher", "U_Destroyer");   // regular detection 3
        AddTo(records[0 * E + 1], "SquadronsOnTerritory", scoutPlane);
        Refresh();
        said += $" {Regen(spyArmy, 0)}";
        Call(Get(records[0 * E + 1], "SquadronsOnTerritory"), "Remove", scoutPlane);
        Refresh();
        Check("a spy with 0.5: the scout's 4.5 and the buoy's 0.5, 7.5 under the factor; with an aircraft of 3 on patrol its 2.5 as well", said == "-5000 -7500 -7500", said);

        // the screen's table and the hint
        NavalStealth.UseForTests(R.Parse(written, out _)); NavalStealth.Live = true;
        Call(snapshot, "Start");
        LoadDefinitions();
        ResetStealth(); Round(400);
        said = $"{Against(0, 0)} {AgainstAir(0, 0)} {Against(3, 0)}; {Pin(0, true, 0)}";
        Check("the screen keeps the values before any threshold: they differ per hidden unit", said == "7000 8000 2000; <c=D08F70>6</c>/<c=6EC6FF>7</c>  <c=F2C14E>8</c>", said);
        said = string.Join(" | ", new[] { subArmy, spyArmy, corvetteArmy, balloon, pair }.Select(a => $"{Hint(a, 0)}, {Hint(a, 2)}, {Hint(a, 3)}"));
        Check("THE HINT UNDER THE CURSOR counts with what is left: 1 and 21 turns for the submarine and the spy, none where nothing is left; the corvette and the balloon as before",
              said == "1 21 turns, -, - | 1 21 turns, 1 21 turns, - | 6 4 turns, 5 5 turns, - | 8 3 turns, 3 7 turns, 1 21 turns | 1 21 turns, -, -", said);
        object running = Field(T("Amplitude.Mercury.Sandbox.SandboxManager"), "Sandbox").GetValue(null);
        Action<int> sits = i => running.GetType().GetProperty("LocalEmpireIndex", ALL).SetValue(running, i, null);
        Func<int> inTable = () => ((int[])Field(typeof(NavalStealth), "table").GetValue(null))[2];
        int mine = inTable(); sits(1); Publish(); int theirs = inTable();
        sits(-1); Publish(); theirs += inTable(); sits(0); Publish();
        Check("only the player's own armies get a place in it, since a row costs a look at the whole map: none for another player, or for nobody", mine > 5 && theirs == 0 && inTable() == mine, $"{mine} {theirs}");
        Popup(0, 0);
        Check("the popup says who is harder to find", about.EndsWith("\nHarder to find: Spy (4), Ghost (2), Typo (1) and ships (2), but not Corvette. That much is taken off each detector first; one with nothing left finds nothing."), about);
        Check("the wrong name under stealthThreshold is said", log.Any(l => l.StartsWith("Warning") && l.Contains("1 unit name(s)") == false && l.Contains("LandUnit_Typo")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        // the infrastructure of the city, each built step on its own
        Build("Drill_Listening", "Infrastructure_Listening"); Build("Drill_Radar", "Infrastructure_Radar1", "Infrastructure_Radar2");
        said = $"{Regen(subArmy, 0)} {Regen(ghost, 0)} {Regen(lone, 3)} {Regen(phantom, 0)}";
        Check("INFRASTRUCTURE, each on its own: listening post 5 - 2, radar 2 - 2 and 4 - 2: the submarine 4, the ghosts 5, the phantoms all of it", said == "-4000 -5000 -3000 -14000", said);
        bool told = Round(401);
        said = $"{told} {Hint(subArmy, 0)}, {Hint(subArmy, 2)}, {Hint(subArmy, 3)}";
        Check("... and the hint has it, in every territory of the city", said == "True 4 6 turns, 3 7 turns, 3 7 turns", said);
        Call(Get(city, "SettlementImprovements"), "Clear");

        // security: a scout 3, the buoy 2, the police 4, each less 1 for the spy
        Build("Drill_Police", "Infrastructure_Plain");
        written = written.Replace("\"LandUnit_Balloon\": \"air\"", "\"LandUnit_Balloon\": \"air\", \"LandUnit_Spy\": \"security\"");
        with(@"{ ""units"": { ""LandUnit_Spy"": 1 } }", @", ""securityDetection"": { ""units"": { ""LandUnit_Scout"": 3 }, ""districts"": { ""Extension_Buoy"": 2 }, ""infrastructure"": { ""Infrastructure_Plain"": 4 } }");
        said = $"{Regen(spyArmy, 0)} {Regen(spyArmy, 1)} {Regen(spyArmy, 2)} {Regen(spyArmy, 3)}";
        Check("SECURITY the same: 2 + 1 + 3 = 6, 9 under the factor, 2 + 3 beside a scout, and 3 of the police where nobody stands", said == "-6000 -9000 -5000 -3000", said);
        said = $"{(Round(403) ? "" : "not told ")}{Hint(spyArmy, 0)}, {Hint(spyArmy, 3)}";
        Check("... and the hint", said == "6 4 turns, 3 7 turns", said);
        Call(Get(city, "SettlementImprovements"), "Clear");
        written = File.ReadAllText(settings);
        NavalStealth.UseForTests(R.Parse(written, out _)); NavalStealth.Live = true;

        // who leads can change
        Protect(0, 2, false);
        string ranks = $"{Regen(phantom, 0)} {Regen(ghost, 0)}";
        Check("two hostile empires, air 8 (3 + 1 + 4) and 6 (one hunter): the first leads against the phantoms, the SECOND against the ghosts: 3 against 4", ranks == "-9000 -4000", ranks);
        Protect(0, 2, true);

        // air strikes
        ResetStealth();
        said = $"{Strike(ghost, 0)}, "; ResetStealth(); said += $"{Strike(ghost, 1)}, "; ResetStealth();
        int lines = log.Count(l => l.Contains("aircraft strike territory")); said += Strike(ghost, 2);
        Check("AN AIR STRIKE by the ghosts loses what is left at the target: 3, 1, and where the patrol plane's 1 does not get past their 2 the strike stays hidden, which the log does not mention", said == "seen 18, seen 20, hidden 21" && lines == log.Count(l => l.Contains("aircraft strike territory")), said);
        Check("... and the log says why it is less than the screen", log.Contains("Info: [NavalStealth] hidden aircraft strike territory 0: air detection 3 there past its threshold of 2 - the strike by empire 0 is seen; its stealth goes from 21 to 18"), log.LastOrDefault(l => l.Contains("strike territory 0")) ?? "-");
        object duo = Squadron(0, Hidden("AirUnitDefinition", "AirUnit_Ghost", "U_Sub"), Hidden("AirUnitDefinition", "AirUnit_Phantom", "U_Sub"));
        Call(register, "RegisterSimulationEntity", duo);
        for (int i = 0; i < 2; i++) Call(register, "RegisterSimulationEntity", UnitOf(duo, i));
        ResetStealth();
        said = Strike(duo, 0, 2);
        string line = log.LastOrDefault(l => l.Contains("strike territory 0")) ?? "-";
        ResetStealth(); said += ", " + Strike(duo, 2, 2);
        ResetStealth(); said += $", {Report(ghost, 2)}, {Report(phantom, 2)}";
        Check("a ghost (2) and a phantom (0) together: 3 and 8 are taken; where only the phantom is found the strike is seen, and the ghost alone would be anonymous", said == "seen 18+13, seen 21+20, anonymous, named", said);
        Check("... and the log has the one that is found best", line.Contains("air detection 8 there - the strike"), line);

        // THE NUMBER OF UNITS: the threshold first, then the sum
        const string Half = @", ""unitQuantity"": { ""diminishingFactor"": 0.5 }";
        ResetStealth();
        object fleet = Swarm(1, 0, 1, "NavalUnit_Destroyer", "U_Destroyer", 2);
        with(@"{ ""sea"": 2, ""units"": { ""LandUnit_Spy"": 2 } }", Half);
        said = $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)}";
        Check("three destroyers of 3 past a threshold of 2: 1 + 0.5 + 0.25; the spy (2) by scout 3 and three destroyers of 1: 3 + 0.5 + 0.25 + 0.125", said == "-1750 -3875", said);
        Round(402);
        said = $"{Hint(subArmy, 0)}, {Hint(spyArmy, 0)}, {Hint(spyArmy, 2)}";
        Check("... and the hint", said == "1.75 12 turns, 3.875 6 turns, 3 7 turns", said);
        object armada = Swarm(1, 0, 1, "NavalUnit_Destroyer", "U_Destroyer", 40);
        with("{ }", Half);
        said = Regen(subArmy, 0).ToString();
        with(@"{ ""units"": { ""NavalUnit_Sub"": 3 } }", Half);
        said += $" {Regen(subArmy, 0)} {TurnsToFull(subArmy, 0)}";
        Check("OUTDATED SHIPS, forty-three destroyers of 3: they take 9.999 from an old submarine, and from a modern one (3) nothing: it regains 3 a turn", said == "-9999 3000 3", said);
        foreach (var a in new[] { fleet, armada }) Call(Get(records[0 * E + 1], "ArmiesOnTerritory"), "Remove", a);
        Refresh();
        with("{ }", "");
        said = $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {Regen(ghost, 0)} {Regen(mixedArmy, 0)}";
        Check("an empty stealthThreshold is no threshold", said == "-7000 -6000 -8000 -7000", said);
        NavalStealth.UseForTests(R.Parse(written, out _)); NavalStealth.Live = true;

        var time = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20000; i++) Publish();
        Console.WriteLine(FormattableString.Invariant($"      measured: one table for the screen {time.Elapsed.TotalMilliseconds * 1000 / 20000:F1} us with thresholds (3 empires x 4 territories)"));
        Check("no warning or error in any of it, but for the wrong names in the file", !log.Any(l => l.StartsWith("Error") || l.StartsWith("Warning") && !l.Contains("(no effect)")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        NavalStealth.Settle(new InvalidOperationException("planted by the drill"));
        Changed(404); Round(404);
        said = $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)} {Hint(subArmy, 0)}";
        Check("SWITCHED OFF, the game's own value finds them again", said == "-6000 -6000 6 4 turns", said);
        return Finish();
    }

    static void SetTurn(int turn) { object running = Field(T("Amplitude.Mercury.Sandbox.SandboxManager"), "Sandbox").GetValue(null); running.GetType().GetProperty("Turn", ALL).SetValue(running, turn, null); }
    // one turn of the game from a full 21, for each of 600 turns: what each hidden army has lost
    static int[][] Losses(int seed, params object[] armies)
    {
        Field(T("Amplitude.Mercury.Sandbox.Sandbox"), "WorldSeed").SetValue(null, seed);
        var lost = armies.Select(_ => new int[600]).ToArray();
        for (int turn = 0; turn < 600; turn++)
        {
            SetTurn(turn);
            ResetStealth();
            Turn();
            for (int a = 0; a < armies.Length; a++) lost[a][turn] = 21000 - Value(armies[a], "StealthValue");
        }
        ResetStealth();
        return lost;
    }
    static string Often(int[] lost) => string.Join(" ", lost.GroupBy(x => x).OrderBy(g => g.Key).Select(g => (g.Key / 1000.0).ToString(System.Globalization.CultureInfo.InvariantCulture) + "x" + g.Count()));
    static bool About(int[] lost, int value, double share) => Math.Abs(lost.Count(x => x == value) - 600 * share) < 40;   // a quarter of 600 has a standard deviation of 11, a half 12
    static bool Exactly(int[] lost, ICollection<int> possible) => new HashSet<int>(lost).SetEquals(possible);
    // every loss that detectors rolling 0, 1 or 3 times their strength can make: groups of (strengths, factor), added up, on top of
    // what does not roll. An army has 21 to lose
    static HashSet<int> Totals(int steady, params int[][] groups)
    {
        var totals = new HashSet<int> { steady };
        for (int g = 0; g + 1 < groups.Length; g += 2)
        {
            int[] strengths = groups[g]; double r = groups[g + 1][0] / 1000.0;
            var group = new HashSet<int>();
            for (int way = 0; way < Math.Pow(3, strengths.Length); way++)
            {
                double sum = 0, weight = 1;
                foreach (double s in strengths.Select((x, i) => x * new[] { 0.0, 1, 3 }[way / (int)Math.Pow(3, i) % 3]).OrderByDescending(x => x)) { sum += s * weight; weight *= r; }
                group.Add((int)Math.Floor(sum + 1e-6));
            }
            totals = new HashSet<int>(totals.SelectMany(a => group.Select(b => a + b)));
        }
        return new HashSet<int>(totals.Select(x => Math.Min(21000, x)));
    }
    static string Of(HashSet<int> possible) => " | possible " + string.Join(" ", possible.OrderBy(x => x));

    // THE DETECTORS ROLL: a quarter fail (nothing), a quarter detect three times as much
    static int Critical(bool quantity)
    {
        Console.WriteLine("--- HOOKED, WITH THE FILE, AND EVERY DETECTOR ROLLS" + (quantity ? ", AND THE NUMBER OF UNITS COUNTS ---" : " ---"));
        int[] r = { quantity ? 500 : 0 };
        Check("the feature is live and the log names the chances", NavalStealth.Live && log.Any(l => l.Contains("; each detector rolls every turn - failure 0.25 (x0), success 0.25 (x3).")), string.Join(" / ", log));
        var lost = Losses(11, farSpy, subArmy, spyArmy, ghost, lone, farSub);
        string said = Often(lost[0]);
        Check("ONE SCOUT (5): the spy it watches loses 5 in half of the turns, nothing in a quarter (and regains nothing), 15 in a quarter",
              lost[0].Distinct().Count() == 3 && About(lost[0], 0, 0.25) && About(lost[0], 5000, 0.5) && About(lost[0], 15000, 0.25), said);
        // each detector on the first tile rolls for itself. naval: destroyer 3; patrol plane 2; buoy 2 (the scout gives none)
        var naval = Totals(0, new[] { 3000 }, r, new[] { 2000 }, r, new[] { 2000 }, r);
        said = Often(lost[1]) + Of(naval);
        Check("DESTROYER 3, PATROL PLANE 2 AND BUOY 2 roll apart: the submarine loses every total three separate rolls can make, no other, and 8.75 on average",
              Exactly(lost[1], naval) && Math.Abs(lost[1].Average() - 8750) < 600, said + " | average " + lost[1].Average().ToString("F0"));
        // land: scout 5 and destroyer 3 (one group), the buoy's 1
        var land = Totals(0, new[] { 5000, 3000 }, r, new[] { 1000 }, r);
        Check("the land value: scout 5, destroyer 3 and buoy 1, " + (quantity ? "added with the factor" : "of which the better unit counts, so the destroyer steps in when the scout fails") + ": every possible total and no other", Exactly(lost[2], land), Often(lost[2]) + Of(land));
        var air = Totals(0, new[] { 3000 }, r, new[] { 1000 }, r, new[] { 4000 }, r);
        Check("the air value: scout 3, patrol 1, buoy 4", Exactly(lost[3], air), Often(lost[3]) + Of(air));
        Check("a patrol plane alone (naval 2) rolls like any other: 0, 2 or 6", Exactly(lost[4], new[] { 0, 2000, 6000 }), Often(lost[4]));
        Check("a submarine that nothing detects regains its 3 in every turn", lost[5].All(x => x == -3000), Often(lost[5]));
        int together = Enumerable.Range(0, 600).Count(t => lost[0][t] == 0 && lost[4][t] == 0);
        Check("the scout and the plane, each in its own territory, fail together about one time in sixteen", together > 15 && together < 65, together.ToString());
        Check("the log says a critical roll, and neither whose unit it was nor where", log.Contains("Info: [NavalStealth] turn " + Array.IndexOf(lost[0], 15000) + ": critical roll - a hidden unit is worn down by 15 instead of 5"), log.FirstOrDefault(l => l.Contains("critical roll")));
        Check("... for the first two hundred, and says that it stops", log.Count(l => l.Contains("critical roll - ")) == 200 && log.Count(l => l.Contains("200 critical rolls written")) == 1, log.Count(l => l.Contains("critical roll")).ToString());

        Check("... and of a loss that no roll changed it says nothing", !log.Any(l => { var m = System.Text.RegularExpressions.Regex.Match(l, "worn down by (\\S+) instead of (\\S+)$"); return m.Success && m.Groups[1].Value == m.Groups[2].Value; }), log.FirstOrDefault(l => l.Contains("critical roll")));

        var again = Losses(11, farSpy, subArmy);
        Check("the same map and turns again: the same rolls (nothing is remembered from one pass to the next)", again[0].SequenceEqual(lost[0]) && again[1].SequenceEqual(lost[1]));
        again = Losses(12, farSpy);
        Check("another map: other rolls", !again[0].SequenceEqual(lost[0]) && About(again[0], 0, 0.25), Often(again[0]));

        // the buoy under another id, and nothing else changed: it rolls by its own id, like a unit
        var fGuid = Field(buoy.GetType(), "GUID");
        object its = fGuid.GetValue(buoy);
        fGuid.SetValue(buoy, Activator.CreateInstance(fGuid.FieldType, new object[] { 987654UL }));
        again = Losses(11, farSpy, subArmy);
        fGuid.SetValue(buoy, its);
        int differ = Enumerable.Range(0, 600).Count(t => again[1][t] != lost[1][t]);
        Check("a district rolls by its own id: another buoy on the same spot, and the submarine's losses change in about six turns of ten; the spy that only a scout watches loses the same", again[0].SequenceEqual(lost[0]) && differ > 300 && differ < 450, differ.ToString());

        // everything that is SHOWN is without the dice, whatever the turn
        var shown = new HashSet<string>();
        Call(snapshot, "Start");
        LoadDefinitions();
        for (int turn = 0; turn < 30; turn++)
        {
            SetTurn(turn);
            Changed(300 + turn);
            Round(300 + turn);
            shown.Add($"{Regen(spyArmy, 0)} {Regen(subArmy, 0)} {TurnsLeft(subArmy, 0)} {UnderDetection(farSpy)} {TurnsToFull(farSpy, 2) == int.MaxValue} {Exhausts(subArmy, records[0 * E + 1])} {Infiltration(spyArmy, 0)} {Copied(0)} {Own(0, 1)} {OwnAir(0, 1)} {Hint(farSpy, 2)} {Details(0, 0)}");
        }
        string normal = quantity ? "7500" : "6000";
        Check("what the screens, the hint, the warnings and an infiltration read never rolls: one and the same for thirty turns", shown.Count == 1 && shown.First() == $"-{normal} -7000 3 True True 3 {normal} {normal} of 1 7000 8000 5 5 turns {normal} of 1, own 0, all 0 {normal} 1000", string.Join(" // ", shown));
        Popup(0, 0);
        Check("the popup says that the numbers are without it", about.EndsWith("\nEvery turn and at every air strike, each unit, aircraft and district has a 25% chance to detect nothing and a 25% chance to detect 3 times as much. The numbers shown here do not include that."), about);

        // a strike where one scout (air 3) watches
        Func<object, string[]> strikes = squadron => Enumerable.Range(0, 200).Select(turn => { SetTurn(turn); ResetStealth(); return Strike(squadron, 1); }).ToArray();
        var ghosts = strikes(ghost); var phantoms = strikes(phantom);
        said = string.Join(", ", ghosts.GroupBy(x => x).OrderBy(g => g.Key).Select(g => g.Key + " x" + g.Count()));
        Check("AN AIR STRIKE meets a detector that rolls too: one that fails has not found it and the strike stays anonymous, else it is seen and costs 3 or 9", ghosts.Distinct().OrderBy(x => x).SequenceEqual(new[] { "hidden 21", "seen 12", "seen 18" }) && ghosts.Count(x => x == "seen 18") > 75 && ghosts.Count(x => x == "seen 18") < 125, said);
        int same = Enumerable.Range(0, 200).Count(i => ghosts[i] == phantoms[i]);
        Check("two squadrons that strike the same place in the same turn are not seen or missed together", same > 40 && same < 110, same.ToString());
        SetTurn(7);
        Func<ulong, string> sameTurn = id => { strikeId = id; ResetStealth(); string what = Strike(ghost, 1); strikeId = 0; return what; };
        var row = Enumerable.Range(0, 200).Select(i => sameTurn((ulong)(500000 + i))).ToArray();
        Check("THE SAME SQUADRON STRIKING AGAIN IN THE SAME TURN is not seen or missed as the time before: all three outcomes, about as often", row.Distinct().Count() == 3 && row.Count(x => x == "seen 18") > 75 && row.Count(x => x == "seen 18") < 125, string.Join(", ", row.GroupBy(x => x).Select(g => g.Key + " x" + g.Count())));
        Check("... and a strike with the same id in the same turn has the same rolls", row.SequenceEqual(Enumerable.Range(0, 200).Select(i => sameTurn((ulong)(500000 + i)))));
        Check("... and the log has both numbers when they differ, one when they do not", log.Any(l => l.Contains("strike territory 2: air detection 9 there (critical roll, normally 3) - the strike by empire 0 is seen; its stealth goes from 21 to 12"))
              && log.Any(l => l.Contains("strike territory 2: air detection 3 there - the strike")), log.LastOrDefault(l => l.Contains("strike territory")));

        var fStatus = Field(buoy.GetType(), "DistrictStatus");
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 1));
        Refresh();
        lost = Losses(11, subArmy);
        var two = Totals(0, new[] { 3000 }, r, new[] { 2000 }, r);
        Check("an inactive buoy does not roll: destroyer and plane alone", Exactly(lost[0], two), Often(lost[0]) + Of(two));
        fStatus.SetValue(buoy, Enum.ToObject(fStatus.FieldType, 0));
        Refresh();

        Build("Drill_Listening", "Infrastructure_Listening");
        lost = Losses(11, subArmy, farSub);
        naval = Totals(5000, new[] { 3000 }, r, new[] { 2000 }, r, new[] { 2000 }, r);
        Check("INFRASTRUCTURE DOES NOT ROLL: a listening post (5) alone takes 5 in every turn, and 5 on top of every total of the others", lost[1].All(x => x == 5000) && Exactly(lost[0], naval), Often(lost[1]) + " | " + Often(lost[0]) + Of(naval));
        Call(Get(city, "SettlementImprovements"), "Clear");

        string written = File.ReadAllText(settings);
        Action<string, string> with = (units, more) => { NavalStealth.UseForTests(R.Parse(written.Replace("\"LandUnit_Balloon\": \"air\"", "\"LandUnit_Balloon\": \"air\"" + units).TrimEnd().TrimEnd('}') + more + "}", out string wrong)); if (wrong != "") throw new Exception(wrong); NavalStealth.Live = true; };
        with("", @", ""stealthThreshold"": { ""sea"": 2, ""units"": { ""LandUnit_Spy"": 2, ""AirUnit_Ghost"": 2 } }");
        lost = Losses(11, subArmy, spyArmy, ghost, lone, corvetteArmy);
        naval = Totals(0, new[] { 1000 }, r); land = Totals(0, new[] { 3000, 1000 }, r); air = Totals(0, new[] { 1000 }, r, new[] { 2000 }, r);
        Check("THE THRESHOLD COMES FIRST, the roll is of what it left: of 3, 2 and 2 only the destroyer's 1 rolls for the submarine (0, 1 or 3); the spy's scout 3 and destroyer 1; the ghosts' scout 1 and buoy 2",
              Exactly(lost[0], naval) && Exactly(lost[1], land) && Exactly(lost[2], air), Often(lost[0]) + Of(naval) + " || " + Often(lost[1]) + Of(land) + " || " + Often(lost[2]) + Of(air));
        Check("... and an outdated detector has nothing to triple: the submarine under the patrol plane (2 - 2) regains 3 in every turn", lost[3].All(x => x == -3000), Often(lost[3]));
        SetTurn(Array.IndexOf(lost[0], 3000)); ResetStealth();
        said = $"{Regen(subArmy, 0)} {Regen(spyArmy, 0)}";
        Check("... and what is shown is what it left, without the roll", said == "-1000 " + (quantity ? "-3500" : "-3000"), said);
        shown.Clear();
        for (int turn = 0; turn < 30; turn++) { SetTurn(turn); ResetStealth(); Publish(); shown.Add(Hint(subArmy, 0)); }
        Check("... and the hint, which has a row of its own for an army with a threshold, never rolls", shown.Count == 1 && shown.First() == "1 21 turns", string.Join(" // ", shown));
        ghosts = strikes(ghost);
        Check("... and in a strike: 3 - 2 = 1, times 0, 1 or 3", ghosts.Distinct().OrderBy(x => x).SequenceEqual(new[] { "hidden 21", "seen 18", "seen 20" }) && log.Any(l => l.Contains("air detection 3 there past its threshold of 2 (critical roll, normally 1) - the strike")), string.Join(" ", ghosts.Distinct()));

        with(", \"LandUnit_Spy\": \"security\"", @", ""securityDetection"": { ""units"": { ""LandUnit_Scout"": 4 }, ""districts"": { ""Extension_Buoy"": 2 } }");
        lost = Losses(11, spyArmy);
        var security = Totals(0, new[] { 4000 }, r, new[] { 2000 }, r);
        Check("the security value rolls too: a scout's 4 and a buoy's 2 apart", Exactly(lost[0], security), Often(lost[0]) + Of(security));

        // units that are found already: they have nothing to lose, and the log does not speak of them
        with("", "");   // and the count of the lines starts again
        int before = log.Count(l => l.Contains("critical roll - "));
        for (int turn = 0; turn < 40; turn++) { SetTurn(turn); SetStealth(0); Turn(); }
        Check("a unit that is found already loses nothing, and the log says nothing", log.Count(l => l.Contains("critical roll - ")) == before, log.LastOrDefault(l => l.Contains("critical roll - ")));
        for (int turn = 0; turn < 40; turn++) { SetTurn(turn); ResetStealth(); Turn(); }
        Check("... and the same turns with stealth left do give lines", log.Count(l => l.Contains("critical roll - ")) > before + 20);

        // the third empire's hunter (naval 9) rolls as well, and whoever is best THEN leads
        with("", "");
        Protect(0, 2, false);
        lost = Losses(11, subArmy);
        naval = Totals(0, new[] { 3000 }, r, new[] { 2000 }, r, new[] { 2000 }, r);
        var led = new HashSet<int>(naval.SelectMany(a => new[] { 0, 9000, 27000 }.Select(b => Math.Min(21000, Math.Max(a, b)))));
        Check("two hostile empires: when the hunter that leads (9) fails, the first empire's 7 in all its rolls takes its place", Exactly(lost[0], led), Often(lost[0]) + Of(led));
        Protect(0, 2, true);

        Check("no warning or error in any of it, but for the wrong names in the file", !log.Any(l => l.StartsWith("Error") || l.StartsWith("Warning") && !l.Contains("(no effect)")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));
        NavalStealth.Settle(new InvalidOperationException("planted by the drill"));
        lost = Losses(11, farSpy, subArmy);
        Check("SWITCHED OFF: 5 and 6 in every turn, the game's own", lost[0].All(x => x == 5000) && lost[1].All(x => x == 6000), Often(lost[0]) + " | " + Often(lost[1]));
        return Finish();
    }

    static string settings;   // the drill's haf_naval_stealth.json
    // THE NUMBER OF UNITS, factor 0.5: the strongest in full, the next for half, the next for a quarter
    static int Quantity()
    {
        Console.WriteLine("--- HOOKED, WITH THE FILE, AND THE NUMBER OF UNITS COUNTS ---");
        Check("the feature is live and the log names the factor", NavalStealth.Live && log.Any(l => l.Contains("every further unit counts for this much of the one before it: 0.5")), string.Join(" / ", log));
        ResetStealth();
        Func<string> now = () => $"{Regen(spyArmy, 0)} {Regen(subArmy, 0)} {Regen(ghost, 0)} {Regen(mixedArmy, 0)}";
        string said = now();
        // land: scout 5 + half the destroyer's 3 + buoy 1; naval: destroyer 3, patrol plane 2, buoy 2; air: scout 3, patrol 1, buoy 4
        Check("a scout and a destroyer: the spy loses 7.5 (5 + 1.5 + the buoy's 1), the submarine 7 and the ghosts 8 as before (one unit gives each), the mixed army 7.5", said == "-7500 -7000 -8000 -7500", said);
        said = $"{Regen(spyArmy, 1)} {Regen(subArmy, 1)} | {Regen(spyArmy, 2)} | {Regen(spyArmy, 3)}";
        Check("under a 1.5 detection factor the further units too: 11.25 (7.5 x 1.5); one scout alone 5; a plane that detects nothing: nothing to lose (and nothing regained: the game asks for that where the army stands)", said == "-11250 -7500 | -5000 | 0", said);
        said = $"{TurnsLeft(spyArmy, 0)} {TurnsLeft(subArmy, 0)} {Exhausts(spyArmy, records[0 * E + 1])} {Infiltration(spyArmy, 0)} {Activity((0, spyArmy))}";
        Check("the counts of turns, the infiltration and the owner's warning follow: 21 / 7.5 = 3 turns, detection 7.5", said == "3 3 3 7500 0:3", said);

        Call(snapshot, "Start");
        LoadDefinitions();
        bool told = Round(300);
        said = $"{Copied(0)}; {Copied(1)}; {Copied(2)}; {Copied(3)}";
        Check("the screen's own copy has the same land values, and whose they are", told && said.StartsWith("7500 of 1; 11250 of 1; 5000 of 1; 0 of "), said);
        said = Hint(spyArmy, 0) + "; " + Hint(spyArmy, 2) + "; " + Hint(subArmy, 0);
        Check("the hint under the cursor: 7.5 and 3 turns for the spy, 5 and 5 where one scout watches; the submarine 7 and 3", said == "7.5 3 turns; 5 5 turns; 7 3 turns", said);
        said = Details(0, 0) + " | " + Details(0, 1) + " | " + AtTile(0);
        Check("the popup's request and the value under the cursor, through the game's own methods", said == "7500 of 1, own 0, all 0 7500 1000 | 1000 of 2, own 7500, all 0 7500 1000 | 7500 0", said);

        // empire 2 (no agreement any more) brings four scouts next to its hunter: 5 + 2.5 + 1.25 + 0.625 + 1/16 = 9.4375. By
        // its best unit it is the weaker one, 5 against empire 1's 6
        Protect(0, 2, false);
        object scouts = Swarm(2, 0, 0, "LandUnit_Scout", "U_Scout", 4);
        said = now();
        Check("ANOTHER EMPIRE LEADS BY NUMBER, though the game's own pick is empire 1: the spy -9.437; the submarine -9 (the hunter); the ghosts -9.281 (its air: hunter 6 + 1.5 + 0.75 + 0.375 + ...)",
              said == $"-9437 -9000 {-(6000 + 1500 + 750 + 375 + 187)} -9437", said);
        told = Round(301);
        said = Copied(0) + "; " + Details(0, 0);
        Check("... and the screen and the popup name that empire", told && said == "9437 of 2; 9437 of 2, own 0, all 0 7500 9437", said);
        Protect(0, 2, true);
        said = $"{now()} {(Round(302) ? Copied(0) : "not told")} {Details(0, 0)}";
        Check("an agreement with that empire: its number does not count against you, and the popup still lists it", said == "-7500 -7000 -8000 -7500 7500 of 1 7500 of 1, own 0, all 0 7500 9437", said);

        // SWARMING: two more destroyers of empire 1, as an army of their own
        object swarm = Swarm(1, 0, 1, "NavalUnit_Destroyer", "U_Destroyer", 2);
        said = now();
        Check("TWO MORE DESTROYERS, in another army: the submarine -9.25 (3 + 1.5 + 0.75, patrol 2, buoy 2), the spy -8.625 (5 + 1.5 + 0.75 + 0.375, buoy 1), the ghosts still 8", said == "-8625 -9250 -8000 -9250", said);
        said = $"{Regen(swarm, 0)}";
        Check("the destroyers themselves cannot hide: the game's own number for them (empire 2's best scout, 5), and none of the walks", Value(swarm, "StealthMax") == 0 && said == "-5000", said);
        Publish();
        said = $"{Own(0, 1)} {NavalStealth.Own(R.LandValue, 0, 1)} {Against(0, 0)} {NavalStealth.Against(R.LandValue, 0, 0)}";
        Check("... and the table has both", said == "9250 8625 9250 8625", said);
        ResetStealth(); Turn();
        said = Stealth(subArmy, spyArmy, ghost, farSpy);
        Check("THE TURN takes exactly that: 21 -> 11.75, 12.375, 13, and 16 where one scout watches", said == "11.75 12.375 13 16", said);
        ResetStealth();
        // a factor for each value: the same world under the same file with other factors, then the first ones again
        string written = File.ReadAllText(settings);
        Action<string> factors = f => { NavalStealth.UseForTests(R.Parse(written.Replace("\"diminishingFactor\": 0.5", "\"diminishingFactor\": " + f), out _)); NavalStealth.Live = true; };
        factors("{ \"naval\": 1 }");
        Call(ancillary, "Dirtyfy");
        said = $"{now()} {(Round(3020) ? Copied(0) : "not told")}";
        Check("A FACTOR FOR NAVAL ALONE, 1: three destroyers 9, the submarine -13; the spy -6 and the ghosts -8 as in the game, and the screen's land value the game's own", said == "-6000 -13000 -8000 -13000 6000 of 1", said);
        factors("{ \"land\": 1, \"air\": 0.5 }");
        Call(ancillary, "Dirtyfy");
        said = $"{now()} {(Round(3021) ? Copied(0) : "not told")}";
        Check("... and for land and air alone: the spy -15 (5 + 3 x 3, buoy 1), the submarine the game's 7, the ghosts -8", said == "-15000 -7000 -8000 -15000 15000 of 1", said);
        factors("0.5");
        Check("... and the first file again gives the first numbers", now() == "-8625 -9250 -8000 -9250", now());
        ResetStealth();
        // a unit that changes the LAND value alone, and not the game's own number: the screen must hear of it
        Round(303);
        object watch = Swarm(1, 0, 0, "LandUnit_Watch", "U_Hunter", 1);
        told = Round(304);
        said = $"{told} {Copied(0)} {Value(records[0 * E + 1], "DetectionForTerritory")} {Against(0, 0)}";
        Check("a watchman more (1, for a sixteenth): the game's own value stays 6, and the screen is told of 8.687", said == "True 8687 of 1 6000 9250", said);
        Check("nothing more happened: the screen is not told", !Round(305));

        // patrols are a category of their own: two planes with a regular 1 beside the one that has none
        AddTo(records[0 * E + 1], "SquadronsOnTerritory", Unit("AirUnitDefinition", "AirUnit_Eye", "U_Hunter"));
        AddTo(records[0 * E + 1], "SquadronsOnTerritory", Unit("AirUnitDefinition", "AirUnit_Eye", "U_Hunter"));
        Refresh();
        said = now();
        Check("TWO MORE PLANES ON PATROL count apart from the armies, their best in full: the spy -10.187 (+ 1 + 0.5), the submarine still -9.25, the ghosts -8.75 (3, planes 1 + 0.5 + 0.25, buoy 4)", said == "-10187 -9250 -8750 -10187", said);
        // now two planes and a scout give air, so the air value has further units to count
        factors("{ \"naval\": 1 }"); said = now();
        factors("{ \"air\": 0.5 }"); said += " | " + now();
        factors("0.5");
        Check("a factor for naval alone leaves the air value alone (the ghosts -8, the submarine -13), and one for air alone the naval value (-8.75 and -7)", said == "-7000 -13000 -8000 -13000 | -7000 -7000 -8750 -7000", said);
        Protect(0, 2, false);
        said = $"{now()} {(Round(306) ? Copied(0) : "not told")} {Details(0, 0)}";
        Check("the third empire (9.437) is hostile again and does not lead: 10.187 of empire 1 stands, for the rule and the screens; for the ghosts it leads with 8.812 (hunter 6, scouts 1.5 + 0.75 + 0.375 + 0.1875)",
              said == "-10187 -9250 -8812 -10187 10187 of 1 10187 of 1, own 0, all 0 10187 9437", said);
        object lookout = Swarm(2, 2, 0, "LandUnit_Scout", "U_Scout", 1);
        said = $"{(Round(307) ? Copied(2) : "not told")} {Regen(spyArmy, 2)}";
        Check("two empires with the same 5: the first of them is named, as the game does it", said == "5000 of 1 -5000", said);
        Call(Get(records[2 * E + 2], "ArmiesOnTerritory"), "Remove", lookout); Refresh();
        Protect(0, 2, true);
        ResetStealth();
        said = Strike(ghost, 0);
        Check("an air strike meets the same air value: 21 -> 12.25", said == "seen 12.25", said);

        // a second buoy: of the districts the best alone counts
        object second = New("District");
        Set(second, "DistrictDefinition", Definition(ConcreteDistrictDefinition(), "Extension_Buoy"));
        Tag(second, "D_Buoy"); Tag(second, "GameEffect_DistrictStatus_None");
        AddTo(records[0 * E + 1], "DistrictsOnTerritory", second);
        Refresh(); ResetStealth();
        said = now();
        Check("a second buoy adds nothing: districts keep the game's rule", said == "-10187 -9250 -8750 -10187", said);

        // a big fleet: more than the drill's first buffers hold, and the limit
        object fleet = Swarm(1, 0, 1, "NavalUnit_Destroyer", "U_Destroyer", 40);
        said = now();
        Check("forty destroyers more: the submarine -9.999 and never 10 (twice the 3, + 2 + 2, cut to the thousandth)", said.Split(' ')[1] == "-9999", said);
        object flagship = Swarm(1, 0, 1, "NavalUnit_Hunter", "U_Hunter", 1);
        said = now();
        Check("the strongest ship comes last, behind the forty, and still leads: 9 + half of 5.999, + 2 + 2 = 15.999", said.Split(' ')[1] == "-15999", said);
        foreach (var a in new[] { flagship, fleet, watch, swarm }) Call(Get(records[0 * E + 1], "ArmiesOnTerritory"), "Remove", a);
        Refresh();
        said = now();
        Check("the fleet gone: -9 for the spy (5 + 1.5 + buoy 1 + planes 1.5), -7 for the submarine", said == "-9000 -7000 -8750 -9000", said);
        Check("no warning or error in any of it, but for the two wrong names in the file", !log.Any(l => l.StartsWith("Error") || l.StartsWith("Warning") && !l.Contains("(no effect)")), string.Join(" / ", log.Where(l => !l.StartsWith("Info"))));

        var time = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20000; i++) Publish();
        Console.WriteLine(FormattableString.Invariant($"      measured: one table for the screen {time.Elapsed.TotalMilliseconds * 1000 / 20000:F1} us with the number of units counted (3 empires x 4 territories)"));

        // the screens' hooks fail, the rule's do not: the game's own pick AND value on every screen, never one without the other
        Protect(0, 2, false);
        said = $"{Regen(spyArmy, 0)} {(Round(308) ? Copied(0) : "not told")}";
        Check("empire 2 leads by number (9.437 against 9), empire 1 by its best units (7 against 5)", said == "-9437 9437 of 2", said);
        bool threw = Throws(() => NavalStealth.PickBest(ancillary, "no empire", 0, -1)) != "";   // what the plugin asks of it fails while a screen copies, and so does the game's own pick
        Check("a screen's call that fails switches the screens' part off, not the rule", threw && !NavalStealth.ScreensCount && NavalStealth.Live);
        // nothing is said to have changed: that every screen copies again now is the plugin's own doing
        said = $"{Regen(spyArmy, 0)} | {(Round(309) ? Copied(0) : "not told")}; {Copied(1)}; {Details(0, 0)}; {AtTile(0)}"; string game = GameSays();
        Check("THE SCREENS' PART ALONE FAILS: the rule still takes 9.437, and every screen gives the game's own 7 of empire 1", said == "-9437 | " + game && game.StartsWith("7000 of 1; "), said + "   the game: " + game);
        Check("... they copy again that once, not every round", !Round(3090));
        NavalStealth.ScreensReady();
        Check("... and it stays off", !NavalStealth.ScreensCount);
        NavalStealth.ScreensCount = true;
        var copy = AccessTools.Method(GameBinding.StealthAncillary, "ProcessStealthTerritoryDetectionDetails");
        var other = new Harmony("haf.drill.navalstealth.otherscreens");
        string repatch = Throws(() => other.Patch(copy, transpiler: new HarmonyMethod(typeof(NavalStealthGameDrill), nameof(SplitDetectionRead))));
        said = $"{repatch}|{Details(0, 0)}";
        Check("another mod that changes one of the four later can still install, and switches the screens' part off, not the rule", said.StartsWith("|7000 of 1") && !NavalStealth.ScreensCount && NavalStealth.Live, said);
        other.Unpatch(copy, HarmonyPatchType.Transpiler, other.Id);
        NavalStealth.ScreensCount = true;
        Func<int, int, string> expecting = (picks, reads) => Throws(() => Hk_NavalStealthLandShown.Sites(PatchProcessor.GetOriginalInstructions(copy), copy, picks, reads));
        said = $"{expecting(1, 3)}|{expecting(1, 2)}|{expecting(0, 3)}";
        Check("a game that changed is refused by name: one read more, or one pick less, than expected", said == "|ProcessStealthTerritoryDetectionDetails: 1 pick(s) of the best detection and 3 read(s) of it, expected 1 and 2|ProcessStealthTerritoryDetectionDetails: 1 pick(s) of the best detection and 3 read(s) of it, expected 0 and 3", said);

        // off: the game's own numbers everywhere, the screens too
        NavalStealth.Settle(new InvalidOperationException("planted by the drill"));
        Changed(310);
        said = $"{now()} | {(Round(310) ? Copied(0) : "not told")} | {Details(0, 0)} | {AtTile(0)}";
        Check("SWITCHED OFF, everything is the game's again: 7 for all of them (scout 5, plane 1, buoy 1), in the rule, on the screen and in the popup", said == "-7000 -7000 -7000 -7000 | 7000 of 1 | 7000 of 1, own 0, all 0 7000 5000 | 7000 0", said);
        return Finish();
    }

    public static IEnumerable<CodeInstruction> SplitDetectionRead(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.opcode == System.Reflection.Emit.OpCodes.Ldflda && Equals(instruction.operand, NavalStealth.BoundForTests.Detection))
                yield return new CodeInstruction(System.Reflection.Emit.OpCodes.Nop);
        }
    }

    static string Throws(Action a) { try { a(); return ""; } catch (Exception ex) { return ex.Message; } }

    static int Finish()
    {
        Console.WriteLine($"{checks} checks, {fails} failed");
        Console.WriteLine(fails == 0 ? "DRILL PASS" : "DRILL FAIL");
        return fails == 0 ? 0 : 1;
    }
}
