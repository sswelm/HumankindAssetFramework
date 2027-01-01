// NavalStealthPatch.cs — added detection values, naval, air and security, that wear hidden ships, aircraft and spies down (2026-12-29, the others 2026-12-30).
//
// The game has ONE detection value per empire and territory, and every hidden army or squadron in a territory loses
// that many stealth points a turn to the highest hostile one (StealthAncillary, decompiled 2026-12-29). A submarine is
// found by a spy catcher exactly as fast as by a destroyer. haf_naval_stealth.json in BepInEx/config adds a naval,
// an air and a security value; the rules and the file's format are in NavalStealthRules.cs, this file is the glue. Without the file every
// hook here is inert and the game's own code runs.
//
// NOTHING is added to the game's data or to a save: the added values are not simulation properties. They are computed when
// they are asked for, from what the simulation holds at that moment (who stands in the territory, the regular detection
// each has, what its city has built, the file). Adding a property was tried first and works (the engine finds properties by name in tables a
// plugin can extend), but a data asset that NAMES a property the engine does not know stops the game's descriptor
// compile with an exception, so the mod's data could never have used it without this plugin installed.
//
//   1. THE RULE (simulation thread). Eleven places in the game read "the best hostile detection in this territory" for
//      one hidden army or squadron: the turn's stealth loss, the under-detection test, the turns-left counts, the
//      two warnings, infiltration experience. Each read is `best.DetectionForTerritory.Value`; the transpiler puts a
//      branch in front of it. While the feature is not live the branch falls through to the game's own two
//      instructions. When it is live the value comes from RawAgainst(best, the army): the regular value, the naval
//      one, the air one, the security one, or the highest of those that find it, by the army's units.
//   2. THE TABLE (simulation thread, once per simulation frame while the screen's data is being copied). Every
//      empire's added detection values in every territory, and the best hostile one against every empire, in one int array
//      that is replaced whole. It is made BEFORE the game copies its own numbers for the screen, never after: the
//      game copies once per frame, and a frame passes only when something happened, so a table made afterwards (or
//      held back by a timer) would stay unseen until the next event.
//   3. AN AIR STRIKE (simulation thread). The game looks at a hidden squadron where it is BASED, once a turn, and a
//      strike takes that state over: nothing at the target counts. While the feature is live, the strike's own step
//      that asks "is this squadron hidden" is followed by one more: the best hostile air value of the target's
//      territory is taken off the aircraft that strike, and at 0 the strike is not hidden (see Strike).
//   4. THE NUMBER OF UNITS ("unitQuantity" in the file). Each value with a factor then counts every unit and every aircraft on
//      patrol, each weaker one for less (NavalStealthRules.Together). The added values are computed here
//      anyway; the LAND value stays the game's own, with what the further units add put on top (LandOf). The rule reads
//      it through point 1. For the screens the game's pick of the best hostile empire and the three places that copy the
//      land value for the main thread get the same number, all of them or none (Hk_NavalStealthLandShown).
//   5. CRITICAL ROLLS ("criticalDetection" in the file). Where stealth is taken - the two reads of the turn's loss, and
//      the strike's own step - each unit, aircraft on patrol and district rolls (NavalStealthRules.Dice): RawLoss there,
//      RawAgainst at the seven others. Whether an army is under detection is asked without the dice, so one that every
//      detector failed to find loses nothing and does not regain either.
//   6. THE SCREEN (main thread). The Intelligence screen's pin, its tooltip and the selected territory's line get the
//      added values from that table behind the game's own text. Display only.
//
// All-or-none for the rule of point 1: every target method is checked BEFORE anything is patched (Prepare), and one that does not have the
// expected reads switches the whole feature off with one warning. A game that renames a member never gets half a rule.
//
// Not covered, said: the stealth-activity warning to a territory's owner is decided for ONE foreign hidden army (the
// game picks the one with the least stealth before it looks at detection), so with a submarine and a spy both there
// and only a scout watching, the owner gets no warning although the spy is being found; the AI still plans its
// ships' retreats by the regular value, without the number of units; the breakdown lines inside the stealth tooltip still quote the
// game's regular value, without what further units add and before any threshold (the totals beside them are right); a battle's own tile detection (DetectionRange)
// is another mechanic and is untouched.

using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using BepInEx;
using HarmonyLib;
using R = HumankindAssetFramework.NavalStealthRules;

namespace HumankindAssetFramework
{
    internal static class NavalStealth
    {
        /// <summary>
        /// Read by the rewritten game methods themselves, at every detection read: false = the game's own two
        /// instructions run and nothing of this file is called. True only after the file was read, at least one
        /// unit can be worn down by an added value, and EVERY target method was rewritten.
        /// </summary>
        public static volatile bool Live;
        /// <summary>What the rewritten methods call in front of each read (a call, so no member of this class is looked up by name).</summary>
        public static bool IsLive() => Live;

        static volatile R.Config config;      // read once per process, replaced whole, never mutated
        static volatile Bind bind;            // resolved on the main thread before anything is patched; read-only afterwards
        static volatile bool wanted;          // the file asks for the feature; Live follows once every method is rewritten
        static bool failed;                   // guarded by rewrittenMethods, as is hookedSaid
        static bool hookedSaid;
        // Harmony runs a transpiler again whenever ANYTHING patches its method again (HAF's own table hook does, on
        // the turn pass), so runs cannot be counted: the methods themselves are remembered.
        [Locked("the transpiler runs wherever a later patch is applied from")]
        [ProcessLived("the target methods whose rewrite has run without a failure")]
        static readonly HashSet<MethodBase> rewrittenMethods = new HashSet<MethodBase>();

        sealed class Facts { public string Name = ""; public R.UnitClass Class; public R.Kind RevealedBy; public int Threshold; }
        sealed class ByReference : IEqualityComparer<object>
        {
            public static readonly ByReference Instance = new ByReference();
            bool IEqualityComparer<object>.Equals(object a, object b) => ReferenceEquals(a, b);
            int IEqualityComparer<object>.GetHashCode(object o) => RuntimeHelpers.GetHashCode(o);
        }
        // Keyed by the definition OBJECT, by reference: a definition is a Unity object, and its Equals and name are
        // main-thread calls this simulation-thread code must never make.
        [ProcessLived("unit definition -> its name, class and line of the file; a data reload leaves the old definitions' entries behind, a few hundred small records")]
        static readonly ConcurrentDictionary<object, Facts> unitFacts = new ConcurrentDictionary<object, Facts>(ByReference.Instance);
        [ProcessLived("district or infrastructure definition -> its name; as unitFacts")]
        static readonly ConcurrentDictionary<object, string> definitionNames = new ConcurrentDictionary<object, string>(ByReference.Instance);

        // [0] = empires, [1] = territories, [2] = how many hidden armies it lists, then for naval, for air, for security and for land (0 unless the number of units counts): own[t * E + e], against[t * E + e]; then the
        // HIDDEN ARMIES the game's own number is not enough for, four numbers each: the two halves of the army's id, its kind, and where its
        // own row starts (0 = it has none). An army with a stealth threshold has a row, one number per territory: the detection
        // that is left against it. No other number here has a threshold taken off. Replaced whole by the
        // simulation thread, read by the main thread; a new session zeroes the old one (no empires = no values).
        [SessionScoped]
        static volatile int[] table;
        static int publishedFrame = -1;       // simulation thread only: the simulation frame the table was made for
        static volatile bool censusDone;

        // ---- the game's members, resolved once on the main thread; a missing one throws with its name ----
        static Type Need(Type t, string name) => t ?? throw new InvalidOperationException("the game type " + name + " was not found");
        // names of their own: the binding gate follows a helper by NAME
        static FieldInfo NavalField(Type t, string name) =>
            AccessTools.Field(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name} not found");
        internal static MethodInfo NavalMethod(Type t, string name) =>
            (t == null ? null : AccessTools.Method(t, name)) ?? throw new InvalidOperationException($"{t?.Name ?? "a game type"}.{name}() not found");

        /// <summary>
        /// A compiled reader for a member path ("Field" or "StructField.Leaf"). A member that is missing, or a
        /// reader that cannot be built, throws by name now, on the main thread: the feature then stays off and
        /// the game's own rule runs, and nothing is ever read as null on the simulation thread.
        /// </summary>
        static Func<object, int> ReadNumber(Type t, string path) =>
            FastMember.Getter<int>(t, path) ?? throw new InvalidOperationException($"{t.Name}.{path} cannot be read as a number");
        static Func<object, object> ReadValue(Type t, string path) =>
            FastMember.Getter<object>(t, path) ?? throw new InvalidOperationException($"{t.Name}.{path} cannot be read");

        internal sealed class Bind
        {
            public readonly Type UnitCollection, MajorEmpire, Squadron;
            public readonly FieldInfo Detection;            // MajorEmpireTerritory.DetectionForTerritory: what the rewritten reads load
            public readonly MethodInfo PropertyValue;       // Property.get_Value
            public readonly MethodInfo FromRaw;             // FixedPoint.FixedPointFromRawValue(int)
            public readonly MethodBase[] Targets;
            public readonly Func<object, int> Regular, Factor, UnitDetection, DistrictDetection, EmpireIndex;
            public readonly Func<object, object> Units, EmpireReference, EmpireEntity, UnitDefinition, UnitSpawnType, UnitName,
                                                 Armies, Squadrons, Districts, TerritoryReference, TerritoryEntity,
                                                 DistrictDefinition, DistrictStatus, DistrictName, Relations, Abilities,
                                                 CarrierReference, ArmyEntity, EmpireArmies, Id,
                                                 CentreReference, DistrictEntity, CityReference, CityEntity, CityEmpire, CityImprovements, InfrastructureName;
            public readonly Func<object, int> ImprovementCount;
            public readonly Func<object, int, object> Improvement;   // (the city's list, i) -> what is built of family i, first to last
            public readonly Func<object, int> StealthLeft, StealthMost;
            public readonly Func<object, object> UnitId, DistrictId;
            public readonly Func<int> Seed, Turn;           // the map's random seed and the running turn: what the game rolls its own dice with
            public readonly MethodBase TurnPass;            // of the targets, the one whose reads TAKE stealth
            public readonly List UnitList, ArmyList, DistrictList;
            public readonly Func<object, int> TerritoryIndex;
            public readonly MethodInfo Dirtyfy;
            public readonly Func<object, int, object> Embassy;
            public readonly ulong Protect;
            public readonly FieldInfo Ancillary, AllTerritories, MajorEmpires, Running;   // Running: SandboxManager.Sandbox, the session
            public readonly Func<object, int> Player;            // its LocalEmpireIndex: who sits at this computer
            public readonly MethodInfo Pick;                // StealthAncillary.GetBestStealthDetection(observer, territory, excluded)
            public readonly Func<object, object, int, int, object> GamePick;   // the same, to call
            public readonly MethodInfo GetDatabase;
            public readonly Type Constructible, UnitDefinitionType, DistrictDefinitionType, InfrastructureType;

            /// <summary>Count and item of one closed ReferenceCollection type.</summary>
            public sealed class List
            {
                public readonly Func<object, int> Count;
                public readonly Func<object, int, object> Item;
                public List(Type t)
                {
                    Count = ReadNumber(t, "Count");
                    Item = IntCall(t.GetMethod("get_Item", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(int) }, null)
                                   ?? throw new InvalidOperationException($"{t.Name} has no indexer"));
                }
            }

            public Bind()
            {
                Type met = Need(GameBinding.MajorEmpireTerritory, "MajorEmpireTerritory"), property = Need(GameBinding.SimulationProperty, "Property"),
                     fixedPoint = Need(GameBinding.FixedPoint, "FixedPoint"), unit = Need(GameBinding.SimUnit, "Unit"),
                     district = Need(GameBinding.SimDistrict, "District"), territory = Need(GameBinding.SimTerritory, "Territory"),
                     empire = Need(GameBinding.SimEmpire, "Empire"), relation = Need(GameBinding.DiplomaticRelation, "DiplomaticRelation"),
                     ambassy = Need(GameBinding.DiplomaticAmbassy, "DiplomaticAmbassy"), ability = Need(GameBinding.DiplomaticAbility, "DiplomaticAbility"),
                     sandbox = Need(GameBinding.Sandbox, "Sandbox"), ancillary = Need(GameBinding.StealthAncillary, "StealthAncillary"),
                     agents = Need(GameBinding.AgentAncillary, "AgentAncillary");
                UnitCollection = Need(GameBinding.SimUnitCollection, "UnitCollection");
                MajorEmpire = Need(GameBinding.MajorEmpire, "MajorEmpire");
                UnitDefinitionType = Need(GameBinding.SimulationUnitDefinition, "UnitDefinition");
                DistrictDefinitionType = Need(GameBinding.SimulationDistrictDefinition, "DistrictDefinition");
                InfrastructureType = Need(GameBinding.SettlementImprovementDefinition, "SettlementImprovementDefinition");
                Constructible = Need(GameBinding.ConstructibleDefinition, "ConstructibleDefinition");

                Detection = NavalField(met, "DetectionForTerritory");
                if (Detection.FieldType != property) throw new InvalidOperationException("MajorEmpireTerritory.DetectionForTerritory is no longer a simulation Property");
                PropertyValue = AccessTools.PropertyGetter(property, "Value") ?? throw new InvalidOperationException("Property.Value not found");
                FromRaw = AccessTools.Method(fixedPoint, "FixedPointFromRawValue", new[] { typeof(int) }) ?? throw new InvalidOperationException("FixedPoint.FixedPointFromRawValue(int) not found");
                if (PropertyValue.ReturnType != fixedPoint || FromRaw.ReturnType != fixedPoint || !FromRaw.IsStatic)
                    throw new InvalidOperationException("Property.Value or FixedPoint.FixedPointFromRawValue no longer gives a FixedPoint");

                Regular = ReadNumber(met, "DetectionForTerritory.FixedPointRawValue");
                Factor = ReadNumber(met, "DetectionFactorBonus.FixedPointRawValue");
                Armies = ReadValue(met, "ArmiesOnTerritory");
                Squadrons = ReadValue(met, "SquadronsOnTerritory");
                Districts = ReadValue(met, "DistrictsOnTerritory");
                TerritoryReference = ReadValue(met, "Territory");
                TerritoryEntity = ReadValue(Need(GameBinding.SimTerritoryReference, "Reference<Territory>"), "Entity");
                TerritoryIndex = ReadNumber(territory, "Index");
                Units = ReadValue(UnitCollection, "Units");
                EmpireReference = ReadValue(UnitCollection, "Empire");
                EmpireEntity = ReadValue(Need(GameBinding.SimEmpireReference, "Reference<Empire>"), "Entity");
                EmpireIndex = ReadNumber(empire, "Index");
                Squadron = Need(GameBinding.SimSquadron, "Squadron");
                CarrierReference = ReadValue(Squadron, "AircraftCarrierArmy");
                ArmyEntity = ReadValue(Need(GameBinding.SimArmyReference, "Reference<Army>"), "Entity");
                EmpireArmies = ReadValue(empire, "Armies");
                Id = ReadValue(UnitCollection, "GUID");
                StealthLeft = ReadNumber(UnitCollection, "StealthValue.FixedPointRawValue");
                StealthMost = ReadNumber(UnitCollection, "StealthMax.FixedPointRawValue");
                UnitDefinition = ReadValue(unit, "UnitDefinition");
                UnitDetection = ReadNumber(unit, "StealthDetection.FixedPointRawValue");
                UnitId = ReadValue(unit, "GUID");
                DistrictId = ReadValue(district, "GUID");
                UnitSpawnType = ReadValue(UnitDefinitionType, "SpawnType");
                UnitName = ReadValue(UnitDefinitionType, "Name");
                DistrictDefinition = ReadValue(district, "DistrictDefinition");
                DistrictStatus = ReadValue(district, "DistrictStatus");
                DistrictDetection = ReadNumber(district, "StealthDetection.FixedPointRawValue");
                DistrictName = ReadValue(DistrictDefinitionType, "Name");
                // a territory -> its administrative district -> the city -> what the city has built
                Type city = Need(GameBinding.SimSettlement, "Settlement"), built = Need(GameBinding.SimImprovementList, "Settlement.SettlementImprovements");
                CentreReference = ReadValue(territory, "AdministrativeDistrict");
                DistrictEntity = ReadValue(Need(GameBinding.SimDistrictReference, "Reference<District>"), "Entity");
                CityReference = ReadValue(district, "Settlement");
                CityEntity = ReadValue(Need(GameBinding.SimSettlementReference, "Reference<Settlement>"), "Entity");
                CityEmpire = ReadValue(city, "Empire");
                if (NavalField(city, "Empire").FieldType != GameBinding.SimEmpireReference)
                    throw new InvalidOperationException("Settlement.Empire is no longer a Reference<Empire>");
                CityImprovements = ReadValue(city, "SettlementImprovements");
                ImprovementCount = ReadNumber(built, "Length");
                Improvement = ListOfFamily(built);
                InfrastructureName = ReadValue(InfrastructureType, "Name");
                Relations = ReadValue(MajorEmpire, "DiplomaticRelationByOtherEmpireIndex");
                Abilities = ReadValue(ambassy, "CurrentAbilities");
                Embassy = IntCall(AccessTools.Method(relation, "GetEmpireEmbassy", new[] { typeof(int) }) ?? throw new InvalidOperationException("DiplomaticRelation.GetEmpireEmbassy(int) not found"));
                Protect = Convert.ToUInt64(NavalField(ability, "ProtectAgainstDetection").GetValue(null));
                if (Protect == 0) throw new InvalidOperationException("DiplomaticAbility.ProtectAgainstDetection is no longer a flag");

                UnitList = new List(Need(GameBinding.SimUnitList, "ReferenceCollection<Unit>"));
                ArmyList = new List(Need(GameBinding.SimArmyList, "ReferenceCollection<Army>"));
                DistrictList = new List(Need(GameBinding.SimDistrictList, "ReferenceCollection<District>"));
                if (NavalField(met, "SquadronsOnTerritory").FieldType != GameBinding.SimUnitList)
                    throw new InvalidOperationException("MajorEmpireTerritory.SquadronsOnTerritory no longer lists units");
                if (NavalField(empire, "Armies").FieldType != GameBinding.SimArmyList)
                    throw new InvalidOperationException("Empire.Armies no longer lists armies");

                Ancillary = NavalField(sandbox, "StealthAncillary");
                MajorEmpires = NavalField(sandbox, "MajorEmpires");
                AllTerritories = NavalField(ancillary, "majorEmpireTerritories");
                Running = NavalField(Need(GameBinding.SandboxManager, "SandboxManager"), "Sandbox");
                Player = ReadNumber(sandbox, "LocalEmpireIndex");
                FieldInfo seed = NavalField(sandbox, "WorldSeed");
                if (!seed.IsStatic || seed.FieldType != typeof(int) || !Running.IsStatic) throw new InvalidOperationException("Sandbox.WorldSeed or SandboxManager.Sandbox is no longer what it was");
                var turn = ReadNumber(sandbox, "Turn");
                Seed = () => (int)seed.GetValue(null);
                Turn = () => turn(Running.GetValue(null));
                try
                {
                    var pick = AccessTools.Method(ancillary, "GetBestStealthDetection", new[] { MajorEmpire, typeof(int), typeof(int) })
                               ?? throw new InvalidOperationException("StealthAncillary.GetBestStealthDetection(MajorEmpire, int, int) not found");
                    GamePick = PickCall(pick);
                    Pick = pick;
                }
                catch (Exception ex) { ScreensOff(ex.Message); }   // Pick stays null: only the screens' hook needs it, the rule finds its own best
                Dirtyfy = NavalMethod(ancillary, "Dirtyfy");
                GetDatabase = GameBinding.Databases == null ? null : AccessTools.Method(GameBinding.Databases, "GetDatabase", new[] { typeof(Type) });

                Type army = Need(GameBinding.SimArmy, "Army"), squadron = Squadron;
                Targets = new MethodBase[]
                {
                    NavalMethod(ancillary, "GetUnitCollectionStealthRegenFromSpecificTerritory"),
                    NavalMethod(ancillary, "GetNumberOfTurnBeforeStealthDepleted"),
                    NavalMethod(ancillary, "GetNumberOfTurnBeforeStealthReplenished"),
                    NavalMethod(ancillary, "GetStealthRegenFailureFlag"),
                    NavalMethod(ancillary, "GetTurnBeforeExhaustingStealth"),
                    NavalMethod(ancillary, "NewTurnBegin_UpdateStealth"),
                    NavalMethod(ancillary, "NewTurnBegin_SendNotificationForStealthActivity"),
                    NavalMethod(ancillary, "NewTurnBegin_SendNotificationForArmiesWillBeRevealedSoon"),
                    NavalMethod(agents, "GiveInfiltrationExperienceGainFor"),
                };
                TurnPass = Targets[5];
                // The hidden army each read belongs to, by declared type and in the method's own order. A method
                // that takes the army as a parameter has one read; the three turn passes walk armies, then squadrons.
                Subjects = new[]
                {
                    new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection },
                    new[] { army, squadron }, new[] { army }, new[] { army, squadron }, new[] { army },
                };
            }
            public readonly Type[][] Subjects;

            /// <summary>(list, i) -> list.Data[i].BuiltImprovements, a list of definitions. The rows are structs: emitted
            /// so that none is copied into an object, by reflection where emitting is not possible.</summary>
            static Func<object, int, object> ListOfFamily(Type list)
            {
                FieldInfo data = NavalField(list, "Data");
                Type row = data.FieldType.GetElementType() ?? throw new InvalidOperationException(list.Name + ".Data is no longer an array");
                FieldInfo built = NavalField(row, "BuiltImprovements");
                if (!typeof(IList).IsAssignableFrom(built.FieldType)) throw new InvalidOperationException(row.Name + ".BuiltImprovements is no longer a list");
                try
                {
                    var dm = new DynamicMethod("haf_built_improvements", typeof(object), new[] { typeof(object), typeof(int) }, typeof(NavalStealth).Module, true);
                    var il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, list);
                    il.Emit(OpCodes.Ldfld, data);
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Ldelema, row);
                    il.Emit(OpCodes.Ldfld, built);
                    il.Emit(OpCodes.Ret);
                    return (Func<object, int, object>)dm.CreateDelegate(typeof(Func<object, int, object>));
                }
                catch { return (o, i) => built.GetValue(((Array)data.GetValue(o)).GetValue(i)); }
            }

            static Func<object, object, int, int, object> PickCall(MethodInfo m)
            {
                var dm = new DynamicMethod("haf_call_" + m.Name, typeof(object), new[] { typeof(object), typeof(object), typeof(int), typeof(int) }, typeof(NavalStealth).Module, true);
                var il = dm.GetILGenerator();
                il.Emit(OpCodes.Ldarg_0); il.Emit(OpCodes.Castclass, m.DeclaringType);
                il.Emit(OpCodes.Ldarg_1); il.Emit(OpCodes.Castclass, m.GetParameters()[0].ParameterType);
                il.Emit(OpCodes.Ldarg_2); il.Emit(OpCodes.Ldarg_3);
                il.Emit(OpCodes.Callvirt, m);
                il.Emit(OpCodes.Ret);
                return (Func<object, object, int, int, object>)dm.CreateDelegate(typeof(Func<object, object, int, int, object>));
            }

            /// <summary>instance.Method(int) as a delegate: emitted, or MethodInfo.Invoke where emitting is not possible.</summary>
            static Func<object, int, object> IntCall(MethodInfo m)
            {
                try
                {
                    var dm = new DynamicMethod("haf_call_" + m.Name, typeof(object), new[] { typeof(object), typeof(int) }, typeof(NavalStealth).Module, true);
                    var il = dm.GetILGenerator();
                    il.Emit(OpCodes.Ldarg_0);
                    il.Emit(OpCodes.Castclass, m.DeclaringType);
                    il.Emit(OpCodes.Ldarg_1);
                    il.Emit(OpCodes.Callvirt, m);
                    if (m.ReturnType.IsValueType) il.Emit(OpCodes.Box, m.ReturnType);
                    il.Emit(OpCodes.Ret);
                    return (Func<object, int, object>)dm.CreateDelegate(typeof(Func<object, int, object>));
                }
                catch { return (o, i) => m.Invoke(o, new object[] { i }); }
            }
        }

        // ---- start-up, main thread ----

        /// <summary>
        /// Binds the game, checks every target method and reads the file. False = nothing may be patched (said in
        /// the log). Called once, before the first hook of this file is applied.
        /// </summary>
        internal static bool Prepare()
        {
            if (bind != null) return true;
            Bind b;
            try
            {
                b = new Bind();
                for (int i = 0; i < b.Targets.Length; i++)
                    FindSites(PatchProcessor.GetOriginalInstructions(b.Targets[i]), b.Targets[i], b, b.Subjects[i]);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning($"[NavalStealth] NOT hooked, naval stealth detection is off and the game's own stealth rule runs: {ex.Message}");
                return false;
            }
            bind = b;
            LoadConfig();
            return true;
        }

        // Every outcome says one line, BEFORE the "hooked" line: the log then always answers "was my file read?".
        static void LoadConfig()
        {
            try
            {
                if (Plugin.NavalStealthOn != null && !Plugin.NavalStealthOn.Value)
                {
                    Plugin.Log.LogInfo($"[NavalStealth] [Stealth] NavalStealthDetection is false: {R.FileName} is not read and the game's own stealth rule runs.");
                    return;
                }
                var path = Path.Combine(Paths.ConfigPath, R.FileName);
                if (!File.Exists(path))
                {
                    Plugin.Log.LogInfo($"[NavalStealth] no {R.FileName} in BepInEx/config: the game's own stealth rule runs.");
                    return;
                }
                var cfg = R.Parse(File.ReadAllText(path), out string problem);
                if (cfg == null) { Plugin.Log.LogError($"[NavalStealth] {R.FileName} is not used and the game's own stealth rule runs: {problem}"); return; }
                if (!cfg.Changes)
                {
                    Plugin.Log.LogInfo($"[NavalStealth] {R.FileName}: every unit is revealed by the regular detection, only the best one gives it and none rolls, so the game's own rule runs.");
                    return;
                }
                config = cfg;
                wanted = true;
                Plugin.Log.LogInfo($"[NavalStealth] {R.FileName}: revealed by - land {R.Word(cfg.RevealedBy[0])}, sea {R.Word(cfg.RevealedBy[1])}, air {R.Word(cfg.RevealedBy[2])}" +
                                   $", {cfg.UnitRevealedBy.Count} unit line(s); own values - {Lines("naval", cfg.Naval)}, {Lines("air", cfg.Air)}{(cfg.UsesSecurity ? ", " + Lines("security", cfg.Security) : "")}; " +
                                   $"the rest a share of the regular detection; " + (cfg.CountsQuantity ? $"every further unit counts for this much of the one before it: {R.FactorWords(cfg)}" : "only the best unit counts") + (cfg.AnyThreshold ? $"; taken off each detector first - {R.ThresholdWords(cfg)}" : "") + (cfg.RollsDice ? $"; each detector rolls every turn - {R.CriticalWords(cfg)}" : "") + $". Changes the simulation: in multiplayer every player needs the same file.");
                string orphan = cfg.FoundByNothing;
                string beyond = cfg.OutOfReach;
                if (beyond != null)
                    Plugin.Log.LogWarning($"[NavalStealth] {R.FileName}: some hidden units can never be found, because nothing gives more of the detection that finds them than their stealthThreshold takes off: {beyond}.");
                if (orphan != null)
                    Plugin.Log.LogWarning($"[NavalStealth] {R.FileName}: some hidden units can never be found, because nothing gives the detection that finds them (every share is 0 and no unit, district or infrastructure has a value): {orphan}.");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[NavalStealth] {R.FileName} could not be read: " + ex); }
        }
        static string Lines(string value, R.Giver g) => $"{value} {g.UnitFixed.Count} unit(s), {g.DistrictFixed.Count} district(s), {g.InfrastructureFixed.Count} infrastructure(s)";

        internal static MethodBase[] Targets => bind?.Targets ?? new MethodBase[0];
        internal static bool Bound => bind != null;
        /// <summary>True when the file has security detection in it: the screens then show a fourth value.</summary>
        internal static bool UsesSecurity => config?.UsesSecurity ?? false;
        internal static Bind BoundForTests => bind;
        internal static MethodInfo FixedFromRaw => bind?.FromRaw;

        // ---- the transpiler ----

        internal struct Site { public int Index; public CodeInstruction Subject; }

        /// <summary>
        /// The detection reads of one method and, for each, the instruction that loads the hidden army it is read
        /// for. Throws when the method does not have exactly the reads expected: a changed game is refused whole.
        /// </summary>
        internal static List<Site> FindSites(List<CodeInstruction> code, MethodBase original, Bind b, Type[] expected)
        {
            var sites = new List<Site>();
            var parameters = original.GetParameters();
            int subjectArg = -1, subjectArgs = 0;
            for (int p = 0; p < parameters.Length; p++)
                if (b.UnitCollection.IsAssignableFrom(parameters[p].ParameterType)) { subjectArg = p + (original.IsStatic ? 0 : 1); subjectArgs++; }
            var locals = original.GetMethodBody()?.LocalVariables;
            for (int i = 0; i + 2 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldflda || !Equals(code[i].operand, b.Detection) || !code[i + 1].Calls(b.PropertyValue)) continue;
                if (code[i].blocks.Count != 0 || code[i + 1].blocks.Count != 0 || code[i + 1].labels.Count != 0)
                    throw new InvalidOperationException($"{original.Name}: a detection read sits on an exception block or is jumped into");
                Type want = sites.Count < expected.Length ? expected[sites.Count] : null;
                CodeInstruction subject = null;
                Type found = null;
                if (subjectArgs == 1)
                {
                    if (subjectArg > 3) throw new InvalidOperationException($"{original.Name}: the army is argument {subjectArg}");
                    subject = new CodeInstruction(subjectArg == 0 ? OpCodes.Ldarg_0 : subjectArg == 1 ? OpCodes.Ldarg_1 : subjectArg == 2 ? OpCodes.Ldarg_2 : OpCodes.Ldarg_3);
                    found = b.UnitCollection;
                }
                else
                {
                    // a turn pass: the army this read is for is the last army or squadron local the method loaded
                    for (int k = i - 1; k >= 0 && subject == null; k--)
                    {
                        Type t = LocalTypeOf(code[k], locals);
                        if (t == null || !b.UnitCollection.IsAssignableFrom(t)) continue;
                        subject = new CodeInstruction(code[k].opcode, code[k].operand);
                        found = t;
                    }
                }
                if (subject == null || want == null || found != want)
                    throw new InvalidOperationException($"{original.Name}: detection read {sites.Count + 1} is for {(found == null ? "no army" : "the type " + found.Name)}, expected {(want == null ? "no further read" : "the type " + want.Name)}");
                sites.Add(new Site { Index = i, Subject = subject });
            }
            if (sites.Count != expected.Length)
                throw new InvalidOperationException($"{original.Name}: {sites.Count} detection read(s), expected {expected.Length}");
            return sites;
        }

        internal static Type LocalTypeOf(CodeInstruction c, IList<LocalVariableInfo> locals)
        {
            int index;
            if (c.opcode == OpCodes.Ldloc_0) index = 0;
            else if (c.opcode == OpCodes.Ldloc_1) index = 1;
            else if (c.opcode == OpCodes.Ldloc_2) index = 2;
            else if (c.opcode == OpCodes.Ldloc_3) index = 3;
            else if (c.opcode == OpCodes.Ldloc_S || c.opcode == OpCodes.Ldloc)
            {
                if (c.operand is LocalVariableInfo info)   // a LocalBuilder is one
                {
                    if (info.LocalType != null) return info.LocalType;
                    index = info.LocalIndex;
                }
                else try { index = Convert.ToInt32(c.operand); } catch { return null; }
            }
            else return null;
            return locals != null && index >= 0 && index < locals.Count ? locals[index].LocalType : null;
        }

        /// <summary>
        /// Each read `best.DetectionForTerritory.Value` becomes
        ///     if (!IsLive()) [the game's own two instructions] else FixedPointFromRawValue(RawAgainst(best, army))
        /// with `best` left on the stack for whichever side runs.
        /// </summary>
        internal static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var input = instructions.ToList();
            try { return RewriteOne(input.Select(c => new CodeInstruction(c)).ToList(), original, generator); }
            catch (Exception ex)
            {
                // also on a LATER re-patch by anyone (another plugin's transpiler in front of ours): one method that
                // is not rewritten means the others must not act either. Every read branches on IsLive, so off is whole.
                SwitchOff($"{original?.Name} could not be rewritten: {ex.Message}");
                return input;
            }
        }

        static void SwitchOff(string why)
        {
            lock (rewrittenMethods)
            {
                failed = true;
                Live = false;
            }
            if (Plugin.Once("navalstealth:off"))
                Plugin.Log.LogWarning("[NavalStealth] switched OFF for this launch, the game's own stealth rule runs: " + why);
        }

        /// <summary>
        /// Harmony's cleanup of the rule's hook class: after each method and once at the end, with the exception if
        /// patching failed. Only here does the feature go live: every target rewritten, nothing failed, and Harmony
        /// itself through with the class (a rewrite that ran but could not be installed never counts).
        /// </summary>
        internal static void Settle(Exception problem)
        {
            if (problem != null) { SwitchOff("patching failed: " + problem.Message); return; }
            var b = bind;
            if (b == null) return;
            bool sayHooked;
            lock (rewrittenMethods)
            {
                if (failed) return;
                foreach (var m in b.Targets) if (!rewrittenMethods.Contains(m)) return;
                sayHooked = !hookedSaid;
                hookedSaid = true;
                if (wanted) Live = true;
            }
            if (sayHooked)
                Plugin.Log.LogInfo($"[NavalStealth] hooked {b.Subjects.Sum(x => x.Length)} detection reads in {b.Targets.Length} methods of the stealth rule (inert without {R.FileName})");
        }

        static IEnumerable<CodeInstruction> RewriteOne(List<CodeInstruction> code, MethodBase original, ILGenerator generator)
        {
            var b = bind ?? throw new InvalidOperationException("naval stealth detection is not bound");
            int which = Array.IndexOf(b.Targets, original);
            if (which < 0) throw new InvalidOperationException(original.Name + " is not a naval stealth target");
            var sites = FindSites(code, original, b, b.Subjects[which]);
            var live = ((Func<bool>)IsLive).Method;
            var against = original == b.TurnPass ? ((Func<object, object, int>)RawLoss).Method : ((Func<object, object, int>)RawAgainst).Method;
            for (int s = sites.Count - 1; s >= 0; s--)
            {
                int i = sites[s].Index;
                Label vanilla = generator.DefineLabel(), done = generator.DefineLabel();
                var first = new CodeInstruction(OpCodes.Call, live);
                first.labels.AddRange(code[i].labels);
                code[i].labels.Clear();
                code[i].labels.Add(vanilla);
                code[i + 2].labels.Add(done);
                code.InsertRange(i, new[]
                {
                    first,
                    new CodeInstruction(OpCodes.Brfalse, vanilla),
                    sites[s].Subject,
                    new CodeInstruction(OpCodes.Call, against),
                    new CodeInstruction(OpCodes.Call, b.FromRaw),
                    new CodeInstruction(OpCodes.Br, done),
                });
            }
            lock (rewrittenMethods) rewrittenMethods.Add(original);
            return code;
        }

        // ---- the rule, simulation thread ----

        /// <summary>
        /// The detection that wears this hidden army or squadron down in the territory of <paramref name="best"/>,
        /// as the game's raw fixed point. Called from the rewritten game methods, only while Live.
        /// <paramref name="best"/> is the hostile empire's record the game picked by the REGULAR value; the naval, the air
        /// and (when the number of units counts) the land value are found over the same hostile empires, each of which
        /// may be led by another one.
        /// </summary>
        public static int RawAgainst(object best, object collection) => Against(best, collection, false);

        /// <summary>The same where the turn's pass takes the stealth: each detector rolls, when the file asks for that.</summary>
        public static int RawLoss(object best, object collection) => Against(best, collection, true);

        static int Against(object best, object collection, bool taken)
        {
            var b = bind;
            int regular = b.Regular(best);
            try
            {
                var cfg = config;
                if (cfg == null || collection == null) return regular;
                // the game asks for every army it copies for the screen; one that cannot hide has nothing to lose, whatever finds it
                if (b.StealthMost(collection) <= 0) return regular;
                var hidden = KindOf(b, cfg, collection);
                bool plainLand = hidden.Kind == R.Kind.Land && !hidden.AnyThreshold;
                bool rolls = taken && cfg.RollsDice;
                if (plainLand && !cfg.CountsLandQuantity && !rolls) return regular;
                object observer = b.EmpireEntity(b.EmpireReference(collection));
                if (observer == null || !b.MajorEmpire.IsInstanceOfType(observer)) return regular;
                object territory = b.TerritoryEntity(b.TerritoryReference(best));
                if (territory == null) return regular;
                if (plainLand && !rolls)   // most armies: no need to look at the districts, the city and the two other values
                {
                    LedByLand(b, cfg, b.Ancillary.GetValue(null), observer, b.TerritoryIndex(territory), -1, out int land);
                    return land;
                }
                var against = BestAgainst(b, cfg, observer, territory, hidden, default);
                int normal = R.Against(hidden.Kind, cfg.CountsLandQuantity || hidden[R.LandValue] > 0 ? against.Land : regular, against.Naval, against.Air, against.Security);
                if (!rolls || normal <= 0) return normal;   // a roll makes nothing out of nothing
                against = BestAgainst(b, cfg, observer, territory, hidden, new R.Dice(cfg, b.Seed(), b.Turn(), 0));
                int rolled = R.Against(hidden.Kind, against.Land, against.Naval, against.Air, against.Security);
                if (rolled != normal && b.StealthLeft(collection) > 0) SayRolled(b, rolled, normal);   // a unit that is found already has nothing to lose
                return rolled;
            }
            catch (Exception ex)
            {
                Plugin.LogOnceWarning("navalstealth:rule:" + ex.GetType().Name, "[NavalStealth] the naval and air rule failed - the regular detection is used for this read (first occurrence): " + ex);
                return regular;
            }
        }

        // Whose army and where is not said: the log is no spy. A long game has thousands of these, so only the first ones are written.
        const int MostRollsSaid = 200;
        static int rollsSaid;   // simulation thread only
        static void SayRolled(Bind b, int rolled, int normal)
        {
            if (rollsSaid > MostRollsSaid) return;
            if (rollsSaid++ == MostRollsSaid) Plugin.Log.LogInfo($"[NavalStealth] {MostRollsSaid} critical rolls written, the further ones of this launch are not");
            else Plugin.Log.LogInfo($"[NavalStealth] turn {b.Turn()}: critical roll - a hidden unit is worn down by {R.Number(rolled)} instead of {R.Number(normal)}");
        }

        static Facts FactsOf(Bind b, R.Config cfg, object definition)
        {
            if (definition == null) return null;
            if (unitFacts.TryGetValue(definition, out var known)) return known;
            var f = new Facts { Name = b.UnitName(definition)?.ToString() ?? "" };
            f.Class = R.ClassOf(Convert.ToInt32(b.UnitSpawnType(definition)));
            f.RevealedBy = R.RevealedBy(cfg, f.Name, f.Class);
            f.Threshold = R.ThresholdOf(cfg, f.Name, f.Class);
            return unitFacts.GetOrAdd(definition, f);
        }

        /// <summary>
        /// How a whole army or squadron is found: every value that finds one of its units, and past which threshold. A squadron ABOARD A
        /// SHIP has its ship's kind, whatever its own units are: the game strips a carrier of its stealth the moment the
        /// squadron on board is found, so missiles found by another value would give away the submarine that
        /// carries them to a scout or a radar. Off the ship (on an airfield) it is an air unit again.
        /// </summary>
        static R.Hidden KindOf(Bind b, R.Config cfg, object collection)
        {
            if (b.Squadron.IsInstanceOfType(collection)) collection = ShipOf(b, collection) ?? collection;
            return KindOfUnits(b, cfg, collection);
        }

        /// <summary>The ship (an army) a squadron is aboard, or null: it is on land.</summary>
        static object ShipOf(Bind b, object squadron)
        {
            object aboard = b.CarrierReference(squadron);
            return aboard == null ? null : b.ArmyEntity(aboard);
        }

        static R.Hidden KindOfUnits(Bind b, R.Config cfg, object collection)
        {
            object units = b.Units(collection);
            int n = units == null ? 0 : b.UnitList.Count(units);
            var hidden = new R.Hidden();
            for (int i = 0; i < n; i++)
            {
                object unit = b.UnitList.Item(units, i);
                var f = unit == null ? null : FactsOf(b, cfg, b.UnitDefinition(unit));
                if (f != null) hidden.Add(f.RevealedBy, f.Threshold);
            }
            if (hidden.Kind == 0) hidden.Kind = R.Kind.Land;
            return hidden;
        }

        /// <summary>The added values of one thing, raw, and the land value where it is asked for.</summary>
        struct Given
        {
            public int Naval, Air, Security, Land;
            public int this[int value] => value == R.NavalValue ? Naval : value == R.AirValue ? Air : value == R.SecurityValue ? Security : Land;
            public void Raise(int naval, int air, int security) { if (naval > Naval) Naval = naval; if (air > Air) Air = air; if (security > Security) Security = security; }
        }

        /// <summary>What one category gives before the empire's detection factor: a sum may pass an int, only what comes out behind the factor is cut to one.</summary>
        struct Sum
        {
            public long Naval, Air, Security, Land;
            public void Raise(long naval, long air, long security) { if (naval > Naval) Naval = naval; if (air > Air) Air = air; if (security > Security) Security = security; }
        }

        /// <summary>
        /// The units of one category (an empire's armies in a territory, or its aircraft on patrol there): what each gives of
        /// the three values. One per thread, filled and emptied within one call.
        /// </summary>
        sealed class Sources
        {
            [ThreadStatic] static Sources mine;
            public static Sources Empty() { var s = mine ?? (mine = new Sources()); s.count = 0; s.bestLand = 0; return s; }
            long[] land = new long[16], naval = new long[16], air = new long[16], security = new long[16];
            int count;
            long bestLand;   // before any roll, as it is in the game's own value

            public void Add(Bind b, R.Config cfg, object unit, in R.Hidden past, in R.Dice dice)
            {
                var f = unit == null ? null : FactsOf(b, cfg, b.UnitDefinition(unit));
                if (f == null) return;
                if (count == land.Length) { Array.Resize(ref land, count * 2); Array.Resize(ref naval, count * 2); Array.Resize(ref air, count * 2); Array.Resize(ref security, count * 2); }
                int regular = b.UnitDetection(unit);
                int roll = dice.Any ? dice.Roll(Convert.ToUInt64(b.UnitId(unit))) : R.One;   // one roll, whatever it looks for
                bestLand = Math.Max(bestLand, regular);
                land[count] = R.Past(regular, past[R.LandValue], roll);
                naval[count] = R.Past(R.UnitGives(cfg.Naval, f.Name, f.Class, regular), past[R.NavalValue], roll);
                air[count] = R.Past(R.UnitGives(cfg.Air, f.Name, f.Class, regular), past[R.AirValue], roll);
                security[count++] = R.Past(R.UnitGives(cfg.Security, f.Name, f.Class, regular), past[R.SecurityValue], roll);
            }

            /// <summary>What they give together. Land = only what that is more (after a failed roll: less) than the best one's
            /// normal detection, which is in the game's own value. Past a threshold the game's own value is of no use, and it is all of them.</summary>
            public Sum Together(R.Config cfg, in R.Hidden past) => new Sum
            {
                Naval = R.Together(naval, count, cfg.QuantityFactor[R.NavalValue]),
                Air = R.Together(air, count, cfg.QuantityFactor[R.AirValue]),
                Security = R.Together(security, count, cfg.QuantityFactor[R.SecurityValue]),
                Land = R.Together(land, count, cfg.QuantityFactor[R.LandValue]) - (past[R.LandValue] > 0 ? 0 : bestLand),
            };
        }

        static Sum ByArmies(Bind b, R.Config cfg, object empireTerritory, in R.Hidden past, in R.Dice dice)
        {
            var sources = Sources.Empty();
            object armies = b.Armies(empireTerritory);
            for (int i = 0, n = armies == null ? 0 : b.ArmyList.Count(armies); i < n; i++)
            {
                object a = b.ArmyList.Item(armies, i);
                object units = a == null ? null : b.Units(a);
                for (int u = 0, m = units == null ? 0 : b.UnitList.Count(units); u < m; u++)
                    sources.Add(b, cfg, b.UnitList.Item(units, u), past, dice);
            }
            return sources.Together(cfg, past);
        }

        static Sum ByPatrols(Bind b, R.Config cfg, object empireTerritory, in R.Hidden past, in R.Dice dice)
        {
            var sources = Sources.Empty();
            object squadrons = b.Squadrons(empireTerritory);   // the units on patrol over the territory
            for (int i = 0, n = squadrons == null ? 0 : b.UnitList.Count(squadrons); i < n; i++)
                sources.Add(b, cfg, b.UnitList.Item(squadrons, i), past, dice);
            return sources.Together(cfg, past);
        }

        static int LandOf(Bind b, object empireTerritory, Sum armies, Sum patrols, long districts)
        {
            int regular = b.Regular(empireTerritory);
            return armies.Land == 0 && patrols.Land == 0 && districts == 0 ? regular : R.Land(regular, armies.Land, patrols.Land, districts, b.Factor(empireTerritory));
        }

        // ---- the land value on the game's own screens, simulation thread ----

        /// <summary>True while all four methods that copy the land value for the screens are rewritten. False = every one of
        /// them gives the game's own pick and value; the rule does not look at it.</summary>
        internal static volatile bool ScreensCount;
        static bool screensFailed;        // guarded by screensGate: patching and the simulation thread both decide
        [ProcessLived("a lock, holds nothing")]
        static readonly object screensGate = new object();
        static volatile bool copyAgain;   // switched off half way through a copy: the next round has to copy all of it again
        internal static void ScreensReady() { lock (screensGate) if (!screensFailed) ScreensCount = true; }
        internal static void ScreensOff(string why)
        {
            lock (screensGate) { screensFailed = true; ScreensCount = false; copyAgain = true; }
            if (Plugin.Once("navalstealth:landshown"))
                Plugin.Log.LogWarning("[NavalStealth] the screens show the game's own land detection, without what further units add - the rule itself is not affected: " + why);
        }
        static bool ScreenLand => Live && ScreensCount && config != null && config.CountsLandQuantity;

        /// <summary>
        /// One empire's land detection in one territory for the game's own screens, raw: what the rewritten copies call in
        /// place of `record.DetectionForTerritory.Value`. The game's number unless the number of units counts.
        /// </summary>
        public static int RawLand(object record)
        {
            var b = bind; var cfg = config;
            if (!ScreenLand) return b.Regular(record);
            try { return LandOf(b, record, ByArmies(b, cfg, record, default, default), ByPatrols(b, cfg, record, default, default), 0); }
            catch (Exception ex) { ScreensOff(ex.ToString()); return b.Regular(record); }
        }

        /// <summary>What the rewritten copies call in place of the game's GetBestStealthDetection: its own pick, unless the number of units counts.</summary>
        public static object PickBest(object ancillary, object observer, int territory, int excluded)
        {
            var b = bind;
            if (ScreenLand)
                try { return LedByLand(b, config, ancillary, observer, territory, excluded, out _); }
                catch (Exception ex) { ScreensOff(ex.ToString()); }
            return b.GamePick(ancillary, observer, territory, excluded);
        }

        /// <summary>
        /// The hostile empire with the best land detection against the observer in one territory, by the value that counts the
        /// number of units, and that value. Walked like the game's own pick: the same empires left out, the first of equals wins.
        /// </summary>
        static object LedByLand(Bind b, R.Config cfg, object ancillary, object observer, int territory, int excluded, out int most)
        {
            most = 0;
            var all = ancillary == null ? null : b.AllTerritories.GetValue(ancillary) as object[];
            int empires = (b.MajorEmpires.GetValue(null) as object[])?.Length ?? 0, first = territory * empires, observerIndex = b.EmpireIndex(observer);
            if (all == null || empires == 0 || first < 0 || first + empires > all.Length) return null;
            object best = null;
            for (int i = 0; i < empires; i++)
            {
                object record = all[first + i];
                if (i == excluded || record == null || !CanDetect(b, observer, observerIndex, i)) continue;
                int land = LandOf(b, record, ByArmies(b, cfg, record, default, default), ByPatrols(b, cfg, record, default, default), 0);
                if (best == null || land > most) { best = record; most = land; }
            }
            return best;
        }

        /// <summary>What the infrastructure of a territory's city gives, and to which empire. Empire -1 = nothing.</summary>
        struct City { public int Empire; public long Naval, Air, Security; }

        /// <summary>
        /// The city a territory belongs to gives every one of its territories the sum of what its infrastructure has in
        /// the file, each built one counted: the game keeps the effects of an earlier step when the next is built. An
        /// infrastructure has no place on the map, so there is no best one to choose and no damage to look at.
        /// </summary>
        static City CityOf(Bind b, R.Config cfg, object territory, in R.Hidden past)
        {
            var city = new City { Empire = -1 };
            if (territory == null || !cfg.AnyInfrastructure) return city;
            object reference = b.CentreReference(territory), centre = reference == null ? null : b.DistrictEntity(reference);
            object settlement = centre == null ? null : b.CityEntity(b.CityReference(centre));
            object empire = settlement == null ? null : b.EmpireEntity(b.CityEmpire(settlement));
            object families = empire == null ? null : b.CityImprovements(settlement);
            for (int i = 0, n = families == null ? 0 : b.ImprovementCount(families); i < n; i++)
            {
                var built = b.Improvement(families, i) as IList;
                for (int k = 0, m = built?.Count ?? 0; k < m; k++)
                {
                    if (built[k] == null) continue;
                    string name = definitionNames.GetOrAdd(built[k], x => b.InfrastructureName(x)?.ToString() ?? "");
                    city.Naval += R.Past(R.InfrastructureGives(cfg.Naval, name), past[R.NavalValue]);
                    city.Air += R.Past(R.InfrastructureGives(cfg.Air, name), past[R.AirValue]);
                    city.Security += R.Past(R.InfrastructureGives(cfg.Security, name), past[R.SecurityValue]);
                }
            }
            if (city.Naval != 0 || city.Air != 0 || city.Security != 0) city.Empire = b.EmpireIndex(empire);
            return city;
        }

        /// <summary>One empire's values in one territory, from who stands there and what is built there right now. Against a
        /// hidden army with thresholds (<paramref name="past"/>, the city's too): what every detector has left, added up. With
        /// <paramref name="dice"/> each unit and district rolls first; the city's infrastructure does not.</summary>
        static Given GivenBy(Bind b, R.Config cfg, object empireTerritory, int empire, City city, in R.Hidden past, in R.Dice dice)
        {
            var given = new Given();
            if (empireTerritory == null) return given;
            Sum army = ByArmies(b, cfg, empireTerritory, past, dice), squadron = ByPatrols(b, cfg, empireTerritory, past, dice), district = new Sum();
            long bestLand = 0;   // the best district's before any roll, as it is in the game's own value
            object districts = b.Districts(empireTerritory);
            for (int i = 0, n = districts == null ? 0 : b.DistrictList.Count(districts); i < n; i++)
            {
                object d = b.DistrictList.Item(districts, i);
                // the game counts a district's detection only while its status is None (not inactive, not damaged)
                if (d == null || Convert.ToInt32(b.DistrictStatus(d)) != 0) continue;
                object definition = b.DistrictDefinition(d);
                string name = definition == null ? null : definitionNames.GetOrAdd(definition, x => b.DistrictName(x)?.ToString() ?? "");
                int regular = b.DistrictDetection(d);
                int roll = dice.Any ? dice.Roll(Convert.ToUInt64(b.DistrictId(d))) : R.One;
                bestLand = Math.Max(bestLand, regular);
                district.Raise(R.Past(R.DistrictGives(cfg.Naval, name, regular), past[R.NavalValue], roll), R.Past(R.DistrictGives(cfg.Air, name, regular), past[R.AirValue], roll),
                               R.Past(R.DistrictGives(cfg.Security, name, regular), past[R.SecurityValue], roll));
                district.Land = Math.Max(district.Land, R.Past(regular, past[R.LandValue], roll));
            }
            bool its = city.Empire == empire;
            int factor = b.Factor(empireTerritory);
            given.Naval = R.Territory(army.Naval, squadron.Naval, district.Naval, its ? city.Naval : 0, factor);
            given.Air = R.Territory(army.Air, squadron.Air, district.Air, its ? city.Air : 0, factor);
            given.Security = R.Territory(army.Security, squadron.Security, district.Security, its ? city.Security : 0, factor);
            given.Land = past[R.LandValue] > 0 ? R.Territory(army.Land, squadron.Land, district.Land, 0, factor) : LandOf(b, empireTerritory, army, squadron, district.Land - bestLand);
            return given;
        }

        /// <summary>The game's own test in GetBestStealthDetection: empire i's detection counts against the observer.</summary>
        static bool CanDetect(Bind b, object observer, int observerIndex, int i)
        {
            if (i == observerIndex) return false;
            var relations = b.Relations(observer) as object[];
            if (relations == null || i >= relations.Length || relations[i] == null) return false;
            object embassy = b.Embassy(relations[i], observerIndex);
            return embassy != null && (Convert.ToUInt64(b.Abilities(embassy)) & b.Protect) == 0;
        }

        /// <summary>
        /// The best hostile naval, air and land value against the observer in one territory. The records are
        /// taken from the very array the game's GetBestStealthDetection reads, [territory x empires + empire], and walked like it.
        /// </summary>
        static Given BestAgainst(Bind b, R.Config cfg, object observer, object territory, in R.Hidden past, in R.Dice dice)
        {
            var best = new Given();
            object ancillary = b.Ancillary.GetValue(null);
            var all = ancillary == null ? null : b.AllTerritories.GetValue(ancillary) as object[];
            int empires = (b.MajorEmpires.GetValue(null) as object[])?.Length ?? 0;
            int first = b.TerritoryIndex(territory) * empires;
            if (all == null || empires == 0 || first < 0 || first + empires > all.Length) return best;
            int observerIndex = b.EmpireIndex(observer);
            var city = CityOf(b, cfg, territory, past);
            for (int i = 0; i < empires; i++)
            {
                if (!CanDetect(b, observer, observerIndex, i)) continue;
                var given = GivenBy(b, cfg, all[first + i], i, city, past, dice);
                best.Raise(given.Naval, given.Air, given.Security);
                if (given.Land > best.Land) best.Land = given.Land;
            }
            return best;
        }

        // ---- an air strike, simulation thread ----

        /// <summary>
        /// What the strike rule needs on top of Bind. On its own: a game that changed here keeps the rest of the
        /// feature, and its strikes go by the game's own rule.
        /// </summary>
        internal sealed class StrikeBind
        {
            public readonly MethodBase Attackers;                   // AirStrike.IncludeAttackerParticipant: its last step sets IsInvisible
            public readonly FieldInfo Hidden, Target;               // the strike's "is hidden", and the tile it goes to
            public readonly Func<object, object> Id;                // the strike's own id, given to it before its attackers are
            public readonly Func<object, object> Strikers;          // the group's entities: the units that strike, not the whole squadron
            public readonly Func<object, int> UnitStealth;
            public readonly Action<object, object> SetUnitStealth;  // through the game's own setter: it also tells the engine that the squadron's value is due
            public readonly Action Refresh;
            public readonly MethodInfo Status, Nuclear;
            readonly FieldInfo world, tiles, tileData, tileTerritory;

            public StrikeBind()
            {
                Type strike = Need(GameBinding.AirStrike, "AirStrike"), group = Need(GameBinding.AirStrikeGroup, "AirStrikeGroup"), unit = Need(GameBinding.SimUnit, "Unit"),
                     squadron = Need(GameBinding.SimSquadron, "Squadron"), simWorld = Need(GameBinding.SimWorld, "World"), list = Need(GameBinding.SimTileList, "World.TileInfo"),
                     tile = Need(GameBinding.SimTile, "TileInfo"), controller = Need(GameBinding.SimulationController, "SimulationController");
                Attackers = NavalMethod(strike, "IncludeAttackerParticipant");
                var takes = Attackers.GetParameters();
                if (takes.Length != 3 || takes[0].ParameterType != squadron || takes[2].ParameterType != group)
                    throw new InvalidOperationException("AirStrike.IncludeAttackerParticipant no longer takes a squadron, unit ids and a group");
                Id = ReadValue(strike, "GUID");
                Hidden = NavalField(strike, "IsInvisible");
                Target = NavalField(strike, "PositionTileIndex");
                Strikers = ReadValue(group, "Entities");
                UnitStealth = ReadNumber(unit, "StealthValue.FixedPointRawValue");
                SetUnitStealth = FastMember.Setter<object>(unit, "StealthValue.Value") ?? throw new InvalidOperationException("Unit.StealthValue.Value cannot be set");
                Refresh = (Action)Delegate.CreateDelegate(typeof(Action), NavalMethod(controller, "RefreshAll"));
                Status = AccessTools.Method(Need(GameBinding.StealthAncillary, "StealthAncillary"), "UpdateStealthStatus", new[] { Need(GameBinding.SimUnitCollection, "UnitCollection"), typeof(bool) })
                         ?? throw new InvalidOperationException("StealthAncillary.UpdateStealthStatus(UnitCollection, bool) not found");
                Nuclear = NavalMethod(strike, "IsNuclearStrike");
                world = NavalField(Need(GameBinding.Sandbox, "Sandbox"), "World");
                tiles = NavalField(simWorld, "TileInfo");
                tileData = NavalField(list, "Data");
                tileTerritory = NavalField(tile, "TerritoryIndex");
                if (Hidden.FieldType != typeof(bool) || Target.FieldType != typeof(int) || Nuclear.ReturnType != typeof(bool) || Nuclear.GetParameters().Length != 0 || !Status.IsStatic || !world.IsStatic)
                    throw new InvalidOperationException("AirStrike.IsInvisible, AirStrike.PositionTileIndex, AirStrike.IsNuclearStrike, StealthAncillary.UpdateStealthStatus or Sandbox.World is no longer what it was");
            }

            /// <summary>The index of the territory the strike goes to. By reflection: a strike is a rare thing.</summary>
            public int TerritoryOf(object strike) =>
                Convert.ToInt32(tileTerritory.GetValue(((Array)tileData.GetValue(tiles.GetValue(world.GetValue(null)))).GetValue((int)Target.GetValue(strike))));
        }

        /// <summary>
        /// A squadron is about to strike, and the game has just noted whether it is hidden. Whether the strike is anonymous
        /// is a yes or no: it is SEEN, its owner named, and blamed where the game blames, as soon as hostile air detection at the
        /// target finds ONE of the aircraft that take part and can be found by the air value. How much stealth they have
        /// left has no say in it. Being found costs them stealth as everywhere, in the game's own three steps (each unit, a
        /// refresh, the status).
        /// Each strike has rolls of its own, by the strike's id: a detector that fails has not found it, and what happened to one
        /// strike of a turn says nothing about the next, not of the same squadron either (missiles leave one by one).
        /// Nobody finds them: the strike stays anonymous, in its report too when anti-air or a patrol fired (Report below).
        /// A NUCLEAR strike is announced to every empire with its sender, so it is left alone.
        /// ABOARD A SHIP THAT IS HIDDEN ITSELF nothing is taken: the game strips a ship of its stealth when the squadron
        /// on board is found, and a radar that sees missiles arrive does not see the submarine.
        /// </summary>
        internal static void Strike(StrikeBind s, object strike, object squadron, object group)
        {
            var b = bind; var cfg = config;
            if (b == null || cfg == null || !(bool)s.Hidden.GetValue(strike)) return;
            object owner = b.EmpireEntity(b.EmpireReference(squadron));
            if (owner == null || !b.MajorEmpire.IsInstanceOfType(owner) || (bool)s.Nuclear.Invoke(strike, null)) return;
            int index = s.TerritoryOf(strike);
            object territory = TerritoryAt(b, index);
            var dice = cfg.RollsDice ? new R.Dice(cfg, b.Seed(), b.Turn(), Convert.ToUInt64(s.Id(strike))) : default(R.Dice);
            int plain = territory == null ? 0 : BestAgainst(b, cfg, owner, territory, default, dice).Air;
            if (plain <= 0) return;

            var airPast = new Dictionary<int, int> { [0] = plain };   // threshold -> the air detection left there
            var exposed = new List<(object Unit, int Left)>();
            int air = 0, threshold = 0;   // of the aircraft that is found best
            foreach (object unit in (IList)s.Strikers(group))
            {
                var facts = unit == null ? null : FactsOf(b, cfg, b.UnitDefinition(unit));
                if (facts == null || !R.SeenStriking(facts.RevealedBy)) continue;
                if (!airPast.TryGetValue(facts.Threshold, out int found))
                    airPast[facts.Threshold] = found = BestAgainst(b, cfg, owner, territory, R.Hidden.Of(R.Kind.Air, facts.Threshold), dice).Air;
                if (found <= 0) continue;   // no detector gets past its threshold: as if nobody watched
                if (found > air) { air = found; threshold = facts.Threshold; }
                exposed.Add((unit, R.AfterStrike(s.UnitStealth(unit), found)));
            }
            if (exposed.Count == 0) return;   // not said in the log: a strike that stays hidden is not given away there either

            s.Hidden.SetValue(strike, false);
            object ship = ShipOf(b, squadron);
            bool apart = ship != null && b.StealthLeft(ship) > 0;
            int had = b.StealthLeft(squadron);
            if (!apart)
            {
                foreach (var striker in exposed)
                    s.SetUnitStealth(striker.Unit, b.FromRaw.Invoke(null, new object[] { striker.Left }));
                s.Refresh();
                s.Status.Invoke(null, new object[] { squadron, true });
            }
            int normal = cfg.RollsDice ? BestAgainst(b, cfg, owner, territory, R.Hidden.Of(R.Kind.Air, threshold), default).Air : air;
            Plugin.Log.LogInfo($"[NavalStealth] hidden aircraft strike territory {index}: air detection {(air != normal ? R.Number(air) : R.Shown(air))} there{(threshold > 0 ? $" past its threshold of {R.Shown(threshold)}" : "")}{(air != normal ? $" (critical roll, normally {R.Number(normal)})" : "")} - the strike by empire {b.EmpireIndex(owner)} is seen; " +
                               (apart ? "aboard a hidden ship, so nothing is taken from either" : $"its stealth goes from {R.Shown(had)} to {R.Shown(b.StealthLeft(squadron))}"));
        }

        /// <summary>
        /// What the report of a strike needs, on its own again: without it the report of a strike that was fired at names the
        /// striker, as the unmodded game's does.
        /// </summary>
        internal sealed class ReportBind
        {
            public readonly MethodBase Begins;                 // AirStrike.Begin(strike, old state, new state): what each state does
            readonly int dogfight;                             // the state in which anti-air and patrols fire, and make the report first
            readonly FieldInfo hidden, record, manager, records, stealthy;
            readonly PropertyInfo row;

            public ReportBind()
            {
                Type strike = Need(GameBinding.AirStrike, "AirStrike"), state = Need(GameBinding.AirStrikeState, "AirStrikeState"),
                     reports = Need(GameBinding.AftermathManager, "BombardmentAftermathManager"), pool = Need(GameBinding.AftermathPool, "BombardmentAftermathManager.BombardmentAftermathInfo"),
                     report = Need(GameBinding.AftermathInfo, "BombardmentAftermathInfo");
                Begins = AccessTools.Method(strike, "Begin", new[] { strike, state, state }) ?? throw new InvalidOperationException("AirStrike.Begin(AirStrike, AirStrikeState, AirStrikeState) not found");
                dogfight = Convert.ToInt32(Enum.Parse(state, "DogfightResolution"));
                hidden = NavalField(strike, "IsInvisible");
                record = NavalField(strike, "BombardmentAftermathIndex");
                manager = NavalField(Need(GameBinding.Sandbox, "Sandbox"), "BombardmentAftermathManager");
                records = NavalField(reports, "BombardmentAftermathInfo");
                row = AccessTools.Property(pool, "Item") ?? throw new InvalidOperationException("PoolAllocator<BombardmentAftermathInfo> has no indexer");
                stealthy = NavalField(report, "IsStealthy");
                if (!Begins.IsStatic || !manager.IsStatic || hidden.FieldType != typeof(bool) || record.FieldType != typeof(int) || stealthy.FieldType != typeof(bool) || !row.CanWrite)
                    throw new InvalidOperationException("the members of an air strike's report are no longer what they were");
            }

            /// <summary>
            /// The game makes the report in two places. Where the bombs fall it notes whether the strike is hidden; where
            /// anti-air or a patrol fires, which comes first, it does not, and the report then names the striker of a hidden
            /// strike. The same note there.
            /// </summary>
            public void Report(object strike, object state)
            {
                if (Convert.ToInt32(state) != dogfight || !(bool)hidden.GetValue(strike)) return;
                int at = (int)record.GetValue(strike);
                object reports = at < 0 ? null : manager.GetValue(null);
                if (reports == null) return;   // nobody fired, or it is a battle, which has a report of its own
                object pool = records.GetValue(reports);
                var index = new object[] { at };
                object report = row.GetValue(pool, index);
                stealthy.SetValue(report, true);
                row.SetValue(pool, report, index);
            }
        }

        static object TerritoryAt(Bind b, int index)
        {
            object ancillary = b.Ancillary.GetValue(null);
            var all = ancillary == null ? null : b.AllTerritories.GetValue(ancillary) as object[];
            int first = index * ((b.MajorEmpires.GetValue(null) as object[])?.Length ?? 0);
            object record = all == null || first < 0 || first >= all.Length ? null : all[first];
            return record == null ? null : b.TerritoryEntity(b.TerritoryReference(record));
        }

        // ---- the table, simulation thread ----

        /// <summary>
        /// Every empire's added detection values in every territory, the best hostile ones against every empire, and the
        /// hidden armies an added value has a say in, for the main thread. Once per simulation frame: within one frame nothing
        /// in the simulation has changed. A table that a new session zeroed is made again whatever the frame is.
        /// </summary>
        internal static void Publish(int frame)
        {
            if (!Live) return;
            if (copyAgain && bind.Ancillary.GetValue(null) is object running) { copyAgain = false; bind.Dirtyfy.Invoke(running, null); }
            var have = table;
            bool zeroed = have != null && have[0] == 0;
            if (frame == publishedFrame && !zeroed) return;
            publishedFrame = frame;
            try
            {
                var b = bind; var cfg = config;
                object ancillary = b.Ancillary.GetValue(null);
                var majors = b.MajorEmpires.GetValue(null) as object[];
                var all = ancillary == null ? null : b.AllTerritories.GetValue(ancillary) as object[];
                int e = majors?.Length ?? 0;
                if (all == null || e == 0 || all.Length % e != 0) { table = null; return; }
                int t = all.Length / e;
                int cells = Cells(e, t);
                object session = b.Running.GetValue(null);
                int player = session == null ? -1 : b.Player(session);
                var hidden = HiddenArmies(b, cfg, player < 0 || player >= e ? null : majors[player], cells, t, out var rows);
                var data = new int[cells + hidden.Count + rows.Count * t];
                hidden.CopyTo(data, cells);
                data[0] = e; data[1] = t; data[2] = hidden.Count / PerArmy;
                var can = new bool[e * e];   // [observer * e + detector], once: the diplomacy does not change inside one publish
                for (int o = 0; o < e; o++)
                    for (int i = 0; i < e; i++)
                        can[o * e + i] = majors[o] != null && CanDetect(b, majors[o], o, i);
                for (int ti = 0; ti < t; ti++)
                {
                    object first = all[ti * e];
                    var city = first == null ? new City { Empire = -1 } : CityOf(b, cfg, b.TerritoryEntity(b.TerritoryReference(first)), default);
                    for (int i = 0; i < e; i++)
                    {
                        var given = GivenBy(b, cfg, all[ti * e + i], i, city, default, default);
                        // the land value is there for one thing only: a further unit changes it, and the game's own does not move
                        for (int v = 0; v < R.Published; v++) data[At(e, t, v, false, ti, i)] = v == R.LandValue && !cfg.CountsLandQuantity ? 0 : given[v];
                    }
                    for (int v = 0; v < R.Published; v++)
                    {
                        int own = At(e, t, v, false, ti, 0), against = At(e, t, v, true, ti, 0);
                        for (int o = 0; o < e; o++)
                            for (int i = 0; i < e; i++)
                                if (can[o * e + i] && data[own + i] > data[against + o]) data[against + o] = data[own + i];
                    }
                }
                for (int k = 0; k < rows.Count; k++) FillRow(b, cfg, data, cells + hidden.Count + k * t, majors[player], player, rows[k], all);
                var before = table;
                table = data;
                // The screen redraws its pins only when the game's own stealth data moved, and that follows the
                // REGULAR value: a destroyer joining a scout may change the naval value alone. Say it the game's way,
                // before the game asks (the hook runs in front of its copy).
                if (!Same(before, data)) b.Dirtyfy.Invoke(ancillary, null);
            }
            catch (Exception ex)
            {
                table = null;   // never the last session's numbers against this one's map
                Plugin.LogOnceWarning("navalstealth:table:" + ex.GetType().Name, "[NavalStealth] the naval and air values for the Intelligence screen could not be computed (first occurrence): " + ex);
            }
        }

        /// <summary>
        /// What is left of the best hostile detection against one kind of hidden army of one empire, in every territory. A
        /// threshold only takes away, so where the values that find it are 0 without one nothing has to be looked at: most of the map.
        /// </summary>
        static void FillRow(Bind b, R.Config cfg, int[] data, int row, object observer, int empire, in R.Hidden army, object[] all)
        {
            int e = data[0], t = data[1];
            for (int ti = 0; ti < t; ti++)
            {
                bool any = (army.Kind & R.Kind.Land) != 0;   // the land value is in the table only while the number of units counts
                for (int v = 0; v < R.Added && !any; v++) any = (army.Kind & R.KindOf(v)) != 0 && data[At(e, t, v, true, ti, empire)] > 0;
                object territory = any && all[ti * e] != null ? b.TerritoryEntity(b.TerritoryReference(all[ti * e])) : null;
                if (territory == null) continue;
                var against = BestAgainst(b, cfg, observer, territory, army, default);
                data[row + ti] = R.Against(army.Kind, against.Land, against.Naval, against.Air, against.Security);
            }
        }

        /// <summary>
        /// The player's hidden armies that are not simply found by the regular value: id (high half, low half), kind, and where its row
        /// of detection past its thresholds will start (0 = it has none). For the
        /// hint under the cursor, which knows its army by id only and is there for the player's own armies alone: a row costs as
        /// much as looking at the whole map, so nobody else gets one. Armies that are found alike share a row.
        /// </summary>
        static List<int> HiddenArmies(Bind b, R.Config cfg, object player, int cells, int territories, out List<R.Hidden> rows)
        {
            var found = new List<int>();
            rows = new List<R.Hidden>();
            object armies = player == null ? null : b.EmpireArmies(player);
            for (int i = 0, n = armies == null ? 0 : b.ArmyList.Count(armies); i < n; i++)
            {
                object army = b.ArmyList.Item(armies, i);
                if (army == null || b.StealthLeft(army) <= 0) continue;
                var hidden = KindOf(b, cfg, army);
                if (hidden.Kind == R.Kind.Land && !hidden.AnyThreshold) continue;
                ulong id = Convert.ToUInt64(b.Id(army));
                int row = hidden.AnyThreshold ? rows.IndexOf(hidden) : -1;
                if (hidden.AnyThreshold && row < 0) { row = rows.Count; rows.Add(hidden); }
                found.Add(unchecked((int)(id >> 32))); found.Add(unchecked((int)id)); found.Add((int)hidden.Kind); found.Add(row);
            }
            // the rows stand behind the last army
            for (int i = PerArmy - 1; i < found.Count; i += PerArmy) found[i] = found[i] < 0 ? 0 : cells + found.Count + found[i] * territories;
            return found;
        }

        static bool Same(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// Names in the file that are no unit, district or infrastructure of this game: said once per launch, they have no effect.
        /// Asked for at every synchronization of a running session until the game's definitions are there, so the
        /// line does not wait for someone to open the Intelligence screen. Simulation thread.
        /// </summary>
        internal static void CheckNamesOnce()
        {
            if (censusDone || !Live) return;
            var b = bind; var cfg = config;
            try
            {
                if (b.GetDatabase == null) { censusDone = true; return; }
                if (!(b.GetDatabase.Invoke(null, new object[] { b.Constructible }) is IEnumerable database)) return;
                var units = new HashSet<string>(StringComparer.Ordinal);
                var districts = new HashSet<string>(StringComparer.Ordinal);
                var infrastructures = new HashSet<string>(StringComparer.Ordinal);
                foreach (object definition in database)
                {
                    if (definition == null) continue;
                    if (b.UnitDefinitionType.IsInstanceOfType(definition)) units.Add(b.UnitName(definition)?.ToString() ?? "");
                    else if (b.DistrictDefinitionType.IsInstanceOfType(definition)) districts.Add(b.DistrictName(definition)?.ToString() ?? "");
                    else if (b.InfrastructureType.IsInstanceOfType(definition)) infrastructures.Add(b.InfrastructureName(definition)?.ToString() ?? "");
                }
                if (units.Count == 0 || districts.Count == 0 || infrastructures.Count == 0) return;   // not loaded, or not the database expected: say nothing rather than call every name wrong
                censusDone = true;
                SayUnknown("unit", "units", units, cfg.UnitRevealedBy.Keys, cfg.UnitThreshold.Keys, cfg.Naval.UnitFixed.Keys, cfg.Air.UnitFixed.Keys, cfg.Security.UnitFixed.Keys);
                SayUnknown("district", "districts", districts, cfg.Naval.DistrictFixed.Keys, cfg.Air.DistrictFixed.Keys, cfg.Security.DistrictFixed.Keys);
                SayUnknown("infrastructure", "infrastructure", infrastructures, cfg.Naval.InfrastructureFixed.Keys, cfg.Air.InfrastructureFixed.Keys, cfg.Security.InfrastructureFixed.Keys);
            }
            catch (Exception ex) { censusDone = true; Plugin.Log.LogWarning("[NavalStealth] the names in " + R.FileName + " could not be checked against the game: " + ex.Message); }
        }

        static void SayUnknown(string one, string many, HashSet<string> known, params IEnumerable<string>[] lists)
        {
            var unknown = lists.SelectMany(x => x).Where(n => !known.Contains(n)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
            if (unknown.Length > 0) Plugin.Log.LogWarning($"[NavalStealth] {unknown.Length} {one} name(s) in {R.FileName} are not {many} of this game (no effect): {string.Join(", ", unknown)}");
        }

        // ---- the table's readers, any thread ----

        const int Header = 3, PerArmy = 4;
        static int Cells(int empires, int territories) => Header + 2 * R.Published * territories * empires;   // where the hidden armies start
        static int At(int empires, int territories, int value, bool against, int territory, int empire) =>
            Header + (2 * value + (against ? 1 : 0)) * territories * empires + territory * empires + empire;
        static int Cell(int value, int territory, int empire, bool against)
        {
            var d = table;
            return Holds(d, territory, empire) ? d[At(d[0], d[1], value, against, territory, empire)] : 0;
        }
        static bool Holds(int[] d, int territory, int empire)
        {
            if (d == null || d.Length < Header) return false;
            int e = d[0], t = d[1];
            return e > 0 && t > 0 && empire >= 0 && empire < e && territory >= 0 && territory < t && d.Length >= Cells(e, t);
        }
        /// <summary>True when the table has this territory for this empire: a 0 read from it is then a real 0.</summary>
        internal static bool Knows(int territory, int empire) => Holds(table, territory, empire);
        /// <summary>What the popup says about the numbers, from the settings in force.</summary>
        internal static string Explanation() { var cfg = config; return cfg == null ? "" : R.Explain(cfg); }
        /// <summary>This empire's own naval (0) or air (1) detection in the territory, raw. 0 = none, or not known yet.</summary>
        internal static int Own(int value, int territory, int empire) => Cell(value, territory, empire, false);
        /// <summary>The best hostile naval (0) or air (1) detection against this empire in the territory, raw.</summary>
        internal static int Against(int value, int territory, int empire) => Cell(value, territory, empire, true);
        /// <summary>Where this hidden army stands in the table; -1 = nowhere: the regular value finds it.</summary>
        static int HiddenAt(int[] d, ulong id)
        {
            if (d == null || d.Length < Header) return -1;
            int high = unchecked((int)(id >> 32)), low = unchecked((int)id), first = Cells(d[0], d[1]), end = first + d[2] * PerArmy;
            for (int i = first; i < end; i += PerArmy)
                if (d[i] == high && d[i + 1] == low) return i;
            return -1;
        }
        /// <summary>The detection that would wear this hidden army down in that territory, raw: what the hint under the cursor counts with.</summary>
        internal static int AgainstArmy(int regularRaw, int territory, int empire, ulong army)
        {
            var d = table;
            int at = HiddenAt(d, army);
            if (at < 0) return regularRaw;
            var kind = (R.Kind)d[at + 2];
            if (d[at + 3] > 0) return territory >= 0 && territory < d[1] ? d[d[at + 3] + territory] : regularRaw;
            return kind == R.Kind.Land ? regularRaw : R.Against(kind, regularRaw, Against(R.NavalValue, territory, empire), Against(R.AirValue, territory, empire), Against(R.SecurityValue, territory, empire));
        }

        // ---- test seams ----
        internal static void UseForTests(R.Config cfg) { config = cfg; wanted = cfg != null; if (cfg == null) Live = false; rollsSaid = 0; unitFacts.Clear(); definitionNames.Clear(); table = null; publishedFrame = -1; }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthRule
    {
        static bool Prepare() => NavalStealth.Prepare();
        static IEnumerable<MethodBase> TargetMethods() => NavalStealth.Targets;
        // Harmony calls this after each method and once when it is through with the class; the exception is null on success
        static void Cleanup(Exception exception) => NavalStealth.Settle(exception);

        [HarmonyPriority(Priority.Last)]
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            return NavalStealth.Rewrite(instructions, original, generator);
        }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthAirStrike
    {
        static NavalStealth.StrikeBind strike;
        static bool Prepare()
        {
            if (!NavalStealth.Bound) return false;
            if (strike != null) return true;
            try { strike = new NavalStealth.StrikeBind(); return true; }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[NavalStealth] an air strike is not looked at where it strikes, it goes by the game's own rule - the rest of the feature is not affected: " + ex.Message);
                return false;
            }
        }
        static MethodBase TargetMethod() => strike.Attackers;

        // Behind the game's own step, on the simulation thread. __0 is the squadron, __2 the strike's group with the units that take part.
        static void Postfix(object __instance, object __0, object __2)
        {
            if (!NavalStealth.Live) return;
            try { NavalStealth.Strike(strike, __instance, __0, __2); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:strike:" + ex.GetType().Name, "[NavalStealth] the air strike detection update failed (first occurrence): " + ex); }
        }
    }

    // The report of a hidden strike that anti-air or a patrol fired at is anonymous like any other hidden strike's.
    [HarmonyPatch] internal static class Hk_NavalStealthStrikeReport
    {
        static NavalStealth.ReportBind report;
        static bool Prepare()
        {
            if (!NavalStealth.Bound) return false;
            if (report != null) return true;
            try { report = new NavalStealth.ReportBind(); return true; }
            catch (Exception ex)
            {
                Plugin.Log.LogWarning("[NavalStealth] the report of a hidden strike that was fired at names the striker, as in the unmodded game - the rest of the feature is not affected: " + ex.Message);
                return false;
            }
        }
        static MethodBase TargetMethod() => report.Begins;

        // Simulation thread. __0 is the strike, __2 the state it has just entered.
        static void Postfix(object __0, object __2)
        {
            if (!NavalStealth.Live) return;
            try { report.Report(__0, __2); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:report:" + ex.GetType().Name, "[NavalStealth] a hidden strike's report could not be made anonymous (first occurrence): " + ex); }
        }
    }

    // The land value with the number of units in it, for the screens: the game's pick of the best hostile empire and the
    // value it copies, in the four methods that do so. All of them or none (NavalStealth.ScreensCount): a pick by number
    // beside a value without it would name the wrong empire. The rule does not need this class (RawAgainst finds its own best).
    [HarmonyPatch] internal static class Hk_NavalStealthLandShown
    {
        [ProcessLived("the four game methods that copy a land value; found once, while patching")]
        static MethodBase[] copies;
        [ProcessLived("which of the copies are rewritten; patching only")]
        static readonly HashSet<MethodBase> rewritten = new HashSet<MethodBase>();
        [ProcessLived("in the order of copies: how often each picks the best empire and how often it reads a land value; never written")]
        static readonly int[] picks = { 1, 0, 1, 1 }, reads = { 0, 1, 2, 3 };

        static bool Prepare()
        {
            if (!NavalStealth.Prepare()) return false;
            if (copies != null) return true;
            if (NavalStealth.BoundForTests.Pick == null) return false;   // said already
            try
            {
                var found = new MethodBase[]
                {
                    AccessTools.Method(GameBinding.StealthCursorSnapshot, "Synchronize", new[] { GameBinding.StealthCursorData, typeof(int) })
                        ?? throw new InvalidOperationException("StealthCursorSnapshot.Synchronize(Data, int) not found"),
                    NavalStealth.NavalMethod(GameBinding.StealthCursorSnapshot, "SynchronizeStealthTerritoryInfo"),   // the screen's own copy: pins, the selected line, the move hint
                    NavalStealth.NavalMethod(GameBinding.StealthAncillary, "ProcessStealthDetectionAtRequest"),       // the value under the cursor
                    NavalStealth.NavalMethod(GameBinding.StealthAncillary, "ProcessStealthTerritoryDetectionDetails"), // the pin's popup
                };
                for (int i = 0; i < found.Length; i++) Sites(PatchProcessor.GetOriginalInstructions(found[i]), found[i], picks[i], reads[i]);
                copies = found;
                return true;
            }
            catch (Exception ex) { NavalStealth.ScreensOff(ex.Message); return false; }
        }
        static IEnumerable<MethodBase> TargetMethods() => copies;

        // after each method, and once when Harmony is through with the class
        static void Cleanup(Exception exception)
        {
            if (exception != null) NavalStealth.ScreensOff(exception.Message);
            else if (copies != null && copies.All(rewritten.Contains)) NavalStealth.ScreensReady();
        }

        /// <summary>Where the method picks the best hostile empire (Item1) and where it reads a land value (Item2).</summary>
        internal static Tuple<List<int>, List<int>> Sites(List<CodeInstruction> code, MethodBase original, int expectedPicks, int expectedReads)
        {
            var b = NavalStealth.BoundForTests;
            List<int> pick = new List<int>(), read = new List<int>();
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].Calls(b.Pick)) pick.Add(i);
                if (i + 1 < code.Count && code[i].opcode == OpCodes.Ldflda && Equals(code[i].operand, b.Detection) && code[i + 1].Calls(b.PropertyValue)) read.Add(i);
            }
            if (pick.Count != expectedPicks || read.Count != expectedReads)
                throw new InvalidOperationException($"{original.Name}: {pick.Count} pick(s) of the best detection and {read.Count} read(s) of it, expected {expectedPicks} and {expectedReads}");
            return Tuple.Create(pick, read);
        }

        // `ancillary.GetBestStealthDetection(observer, territory, excluded)` -> `PickBest(the same four)`: one call for one;
        // `record.DetectionForTerritory.Value` -> `FixedPointFromRawValue(RawLand(record))`: two instructions for two
        [HarmonyPriority(Priority.Last)]
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            try { return Rewrite(code, original); }
            // also on a later re-patch by another mod, whose patch must still install: Rewrite changes nothing before every site is found
            catch (Exception ex) { NavalStealth.ScreensOff($"{original?.Name} could not be rewritten: {ex.Message}"); return code; }
        }

        static IEnumerable<CodeInstruction> Rewrite(List<CodeInstruction> code, MethodBase original)
        {
            int which = Array.IndexOf(copies, original);
            var sites = Sites(code, original, picks[which], reads[which]);
            foreach (int i in sites.Item1) { code[i].opcode = OpCodes.Call; code[i].operand = ((Func<object, object, int, int, object>)NavalStealth.PickBest).Method; }
            foreach (int i in sites.Item2)
            {
                code[i].opcode = OpCodes.Call; code[i].operand = ((Func<object, int>)NavalStealth.RawLand).Method;
                code[i + 1].opcode = OpCodes.Call; code[i + 1].operand = NavalStealth.FixedFromRaw;
            }
            rewritten.Add(original);
            return code;
        }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthTable
    {
        static MethodBase all, sync;
        static FieldInfo screen, frame;
        static PropertyInfo enabled;
        static bool Ready => all != null && sync != null && screen != null && frame != null && enabled != null;
        // false = this class patches nothing (Harmony asks before it looks for targets, and again per target)
        static bool Prepare()
        {
            if (!NavalStealth.Bound) return false;
            if (Ready) return true;
            // every screen's copy, one after the other: the forces list copies BEFORE the detection screen, and both
            // look at the same "did the stealth data move" counter
            all = GameBinding.InteropSnapshots == null ? null : AccessTools.Method(GameBinding.InteropSnapshots, "Synchronize", Type.EmptyTypes);
            screen = GameBinding.InteropSnapshots == null ? null : AccessTools.Field(GameBinding.InteropSnapshots, "StealthCursorSnapshot");
            enabled = GameBinding.StealthCursorSnapshot == null ? null : AccessTools.Property(GameBinding.StealthCursorSnapshot, "Enabled");
            frame = AccessTools.Field(GameBinding.Sandbox, "Frame");
            // the snapshot's own (data, frame) overload: its base class has others of the name
            sync = GameBinding.StealthCursorSnapshot != null && GameBinding.StealthCursorData != null
                 ? AccessTools.Method(GameBinding.StealthCursorSnapshot, "Synchronize", new[] { GameBinding.StealthCursorData, typeof(int) }) : null;
            if (Ready) return true;
            Plugin.Log.LogWarning("[NavalStealth] NOT found: Snapshots.Synchronize, StealthCursorSnapshot.Synchronize or .Enabled, or Sandbox.Frame - the Intelligence screen shows no naval and air values (the rule itself is not affected)");
            return false;
        }
        static IEnumerable<MethodBase> TargetMethods() => new[] { all, sync };

        // In FRONT of the game's copy, on the simulation thread. No instance = the round over every screen (ten times
        // a second at most): it makes the table only while the detection data is asked for (the Intelligence screen,
        // or a selected army). An instance = the detection data's own copy: that one was asked for by definition, also
        // when it was switched on a moment after the round began.
        static void Prefix(object __instance)
        {
            if (!NavalStealth.Live) return;
            try
            {
                NavalStealth.CheckNamesOnce();
                if (__instance == null)
                {
                    object data = screen.GetValue(null);
                    if (data == null || !(bool)enabled.GetValue(data, null)) return;
                }
                NavalStealth.Publish((int)frame.GetValue(null));
            }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:sync:" + ex.GetType().Name, "[NavalStealth] the naval and air values for the Intelligence screen could not be computed (first occurrence): " + ex); }
        }
    }

    // The Intelligence screen: three widgets show a territory's detection, and each gets the naval and the air value
    // behind the game's own text. Presentation only, MAIN thread. The game writes each label afresh on every refresh, so the
    // value is appended once per refresh and never piles up.
    internal static class NavalStealthScreen
    {
        sealed class UiBind
        {
            public readonly FieldInfo Snapshot, PinLabel, PinTerritory, HostileLabel, MyLabel, AboutLabel, RequestTerritory, RequestEmpire, SelectedLabel, Local, AgainstPlayer, Selected;
            public readonly PropertyInfo Data, Text;
            public UiBind()
            {
                Snapshot = ScreenField(GameBinding.InteropSnapshots, "StealthCursorSnapshot");
                Data = ScreenProperty(GameBinding.StealthCursorSnapshot, "PresentationData");
                Local = ScreenField(GameBinding.StealthCursorData, "LocalEmpireIndex");
                AgainstPlayer = ScreenField(GameBinding.StealthCursorData, "ShowDetectionAgainstPlayer");
                Selected = ScreenField(GameBinding.StealthCursorData, "SelectedTerritoryIndex");
                PinLabel = ScreenField(GameBinding.StealthPinCore, "toggleLabel");
                PinTerritory = ScreenField(GameBinding.StealthPinCore, "territoryIndex");
                Text = ScreenProperty(GameBinding.StealthPinLabel, "Text");
                HostileLabel = ScreenField(GameBinding.StealthDetailsBrick, "hostileDetectionValueLabel");
                MyLabel = ScreenField(GameBinding.StealthDetailsBrick, "myDetectionValueValueLabel");
                AboutLabel = ScreenField(GameBinding.StealthDetailsBrick, "allDetectionDescription");
                RequestTerritory = ScreenField(GameBinding.StealthDetailsRequest, "TerritoryIndex");
                RequestEmpire = ScreenField(GameBinding.StealthDetailsRequest, "MajorEmpireIndex");
                SelectedLabel = ScreenField(GameBinding.StealthSelectedTerritory, "territoryStealthDetectionLabel");
                if (Text.PropertyType != typeof(string) || !Text.DeclaringType.IsAssignableFrom(HostileLabel.FieldType)
                    || !Text.DeclaringType.IsAssignableFrom(MyLabel.FieldType) || !Text.DeclaringType.IsAssignableFrom(AboutLabel.FieldType) || !Text.DeclaringType.IsAssignableFrom(SelectedLabel.FieldType))
                    throw new InvalidOperationException("a detection label of the Intelligence screen is no longer a text label");
            }
        }

        [MainThread("the Intelligence screen's refresh")] [ProcessLived("the screen's members, resolved once")]
        static UiBind ui;

        /// <summary>Main thread, at hook time. False = the screen shows no naval and air values (said once).</summary>
        internal static bool Prepare()
        {
            if (ui != null) return true;
            if (!NavalStealth.Bound) return false;
            try { ui = new UiBind(); return true; }
            catch (Exception ex)
            {
                if (Plugin.Once("navalstealth:screen"))
                    Plugin.Log.LogWarning("[NavalStealth] the Intelligence screen and the move hint show no naval and air values - the rule itself is not affected: " + ex.Message);
                return false;
            }
        }

        static string PinFormat => R.FormatFor(Plugin.NavalStealthPinText != null ? Plugin.NavalStealthPinText.Value : R.DefaultPinText, false, NavalStealth.UsesSecurity);
        static string LabelFormat => R.FormatFor(Plugin.NavalStealthLabelText != null ? Plugin.NavalStealthLabelText.Value : R.DefaultLabelText, true, NavalStealth.UsesSecurity);

        // ---- the popup's two lines are 360 wide and made for one number ----
        // The detection sign behind the number is a picture of its own, inside the label, in a margin of 28 on its right. With
        // all the values in the line there is no room for it: the picture is hidden and its margin given to the text, and a
        // line that is still too wide (numbers of two digits) gets smaller letters by the label's own rule, as the game's pin
        // does it. Undone when the popup is the game's again.
        const float PopupLineWidth = 344f;      // the popup's 360, less 8 on either side
        const uint PopupSmallestLetter = 14;    // from 22; the pin's own limit too
        sealed class RoomBind
        {
            public readonly FieldInfo Transform, Children, ChildrenData, ChildrenCount, MarginRight;
            public readonly PropertyInfo Margins, WidthMax, SmallestLetter, Visible;
            public RoomBind()
            {
                Type label = GameBinding.StealthPinLabel, box = GameBinding.UiTransform;
                Transform = ScreenField(label, "UITransform");
                Margins = ScreenProperty(label, "Margins");
                WidthMax = ScreenProperty(label, "AutoAdjustWidthMax");
                SmallestLetter = ScreenProperty(label, "AutoAdjustFontSizeMin");
                Visible = ScreenProperty(box, "VisibleSelf");
                Children = ScreenField(box, "children");   // the field: Children is a ref property, which reflection cannot read
                ChildrenData = ScreenField(Children.FieldType, "Data");
                ChildrenCount = ScreenField(Children.FieldType, "Count");
                MarginRight = ScreenField(Margins.PropertyType, "Right");
                if (WidthMax.PropertyType != typeof(float) || SmallestLetter.PropertyType != typeof(uint) || Visible.PropertyType != typeof(bool) || MarginRight.FieldType != typeof(float))
                    throw new InvalidOperationException("the popup's label is no longer what it was");
            }
        }
        [MainThread("the popup's labels")] [ProcessLived("the label's members, resolved once")]
        static RoomBind room;
        [MainThread("the popup's labels")] [ProcessLived("they cannot be resolved, or a change failed: the popup keeps its sign")]
        static bool noRoom;
        [MainThread("the popup's labels")] [ProcessLived("the sign's margin as the game made it, the same on both lines; 0 = nothing was changed yet")]
        static float signMargin;
        /// <summary>True once a popup's lines were changed: from then on they have to be given back when the feature goes off.</summary>
        internal static bool PopupChanged => signMargin > 0;

        static void MakeRoom(object label, bool ours)
        {
            if (label == null || noRoom) return;
            try
            {
                var r = room ?? (room = new RoomBind());
                object margins = r.Margins.GetValue(label, null);
                float right = (float)r.MarginRight.GetValue(margins);
                if (ours && right > 0) signMargin = right;
                r.MarginRight.SetValue(margins, ours ? 0f : signMargin);
                r.Margins.SetValue(label, margins, null);
                r.WidthMax.SetValue(label, ours ? PopupLineWidth : 0f, null);
                r.SmallestLetter.SetValue(label, ours ? PopupSmallestLetter : 0u, null);
                object children = r.Children.GetValue(r.Transform.GetValue(label));
                var each = r.ChildrenData.GetValue(children) as Array;
                for (int i = 0, n = each == null ? 0 : (int)r.ChildrenCount.GetValue(children); i < n; i++) r.Visible.SetValue(each.GetValue(i), !ours, null);
            }
            catch (Exception ex)
            {
                noRoom = true;
                Plugin.Log.LogWarning("[NavalStealth] the detection popup keeps its sign, and its line of values may be too wide - the values themselves are not affected: " + ex.Message);
            }
        }

        static FieldInfo ScreenField(Type t, string name) =>
            (t == null ? null : AccessTools.Field(t, name)) ?? throw new InvalidOperationException($"{t?.Name ?? "a screen type"}.{name} not found");
        static PropertyInfo ScreenProperty(Type t, string name) =>
            (t == null ? null : AccessTools.Property(t, name)) ?? throw new InvalidOperationException($"{t?.Name ?? "a screen type"}.{name} not found");

        // the added values of one territory behind the text of one label: against the empire, or its own
        static void Append(object label, string format, bool against, int territory, int empire, bool zeroToo)
        {
            if (label == null) return;
            int naval = against ? NavalStealth.Against(R.NavalValue, territory, empire) : NavalStealth.Own(R.NavalValue, territory, empire);
            int air = against ? NavalStealth.Against(R.AirValue, territory, empire) : NavalStealth.Own(R.AirValue, territory, empire);
            int security = against ? NavalStealth.Against(R.SecurityValue, territory, empire) : NavalStealth.Own(R.SecurityValue, territory, empire);
            string text = ui.Text.GetValue(label, null) as string;
            string with = R.PinText(format, text, naval, air, zeroToo, security);
            if (!string.Equals(text, with, StringComparison.Ordinal)) ui.Text.SetValue(label, with, null);
        }

        // What the popup asked about last. The game sends the popup's request to the simulation, CLEARS it when the answer
        // is there, and only then fills the labels: by that time the request names no territory and no empire any more.
        [MainThread("the popup's request")] [ProcessLived("the popup that asked last: the same few objects for the whole process")]
        static object askedBy;
        [MainThread("the popup's request")] [ProcessLived("the territory it asked about, written with askedBy on every request")]
        static int askedTerritory = -1;
        [MainThread("the popup's request")] [ProcessLived("the empire it asked for, written with askedBy on every request")]
        static int askedEmpire = -1;

        /// <summary>The popup has filled its request: remember what it is about.</summary>
        internal static void Asked(object brick, object request)
        {
            askedBy = null;
            if (request == null) return;
            askedTerritory = (int)ui.RequestTerritory.GetValue(request);
            askedEmpire = (int)ui.RequestEmpire.GetValue(request);
            askedBy = brick;
        }

        /// <summary>The round pin of one territory: hostile detection or your own, whichever the screen's switch shows.</summary>
        internal static void AfterPin(object pin)
        {
            object data = ui.Data.GetValue(ui.Snapshot.GetValue(null), null);
            if (data == null) return;
            int territory = (int)ui.PinTerritory.GetValue(pin), local = (int)ui.Local.GetValue(data);
            bool against = (bool)ui.AgainstPlayer.GetValue(data);
            Append(ui.PinLabel.GetValue(pin), PinFormat, against, territory, local, false);
        }

        /// <summary>The pin's popup: every value, for the territory and the empire it asked about, and what they are.</summary>
        internal static void AfterDetails(object brick)
        {
            string format = LabelFormat;
            bool ours = NavalStealth.Live && ReferenceEquals(brick, askedBy) && NavalStealth.Knows(askedTerritory, askedEmpire) && !string.IsNullOrWhiteSpace(format);
            object hostile = ui.HostileLabel.GetValue(brick), mine = ui.MyLabel.GetValue(brick);
            if (ours || PopupChanged) { MakeRoom(hostile, ours); MakeRoom(mine, ours); }
            if (!ours) return;
            Append(hostile, format, true, askedTerritory, askedEmpire, true);
            Append(mine, format, false, askedTerritory, askedEmpire, true);
            object about = ui.AboutLabel.GetValue(brick);
            if (about != null) ui.Text.SetValue(about, ui.Text.GetValue(about, null) + "\n" + NavalStealth.Explanation(), null);
        }

        /// <summary>The selected territory's line in the forces list: your own detection there.</summary>
        internal static void AfterSelected(object panel, object data)
        {
            if (data == null) return;
            int territory = (int)ui.Selected.GetValue(data), local = (int)ui.Local.GetValue(data);
            if (NavalStealth.Knows(territory, local)) Append(ui.SelectedLabel.GetValue(panel), LabelFormat, false, territory, local, true);
        }

        /// <summary>The empire the screen's data was copied for: the player. -1 = no data yet.</summary>
        internal static int LocalEmpire()
        {
            object data = ui.Data.GetValue(ui.Snapshot.GetValue(null), null);
            return data == null ? -1 : (int)ui.Local.GetValue(data);
        }
    }

    // The hint under the cursor when a hidden army is given a move: "{territory} has {detection}, {army} will be
    // discovered in {turns}". The game reads the regular hostile value of the target territory into a local and decides
    // everything by it: whether the hint is shown at all, the number and the turns. The rewrite puts the value that finds
    // THIS army into that local. Presentation only, MAIN thread.
    [HarmonyPatch] internal static class Hk_NavalStealthMoveHint
    {
        static MethodBase hint;
        static FieldInfo row, value;
        static MethodInfo raw;
        static Func<object, object> cursorArmy;

        static bool Prepare()
        {
            if (!NavalStealthScreen.Prepare()) return false;
            if (hint != null) return true;
            try
            {
                var m = (GameBinding.ArmyCursorHint == null ? null : AccessTools.DeclaredMethod(GameBinding.ArmyCursorHint, "Refresh", new[] { typeof(System.Text.StringBuilder) }))
                        ?? throw new InvalidOperationException("BaseArmyCursorClient.Refresh(StringBuilder) not found");
                row = (GameBinding.StealthTerritoryRow == null ? null : AccessTools.Field(GameBinding.StealthTerritoryRow, "StealthDataAgainstLocalPlayer"))
                      ?? throw new InvalidOperationException("StealthPerTerritoryInfo.StealthDataAgainstLocalPlayer not found");
                value = AccessTools.Field(GameBinding.StealthTerritoryValues, "DetectionForTerritory");
                raw = AccessTools.PropertyGetter(GameBinding.FixedPoint, "Raw");
                if (value == null || value.FieldType != GameBinding.FixedPoint || raw == null || raw.ReturnType != typeof(int))
                    throw new InvalidOperationException("StealthTerritoryInfo.DetectionForTerritory or FixedPoint.Raw is no longer what it was");
                cursorArmy = (GameBinding.ArmyCursor == null ? null : FastMember.Getter<object>(GameBinding.ArmyCursor, "EntityGUID"))
                             ?? throw new InvalidOperationException("BaseArmyCursor.EntityGUID cannot be read");
                Find(PatchProcessor.GetOriginalInstructions(m), m, out _, out _, out _);
                hint = m;
                return true;
            }
            catch (Exception ex) { Off(ex); return false; }
        }
        static MethodBase TargetMethod() => hint;

        static void Off(Exception ex)
        {
            if (Plugin.Once("navalstealth:hint"))
                Plugin.Log.LogWarning("[NavalStealth] the hint under the cursor for a hidden army's move quotes the land detection for ships, aircraft and spies too - the rule itself is not affected: " + ex.Message);
        }

        // the one read `rows[territory].StealthDataAgainstLocalPlayer.DetectionForTerritory`, its territory, and the cursor
        static void Find(List<CodeInstruction> code, MethodBase original, out int at, out CodeInstruction territory, out CodeInstruction cursor)
        {
            var locals = original.GetMethodBody()?.LocalVariables;
            at = -1; territory = null; cursor = null;
            for (int i = 3; i + 1 < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldfld || !Equals(code[i].operand, value)) continue;
                if (at >= 0) throw new InvalidOperationException("the hint reads the detection more than once");
                if (code[i - 1].opcode != OpCodes.Ldflda || !Equals(code[i - 1].operand, row) || code[i - 2].opcode != OpCodes.Ldelema
                    || NavalStealth.LocalTypeOf(code[i - 3], locals) != typeof(int) || code[i + 1].labels.Count != 0 || code[i + 1].blocks.Count != 0)
                    throw new InvalidOperationException("the hint no longer reads the detection of one territory");
                at = i;
                territory = new CodeInstruction(code[i - 3].opcode, code[i - 3].operand);
                for (int k = i - 4; k >= 0 && cursor == null; k--)
                    if (GameBinding.ArmyCursor.IsAssignableFrom(NavalStealth.LocalTypeOf(code[k], locals) ?? typeof(object)))
                        cursor = new CodeInstruction(code[k].opcode, code[k].operand);
            }
            if (at < 0 || cursor == null) throw new InvalidOperationException("the hint's detection read, or the cursor it is for, was not found");
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            try
            {
                Find(code, original, out int at, out var territory, out var cursor);
                var was = generator.DeclareLocal(GameBinding.FixedPoint);
                code.InsertRange(at + 1, new[]
                {
                    new CodeInstruction(OpCodes.Stloc, was), new CodeInstruction(OpCodes.Ldloca, was), new CodeInstruction(OpCodes.Call, raw),
                    territory, cursor,
                    new CodeInstruction(OpCodes.Call, ((Func<int, int, object, int>)Value).Method),
                    new CodeInstruction(OpCodes.Call, NavalStealth.FixedFromRaw),
                });
            }
            catch (Exception ex) { Off(ex); }   // the game's own hint, whole
            return code;
        }

        /// <summary>The hint's detection for the selected army: the game's own number unless an added value has a say in it.</summary>
        public static int Value(int regularRaw, int territory, object cursor)
        {
            if (!NavalStealth.Live || cursor == null) return regularRaw;
            try { return NavalStealth.AgainstArmy(regularRaw, territory, NavalStealthScreen.LocalEmpire(), Convert.ToUInt64(cursorArmy(cursor))); }
            catch (Exception ex)
            {
                Plugin.LogOnceWarning("navalstealth:hint:" + ex.GetType().Name, "[NavalStealth] the move hint's naval or air value failed - the regular detection is shown (first occurrence): " + ex);
                return regularRaw;
            }
        }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthPin
    {
        static MethodBase pin;
        static bool Prepare()
        {
            if (!NavalStealthScreen.Prepare()) return false;
            if (pin != null) return true;
            pin = AccessTools.Method(GameBinding.StealthPinCore, "RefreshToggle");
            if (pin == null) Plugin.Log.LogWarning("[NavalStealth] NOT found: TerritoryStealthDetectionPin_Core.RefreshToggle - the Intelligence screen's pins show no naval and air values (the rule itself is not affected)");
            return pin != null;
        }
        static MethodBase TargetMethod() => pin;

        // Runs for every visible pin on every refresh of the Intelligence screen: while the feature is not live it returns at once.
        static void Postfix(object __instance)
        {
            if (!NavalStealth.Live) return;
            try { NavalStealthScreen.AfterPin(__instance); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:pin:" + ex.GetType().Name, "[NavalStealth] showing the naval and air values on a pin failed - the game's own text stands (first occurrence): " + ex); }
        }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthPopupAsk
    {
        static MethodBase ask;
        static bool Prepare()
        {
            if (!NavalStealthScreen.Prepare()) return false;
            if (ask != null) return true;
            ask = GameBinding.StealthDetailsBrick.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly)
                .SingleOrDefault(m => m.Name == "TryBindRequest" && m.GetParameters().Length == 4 && m.GetParameters()[3].ParameterType == GameBinding.StealthDetailsRequest);
            if (ask == null) Plugin.Log.LogWarning("[NavalStealth] NOT found: the request of the detection popup - it shows no naval and air values (the rule itself is not affected)");
            return ask != null;
        }
        static MethodBase TargetMethod() => ask;

        // __3 is the popup's request, just filled in
        static void Postfix(object __instance, object __3)
        {
            if (!NavalStealth.Live) return;
            try { NavalStealthScreen.Asked(__instance, __3); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:ask:" + ex.GetType().Name, "[NavalStealth] the detection popup's territory could not be read - it shows no naval and air values (first occurrence): " + ex); }
        }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthLabels
    {
        static MethodBase details, selected;
        static bool Prepare()
        {
            if (!NavalStealthScreen.Prepare()) return false;
            if (details != null && selected != null) return true;
            // the widgets' OWN methods: the tooltip's base class declares the same name for its other request types
            details = AccessTools.DeclaredMethod(GameBinding.StealthDetailsBrick, "BindRequestedData", new[] { GameBinding.StealthDetailsRequest });
            selected = AccessTools.DeclaredMethod(GameBinding.StealthSelectedTerritory, "RefreshSelectedTerritory");
            if (details != null && selected != null) return true;
            Plugin.Log.LogWarning("[NavalStealth] NOT found: the refresh of the detection tooltip or of the selected territory's line - they show no naval and air values (the rule itself is not affected)");
            return false;
        }
        static IEnumerable<MethodBase> TargetMethods() => new[] { details, selected };

        // __0 is the popup's request (already cleared by the game, see Asked), or the screen's data: a class instance either way
        static void Postfix(object __instance, object __0)
        {
            if (!NavalStealth.Live && !NavalStealthScreen.PopupChanged) return;
            try
            {
                if (details.DeclaringType.IsInstanceOfType(__instance)) NavalStealthScreen.AfterDetails(__instance);
                else if (NavalStealth.Live) NavalStealthScreen.AfterSelected(__instance, __0);
            }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:labels:" + ex.GetType().Name, "[NavalStealth] showing the naval and air values failed - the game's own text stands (first occurrence): " + ex); }
        }
    }
}
