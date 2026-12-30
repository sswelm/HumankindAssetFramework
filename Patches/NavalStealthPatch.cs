// NavalStealthPatch.cs — a second detection value, "naval stealth detection", that wears hidden ships down (2026-12-29).
//
// The game has ONE detection value per empire and territory, and every hidden army or squadron in a territory loses
// that many stealth points a turn to the highest hostile one (StealthAncillary, decompiled 2026-12-29). A submarine is
// found by a spy catcher exactly as fast as by a destroyer. haf_naval_stealth.json in BepInEx/config adds a second
// value; the rules and the file's format are in NavalStealthRules.cs, this file is the glue. Without the file every
// hook here is inert and the game's own code runs.
//
// NOTHING is added to the game's data or to a save: the naval value is not a simulation property. It is computed when
// it is asked for, from what the simulation holds at that moment (who stands in the territory, the regular detection
// each has, the file). Adding a property was tried first and works (the engine finds properties by name in tables a
// plugin can extend), but a data asset that NAMES a property the engine does not know stops the game's descriptor
// compile with an exception, so the mod's data could never have used it without this plugin installed.
//
//   1. THE RULE (simulation thread). Eleven places in the game read "the best hostile detection in this territory" for
//      one hidden army or squadron: the turn's stealth loss, the under-detection test, the turns-left counts, the
//      two warnings, infiltration experience. Each read is `best.DetectionForTerritory.Value`; the transpiler puts a
//      branch in front of it. While the feature is not live the branch falls through to the game's own two
//      instructions. When it is live the value comes from RawAgainst(best, the army): the regular value, the naval
//      value, or the higher of the two, by the army's units.
//   2. THE TABLE (simulation thread, once per simulation frame while the screen's data is being copied). Every
//      empire's naval detection in every territory, and the best hostile one against every empire, in one int array
//      that is replaced whole. It is made BEFORE the game copies its own numbers for the screen, never after: the
//      game copies once per frame, and a frame passes only when something happened, so a table made afterwards (or
//      held back by a timer) would stay unseen until the next event.
//   3. THE SCREEN (main thread). The Intelligence screen's pin, its tooltip and the selected territory's line get the
//      naval value from that table behind the game's own text. Display only.
//
// All-or-none: every target method is checked BEFORE anything is patched (Prepare), and one that does not have the
// expected reads switches the whole feature off with one warning. A game that renames a member never gets half a rule.
//
// Not covered, said: the stealth-activity warning to a territory's owner is decided for ONE foreign hidden army (the
// game picks the one with the least stealth before it looks at detection), so with a submarine and a spy both there
// and only a scout watching, the owner gets no warning although the spy is being found; the AI still plans its
// ships' retreats by the regular value; the breakdown lines inside the stealth tooltip still quote the regular value
// (the totals beside them are right); a battle's own tile detection (DetectionRange)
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
        /// unit can be worn down by the naval value, and EVERY target method was rewritten.
        /// </summary>
        public static volatile bool Live;
        /// <summary>What the rewritten methods call in front of each read (a call, so no member of this class is looked up by name).</summary>
        public static bool IsLive() => Live;

        static volatile R.Config config;      // read once per process, replaced whole, never mutated
        static volatile Bind bind;            // resolved on the main thread before anything is patched; read-only afterwards
        static volatile bool wanted;          // the file asks for the feature; Live follows once every method is rewritten
        static volatile bool failed;          // a rewrite failed, now or on a later re-patch: the feature is off for this launch
        static bool hookedSaid;
        // Harmony runs a transpiler again whenever ANYTHING patches its method again (HAF's own table hook does, on
        // the turn pass), so runs cannot be counted: the methods themselves are remembered.
        [Locked("the transpiler runs wherever a later patch is applied from")]
        [ProcessLived("the target methods whose rewrite has run without a failure")]
        static readonly HashSet<MethodBase> rewrittenMethods = new HashSet<MethodBase>();

        sealed class Facts { public string Name = ""; public R.UnitClass Class; public R.Kind RevealedBy; }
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
        [ProcessLived("district definition -> its name; as unitFacts")]
        static readonly ConcurrentDictionary<object, string> districtNames = new ConcurrentDictionary<object, string>(ByReference.Instance);

        // [0] = empires, [1] = territories, then own[t * E + e], then against[t * E + e], then the HIDDEN ARMIES the naval
        // value has a say in, three numbers each: the two halves of the army's id, and its kind. Replaced whole by the
        // simulation thread, read by the main thread; a new session zeroes the old one (no empires = no values).
        [SessionScoped]
        static volatile int[] table;
        static int publishedFrame = -1;       // simulation thread only: the simulation frame the table was made for
        static volatile bool censusDone;

        // ---- the game's members, resolved once on the main thread; a missing one throws with its name ----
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
                                                 CarrierReference, ArmyEntity, EmpireArmies, Id;
            public readonly Func<object, int> StealthLeft;
            public readonly List UnitList, ArmyList, DistrictList;
            public readonly Func<object, int> TerritoryIndex;
            public readonly MethodInfo Dirtyfy;
            public readonly Func<object, int, object> Embassy;
            public readonly ulong Protect;
            public readonly FieldInfo Ancillary, AllTerritories, MajorEmpires;
            public readonly MethodInfo GetDatabase;
            public readonly Type Constructible, UnitDefinitionType, DistrictDefinitionType;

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
                UnitDefinition = ReadValue(unit, "UnitDefinition");
                UnitDetection = ReadNumber(unit, "StealthDetection.FixedPointRawValue");
                UnitSpawnType = ReadValue(UnitDefinitionType, "SpawnType");
                UnitName = ReadValue(UnitDefinitionType, "Name");
                DistrictDefinition = ReadValue(district, "DistrictDefinition");
                DistrictStatus = ReadValue(district, "DistrictStatus");
                DistrictDetection = ReadNumber(district, "StealthDetection.FixedPointRawValue");
                DistrictName = ReadValue(DistrictDefinitionType, "Name");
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
                // The hidden army each read belongs to, by declared type and in the method's own order. A method
                // that takes the army as a parameter has one read; the three turn passes walk armies, then squadrons.
                Subjects = new[]
                {
                    new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection }, new[] { UnitCollection },
                    new[] { army, squadron }, new[] { army }, new[] { army, squadron }, new[] { army },
                };
            }
            public readonly Type[][] Subjects;

            static Type Need(Type t, string name) => t ?? throw new InvalidOperationException("the game type " + name + " was not found");
            // names of their own: the binding gate follows a helper by NAME
            static FieldInfo NavalField(Type t, string name) =>
                AccessTools.Field(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name} not found");
            static MethodInfo NavalMethod(Type t, string name) =>
                AccessTools.Method(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name}() not found");

            /// <summary>
            /// A compiled reader for a member path ("Field" or "StructField.Leaf"). A member that is missing, or a
            /// reader that cannot be built, throws by name now, on the main thread: the feature then stays off and
            /// the game's own rule runs, and nothing is ever read as null on the simulation thread.
            /// </summary>
            static Func<object, int> ReadNumber(Type t, string path) =>
                FastMember.Getter<int>(t, path) ?? throw new InvalidOperationException($"{t.Name}.{path} cannot be read as a number");
            static Func<object, object> ReadValue(Type t, string path) =>
                FastMember.Getter<object>(t, path) ?? throw new InvalidOperationException($"{t.Name}.{path} cannot be read");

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
                if (!cfg.AnyNavalTarget)
                {
                    Plugin.Log.LogInfo($"[NavalStealth] {R.FileName}: every unit is revealed by the regular detection, so the game's own rule runs.");
                    return;
                }
                config = cfg;
                wanted = true;
                Plugin.Log.LogInfo($"[NavalStealth] {R.FileName}: revealed by - land {Word(cfg.RevealedBy[0])}, sea {Word(cfg.RevealedBy[1])}, air {Word(cfg.RevealedBy[2])}" +
                                   $", {cfg.UnitRevealedBy.Count} unit line(s); naval detection given - {cfg.UnitFixed.Count} unit and {cfg.DistrictFixed.Count} district value(s), " +
                                   $"the rest a share of the regular detection. Changes the simulation: in multiplayer every player needs the same file.");
                if (!cfg.AnyNavalGiver)
                    Plugin.Log.LogWarning($"[NavalStealth] {R.FileName}: nothing gives naval detection (every share is 0 and no unit or district has a value), so a unit found by the naval value alone is never found.");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[NavalStealth] {R.FileName} could not be read: " + ex); }
        }
        static string Word(R.Kind k) => k == R.Kind.Regular ? "regular" : k == R.Kind.Naval ? "naval" : "both";

        internal static MethodBase[] Targets => bind?.Targets ?? new MethodBase[0];
        internal static bool Bound => bind != null;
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
            try { return RewriteOne(instructions, original, generator); }
            catch (Exception ex)
            {
                // also on a LATER re-patch by anyone (another plugin's transpiler in front of ours): one method that
                // is not rewritten means the others must not act either. Every read branches on IsLive, so off is whole.
                SwitchOff($"{original?.Name} could not be rewritten: {ex.Message}");
                throw;
            }
        }

        static void SwitchOff(string why)
        {
            failed = true;
            Live = false;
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
            if (b == null || failed) return;
            lock (rewrittenMethods)
                foreach (var m in b.Targets) if (!rewrittenMethods.Contains(m)) return;
            if (!hookedSaid)
            {
                hookedSaid = true;
                Plugin.Log.LogInfo($"[NavalStealth] hooked {b.Subjects.Sum(x => x.Length)} detection reads in {b.Targets.Length} methods of the stealth rule (inert without {R.FileName})");
            }
            if (wanted) Live = true;
        }

        static IEnumerable<CodeInstruction> RewriteOne(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var b = bind ?? throw new InvalidOperationException("naval stealth detection is not bound");
            int which = Array.IndexOf(b.Targets, original);
            if (which < 0) throw new InvalidOperationException(original.Name + " is not a naval stealth target");
            var code = instructions.ToList();
            var sites = FindSites(code, original, b, b.Subjects[which]);
            var live = ((Func<bool>)IsLive).Method;
            var against = ((Func<object, object, int>)RawAgainst).Method;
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
        /// <paramref name="best"/> is the hostile empire's record the game picked by the REGULAR value; the naval
        /// value is found over the same hostile empires, which may be led by another one.
        /// </summary>
        public static int RawAgainst(object best, object collection)
        {
            var b = bind;
            int regular = b.Regular(best);
            try
            {
                var cfg = config;
                if (cfg == null || collection == null) return regular;
                var kind = KindOf(b, cfg, collection);
                if (kind == R.Kind.Regular) return regular;
                object observer = b.EmpireEntity(b.EmpireReference(collection));
                if (observer == null || !b.MajorEmpire.IsInstanceOfType(observer)) return regular;
                object territory = b.TerritoryEntity(b.TerritoryReference(best));
                if (territory == null) return regular;
                return R.Against(kind, regular, BestAgainst(b, cfg, observer, territory));
            }
            catch (Exception ex)
            {
                Plugin.LogOnceWarning("navalstealth:rule:" + ex.GetType().Name, "[NavalStealth] the naval rule failed - the regular detection is used for this read (first occurrence): " + ex);
                return regular;
            }
        }

        static Facts FactsOf(Bind b, R.Config cfg, object definition)
        {
            if (definition == null) return null;
            if (unitFacts.TryGetValue(definition, out var known)) return known;
            var f = new Facts { Name = b.UnitName(definition)?.ToString() ?? "" };
            f.Class = R.ClassOf(Convert.ToInt32(b.UnitSpawnType(definition)));
            f.RevealedBy = R.RevealedBy(cfg, f.Name, f.Class);
            return unitFacts.GetOrAdd(definition, f);
        }

        /// <summary>
        /// The kind of a whole army or squadron: the one its units share, or Both when they differ. A squadron ABOARD A
        /// SHIP has its ship's kind, whatever its own units are: the game strips a carrier of its stealth the moment the
        /// squadron on board is found, so missiles found by the regular value would give away the submarine that
        /// carries them to a land scout. Off the ship (on an airfield) it is an air unit again.
        /// </summary>
        static R.Kind KindOf(Bind b, R.Config cfg, object collection)
        {
            if (b.Squadron.IsInstanceOfType(collection))
            {
                object aboard = b.CarrierReference(collection);
                collection = (aboard == null ? null : b.ArmyEntity(aboard)) ?? collection;
            }
            object units = b.Units(collection);
            int n = units == null ? 0 : b.UnitList.Count(units);
            R.Kind? kind = null;
            for (int i = 0; i < n; i++)
            {
                object unit = b.UnitList.Item(units, i);
                var f = unit == null ? null : FactsOf(b, cfg, b.UnitDefinition(unit));
                if (f == null) continue;
                kind = R.Merge(kind, f.RevealedBy);
                if (kind == R.Kind.Both) break;
            }
            return kind ?? R.Kind.Regular;
        }

        static int UnitGives(Bind b, R.Config cfg, object unit)
        {
            var f = unit == null ? null : FactsOf(b, cfg, b.UnitDefinition(unit));
            return f == null ? 0 : R.UnitGives(cfg, f.Name, f.Class, b.UnitDetection(unit));
        }

        /// <summary>One empire's naval detection in one territory, from who stands there right now.</summary>
        static int NavalOf(Bind b, R.Config cfg, object empireTerritory)
        {
            if (empireTerritory == null) return 0;
            int army = 0, squadron = 0, district = 0;
            object armies = b.Armies(empireTerritory);
            for (int i = 0, n = armies == null ? 0 : b.ArmyList.Count(armies); i < n; i++)
            {
                object a = b.ArmyList.Item(armies, i);
                object units = a == null ? null : b.Units(a);
                for (int u = 0, m = units == null ? 0 : b.UnitList.Count(units); u < m; u++)
                    army = Math.Max(army, UnitGives(b, cfg, b.UnitList.Item(units, u)));
            }
            object squadrons = b.Squadrons(empireTerritory);   // the units on patrol over the territory
            for (int i = 0, n = squadrons == null ? 0 : b.UnitList.Count(squadrons); i < n; i++)
                squadron = Math.Max(squadron, UnitGives(b, cfg, b.UnitList.Item(squadrons, i)));
            object districts = b.Districts(empireTerritory);
            for (int i = 0, n = districts == null ? 0 : b.DistrictList.Count(districts); i < n; i++)
            {
                object d = b.DistrictList.Item(districts, i);
                // the game counts a district's detection only while its status is None (not inactive, not damaged)
                if (d == null || Convert.ToInt32(b.DistrictStatus(d)) != 0) continue;
                object definition = b.DistrictDefinition(d);
                string name = definition == null ? null : districtNames.GetOrAdd(definition, x => b.DistrictName(x)?.ToString() ?? "");
                district = Math.Max(district, R.DistrictGives(cfg, name, b.DistrictDetection(d)));
            }
            return army + squadron + district == 0 ? 0 : R.Territory(army, squadron, district, b.Factor(empireTerritory));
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
        /// The best hostile naval value against the observer in one territory. The records are taken from the very
        /// array the game's GetBestStealthDetection reads, [territory x empires + empire], and walked like it.
        /// </summary>
        static int BestAgainst(Bind b, R.Config cfg, object observer, object territory)
        {
            object ancillary = b.Ancillary.GetValue(null);
            var all = ancillary == null ? null : b.AllTerritories.GetValue(ancillary) as object[];
            int empires = (b.MajorEmpires.GetValue(null) as object[])?.Length ?? 0;
            int first = b.TerritoryIndex(territory) * empires;
            if (all == null || empires == 0 || first < 0 || first + empires > all.Length) return 0;
            int observerIndex = b.EmpireIndex(observer), best = 0;
            for (int i = 0; i < empires; i++)
                if (CanDetect(b, observer, observerIndex, i)) best = Math.Max(best, NavalOf(b, cfg, all[first + i]));
            return best;
        }

        // ---- the table, simulation thread ----

        /// <summary>
        /// Every empire's naval detection in every territory, the best hostile one against every empire, and the hidden
        /// armies the naval value has a say in, for the main thread. Once per simulation frame: within one frame nothing
        /// in the simulation has changed. A table
        /// that a new session zeroed is made again whatever the frame is.
        /// </summary>
        internal static void Publish(int frame)
        {
            if (!Live) return;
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
                var hidden = HiddenArmies(b, cfg, majors);
                int cells = 2 + 2 * t * e;
                var data = new int[cells + hidden.Count];
                hidden.CopyTo(data, cells);
                data[0] = e; data[1] = t;
                var can = new bool[e * e];   // [observer * e + detector], once: the diplomacy does not change inside one publish
                for (int o = 0; o < e; o++)
                    for (int i = 0; i < e; i++)
                        can[o * e + i] = majors[o] != null && CanDetect(b, majors[o], o, i);
                for (int ti = 0; ti < t; ti++)
                {
                    int own = 2 + ti * e, against = own + t * e;
                    bool any = false;
                    for (int i = 0; i < e; i++) any |= (data[own + i] = NavalOf(b, cfg, all[ti * e + i])) != 0;
                    if (!any) continue;
                    for (int o = 0; o < e; o++)
                    {
                        int best = 0;
                        for (int i = 0; i < e; i++)
                            if (can[o * e + i] && data[own + i] > best) best = data[own + i];
                        data[against + o] = best;
                    }
                }
                var before = table;
                table = data;
                // The screen redraws its pins only when the game's own stealth data moved, and that follows the
                // REGULAR value: a destroyer joining a scout changes the naval value alone. Say it the game's way,
                // before the game asks (the hook runs in front of its copy).
                if (!Same(before, data)) b.Dirtyfy.Invoke(ancillary, null);
            }
            catch (Exception ex)
            {
                table = null;   // never the last session's numbers against this one's map
                Plugin.LogOnceWarning("navalstealth:table:" + ex.GetType().Name, "[NavalStealth] the naval values for the Intelligence screen could not be computed (first occurrence): " + ex);
            }
        }

        /// <summary>
        /// Every hidden army that is not simply found by the regular value: id (high half, low half) and kind. For the
        /// hint under the cursor, which knows its army by id only.
        /// </summary>
        static List<int> HiddenArmies(Bind b, R.Config cfg, object[] majors)
        {
            var found = new List<int>();
            foreach (object empire in majors)
            {
                object armies = empire == null ? null : b.EmpireArmies(empire);
                for (int i = 0, n = armies == null ? 0 : b.ArmyList.Count(armies); i < n; i++)
                {
                    object army = b.ArmyList.Item(armies, i);
                    if (army == null || b.StealthLeft(army) <= 0) continue;
                    var kind = KindOf(b, cfg, army);
                    if (kind == R.Kind.Regular) continue;
                    ulong id = Convert.ToUInt64(b.Id(army));
                    found.Add(unchecked((int)(id >> 32))); found.Add(unchecked((int)id)); found.Add((int)kind);
                }
            }
            return found;
        }

        static bool Same(int[] a, int[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>
        /// Names in the file that are no unit or district of this game: said once per launch, they have no effect.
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
                foreach (object definition in database)
                {
                    if (definition == null) continue;
                    if (b.UnitDefinitionType.IsInstanceOfType(definition)) units.Add(b.UnitName(definition)?.ToString() ?? "");
                    else if (b.DistrictDefinitionType.IsInstanceOfType(definition)) districts.Add(b.DistrictName(definition)?.ToString() ?? "");
                }
                if (units.Count == 0 || districts.Count == 0) return;   // not loaded, or not the database expected: say nothing rather than call every name wrong
                censusDone = true;
                var unknownUnits = cfg.UnitRevealedBy.Keys.Concat(cfg.UnitFixed.Keys).Where(n => !units.Contains(n)).Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
                var unknownDistricts = cfg.DistrictFixed.Keys.Where(n => !districts.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToArray();
                if (unknownUnits.Length > 0) Plugin.Log.LogWarning($"[NavalStealth] {unknownUnits.Length} unit name(s) in {R.FileName} are not units of this game (no effect): {string.Join(", ", unknownUnits)}");
                if (unknownDistricts.Length > 0) Plugin.Log.LogWarning($"[NavalStealth] {unknownDistricts.Length} district name(s) in {R.FileName} are not districts of this game (no effect): {string.Join(", ", unknownDistricts)}");
            }
            catch (Exception ex) { censusDone = true; Plugin.Log.LogWarning("[NavalStealth] the names in " + R.FileName + " could not be checked against the game: " + ex.Message); }
        }

        // ---- the table's readers, any thread ----

        static int Cell(int territory, int empire, bool against)
        {
            var d = table;
            return Holds(d, territory, empire) ? d[2 + (against ? d[1] * d[0] : 0) + territory * d[0] + empire] : 0;
        }
        static bool Holds(int[] d, int territory, int empire)
        {
            if (d == null || d.Length < 2) return false;
            int e = d[0], t = d[1];
            return e > 0 && t > 0 && empire >= 0 && empire < e && territory >= 0 && territory < t && d.Length >= 2 + 2 * t * e;
        }
        /// <summary>True when the table has this territory for this empire: a 0 read from it is then a real 0.</summary>
        internal static bool Knows(int territory, int empire) => Holds(table, territory, empire);
        /// <summary>What the popup says about the second number, from the settings in force.</summary>
        internal static string Explanation() { var cfg = config; return cfg == null ? "" : R.Explain(cfg); }
        /// <summary>This empire's own naval detection in the territory, raw. 0 = none, or not known yet.</summary>
        internal static int Own(int territory, int empire) => Cell(territory, empire, false);
        /// <summary>The best hostile naval detection against this empire in the territory, raw.</summary>
        internal static int Against(int territory, int empire) => Cell(territory, empire, true);
        /// <summary>Which value finds this hidden army. An army that is not in the table is found by the regular one.</summary>
        static R.Kind KindOfHidden(int[] d, ulong id)
        {
            if (d == null || d.Length < 2) return R.Kind.Regular;
            int high = unchecked((int)(id >> 32)), low = unchecked((int)id);
            for (int i = 2 + 2 * d[0] * d[1]; i + 2 < d.Length; i += 3)
                if (d[i] == high && d[i + 1] == low) return (R.Kind)d[i + 2];
            return R.Kind.Regular;
        }
        /// <summary>The detection that would wear this hidden army down in that territory, raw: what the hint under the cursor counts with.</summary>
        internal static int AgainstArmy(int regularRaw, int territory, int empire, ulong army)
        {
            var kind = KindOfHidden(table, army);
            return kind == R.Kind.Regular ? regularRaw : R.Against(kind, regularRaw, Against(territory, empire));
        }

        // ---- test seams ----
        internal static void UseForTests(R.Config cfg) { config = cfg; wanted = cfg != null; if (cfg == null) Live = false; unitFacts.Clear(); districtNames.Clear(); table = null; publishedFrame = -1; }
    }

    [HarmonyPatch] internal static class Hk_NavalStealthRule
    {
        static bool Prepare() => NavalStealth.Prepare();
        static IEnumerable<MethodBase> TargetMethods() => NavalStealth.Targets;
        // Harmony calls this after each method and once when it is through with the class; the exception is null on success
        static void Cleanup(Exception exception) => NavalStealth.Settle(exception);

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            return NavalStealth.Rewrite(instructions, original, generator);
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
            Plugin.Log.LogWarning("[NavalStealth] NOT found: Snapshots.Synchronize, StealthCursorSnapshot.Synchronize or .Enabled, or Sandbox.Frame - the Intelligence screen shows no naval values (the rule itself is not affected)");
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
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:sync:" + ex.GetType().Name, "[NavalStealth] the naval values for the Intelligence screen could not be computed (first occurrence): " + ex); }
        }
    }

    // The Intelligence screen: three widgets show a territory's detection, and each gets the naval value behind the
    // game's own text. Presentation only, MAIN thread. The game writes each label afresh on every refresh, so the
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
            static FieldInfo ScreenField(Type t, string name) =>
                (t == null ? null : AccessTools.Field(t, name)) ?? throw new InvalidOperationException($"{t?.Name ?? "a screen type"}.{name} not found");
            static PropertyInfo ScreenProperty(Type t, string name) =>
                (t == null ? null : AccessTools.Property(t, name)) ?? throw new InvalidOperationException($"{t?.Name ?? "a screen type"}.{name} not found");
        }

        [MainThread("the Intelligence screen's refresh")] [ProcessLived("the screen's members, resolved once")]
        static UiBind ui;

        /// <summary>Main thread, at hook time. False = the screen shows no naval values (said once).</summary>
        internal static bool Prepare()
        {
            if (ui != null) return true;
            if (!NavalStealth.Bound) return false;
            try { ui = new UiBind(); return true; }
            catch (Exception ex)
            {
                if (Plugin.Once("navalstealth:screen"))
                    Plugin.Log.LogWarning("[NavalStealth] the Intelligence screen and the move hint show no naval values - the rule itself is not affected: " + ex.Message);
                return false;
            }
        }

        static string PinFormat => Plugin.NavalStealthPinText != null ? Plugin.NavalStealthPinText.Value : R.DefaultPinText;
        static string LabelFormat => Plugin.NavalStealthLabelText != null ? Plugin.NavalStealthLabelText.Value : R.DefaultLabelText;

        static void Append(object label, string format, int navalRaw, bool zeroToo)
        {
            if (label == null) return;
            string text = ui.Text.GetValue(label, null) as string;
            string with = R.PinText(format, text, navalRaw, zeroToo);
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
            Append(ui.PinLabel.GetValue(pin), PinFormat, against ? NavalStealth.Against(territory, local) : NavalStealth.Own(territory, local), false);
        }

        /// <summary>The pin's popup: both values, for the territory and the empire it asked about, and what they are.</summary>
        internal static void AfterDetails(object brick)
        {
            string format = LabelFormat;
            if (!ReferenceEquals(brick, askedBy) || !NavalStealth.Knows(askedTerritory, askedEmpire) || string.IsNullOrWhiteSpace(format)) return;
            Append(ui.HostileLabel.GetValue(brick), format, NavalStealth.Against(askedTerritory, askedEmpire), true);
            Append(ui.MyLabel.GetValue(brick), format, NavalStealth.Own(askedTerritory, askedEmpire), true);
            object about = ui.AboutLabel.GetValue(brick);
            if (about != null) ui.Text.SetValue(about, ui.Text.GetValue(about, null) + "\n" + NavalStealth.Explanation(), null);
        }

        /// <summary>The selected territory's line in the forces list: your own detection there.</summary>
        internal static void AfterSelected(object panel, object data)
        {
            if (data == null) return;
            int territory = (int)ui.Selected.GetValue(data), local = (int)ui.Local.GetValue(data);
            if (NavalStealth.Knows(territory, local)) Append(ui.SelectedLabel.GetValue(panel), LabelFormat, NavalStealth.Own(territory, local), true);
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
                Plugin.Log.LogWarning("[NavalStealth] the hint under the cursor for a hidden army's move quotes the regular detection for ships too - the rule itself is not affected: " + ex.Message);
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

        /// <summary>The hint's detection for the selected army: the game's own number unless the naval value has a say in it.</summary>
        public static int Value(int regularRaw, int territory, object cursor)
        {
            if (!NavalStealth.Live || cursor == null) return regularRaw;
            try { return NavalStealth.AgainstArmy(regularRaw, territory, NavalStealthScreen.LocalEmpire(), Convert.ToUInt64(cursorArmy(cursor))); }
            catch (Exception ex)
            {
                Plugin.LogOnceWarning("navalstealth:hint:" + ex.GetType().Name, "[NavalStealth] the move hint's naval value failed - the regular detection is shown (first occurrence): " + ex);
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
            if (pin == null) Plugin.Log.LogWarning("[NavalStealth] NOT found: TerritoryStealthDetectionPin_Core.RefreshToggle - the Intelligence screen's pins show no naval values (the rule itself is not affected)");
            return pin != null;
        }
        static MethodBase TargetMethod() => pin;

        // Runs for every visible pin on every refresh of the Intelligence screen: while the feature is not live it returns at once.
        static void Postfix(object __instance)
        {
            if (!NavalStealth.Live) return;
            try { NavalStealthScreen.AfterPin(__instance); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:pin:" + ex.GetType().Name, "[NavalStealth] showing the naval value on a pin failed - the game's own text stands (first occurrence): " + ex); }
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
            if (ask == null) Plugin.Log.LogWarning("[NavalStealth] NOT found: the request of the detection popup - it shows no naval values (the rule itself is not affected)");
            return ask != null;
        }
        static MethodBase TargetMethod() => ask;

        // __3 is the popup's request, just filled in
        static void Postfix(object __instance, object __3)
        {
            if (!NavalStealth.Live) return;
            try { NavalStealthScreen.Asked(__instance, __3); }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:ask:" + ex.GetType().Name, "[NavalStealth] the detection popup's territory could not be read - it shows no naval values (first occurrence): " + ex); }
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
            Plugin.Log.LogWarning("[NavalStealth] NOT found: the refresh of the detection tooltip or of the selected territory's line - they show no naval values (the rule itself is not affected)");
            return false;
        }
        static IEnumerable<MethodBase> TargetMethods() => new[] { details, selected };

        // __0 is the popup's request (already cleared by the game, see Asked), or the screen's data: a class instance either way
        static void Postfix(object __instance, object __0)
        {
            if (!NavalStealth.Live) return;
            try
            {
                if (details.DeclaringType.IsInstanceOfType(__instance)) NavalStealthScreen.AfterDetails(__instance);
                else NavalStealthScreen.AfterSelected(__instance, __0);
            }
            catch (Exception ex) { Plugin.LogOnceWarning("navalstealth:labels:" + ex.GetType().Name, "[NavalStealth] showing the naval value failed - the game's own text stands (first occurrence): " + ex); }
        }
    }
}
