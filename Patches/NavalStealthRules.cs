// NavalStealthRules.cs — the PURE rules of the added detection values: naval, air and security (2026-12-29, the last two 2026-12-30).
//
// No game type, no Unity type, no reflection: the tests drive every rule here directly, and the patch
// (NavalStealthPatch.cs) is only the glue that reads the game's state into these calls and carries the answer out.
//
// The game's own rule (StealthAncillary, decompiled 2026-12-29): every territory has ONE detection value per empire,
// (best army + best squadron + best district) x the empire's bonus factor, and a hidden army or squadron loses that
// many stealth points a turn to the highest HOSTILE value in its territory, whatever kind of unit it is. A destroyer
// and a spy catcher wear a submarine down alike.
//
// With haf_naval_stealth.json in BepInEx/config there are up to four values: the game's own (called "land"), "naval",
// "air" and "security" (police and secret services, for spies and the like; nothing gives it and nothing is found by it
// unless the file says so, and then no screen speaks of it). The file says:
//   * who GIVES each of the added ones - per class (land / sea / air units, districts) a share of the regular
//     detection the thing already has; per unit or district NAME a fixed value that replaces the share; and per
//     infrastructure NAME a fixed value, which every territory of the city that built it gets on top;
//   * which value WEARS a hidden unit DOWN - per class, and per unit name: one of them, or a list of them (the
//     highest counts);
//   * whether the NUMBER of units counts ("unitQuantity", 2026-12-30), in all the values: the game takes the best unit
//     alone; with a factor r (one for all values, or one for each) it is s1 + s2 r + s3 r^2 + ..., the strongest first, over the units of an empire's armies in
//     the territory and again over its aircraft on patrol there. Districts keep the game's rule. 0 = the best alone;
//   * how HARD a hidden unit is to find ("stealthThreshold", 2026-12-31) - per class, and per unit name: that much is
//     taken off every single detector (unit, district, infrastructure) before anything is added up or multiplied, and
//     one with nothing left does not count. So a crowd of outdated ships finds no more than one of them. 0 = as before.
//   * whether a detector is RELIABLE ("criticalDetection", 2026-12-31) - each unit, aircraft on patrol and district
//     then rolls: it detects nothing, as always, or double. What it rolls multiplies what the threshold left of it.
//     Rolled where stealth is TAKEN (once a turn, and by an air strike) and nowhere else: every number on a screen
//     is the one without the dice. Infrastructure does not roll. Both chances 0 = as before.
// Without the file every rule here is unused and the game is vanilla.
//
// Every number is the game's fixed point: an int holding thousandths (2000 = 2). The arithmetic is the game's own
// (FixedPoint.operator*: a long product divided by 1000, truncated), so two players with the same file compute the
// same value to the bit.

using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace HumankindAssetFramework
{
    internal static class NavalStealthRules
    {
        internal const string FileName = "haf_naval_stealth.json";
        internal const int One = 1000;

        /// <summary>The three classes of the file. The game's UnitSpawnType has four: a missile counts as air.</summary>
        internal enum UnitClass { Land = 0, Sea = 1, Air = 2 }

        /// <summary>Which detection wears a hidden unit down. Land is the game's own value. More than one = whichever is
        /// the highest in that territory.</summary>
        [Flags] internal enum Kind { Land = 1, Naval = 2, Air = 4, Security = 8 }

        /// <summary>The values HAF adds, as indexes: naval 0, air 1, security 2 (police and secret services: spies and the like).</summary>
        internal const int NavalValue = 0, AirValue = 1, SecurityValue = 2, Added = 3;
        /// <summary>The land value's index in the screen's table, behind the added ones: there only while the number of units counts.</summary>
        internal const int LandValue = Added, Published = Added + 1;
        internal static Kind KindOf(int value) => (Kind)((int)Kind.Naval << value);

        const string LandColour = "<c=D08F70>", NavalColour = "<c=6EC6FF>", AirColour = "<c=F2C14E>", SecurityColour = "<c=C9A0FF>", ColourEnd = "</c>";   // the game's own text markup

        /// <summary>The look of the Intelligence screen's round pin when a territory has naval or air detection: {0} = the
        /// game's own text, {1} = the naval value, {2} = the air value. Two lines: the pin is a circle 64 wide, and a text
        /// that does not fit in it is cut by the game and closed with a dot.</summary>
        internal const string DefaultPinText = LandColour + "{0}" + ColourEnd + "\n" + NavalColour + "{1}" + ColourEnd + "  " + AirColour + "{2}" + ColourEnd;

        /// <summary>The pin's text of an earlier build, with the regular value in the game's white. As EarlierLabelText: a config
        /// file that still holds it means the default of today.</summary>
        internal const string EarlierPinText = "{0}\n" + NavalColour + "{1}" + ColourEnd + "  " + AirColour + "{2}" + ColourEnd;

        /// <summary>The same for the pin's popup and the selected territory's line, which have the room for words. "Land" is the
        /// regular value's name there: what else it finds is in the popup's sentence (Explain).</summary>
        internal const string DefaultLabelText = LandColour + "Land {0}" + ColourEnd + " " + NavalColour + "Naval {1}" + ColourEnd + " " + AirColour + "Air {2}" + ColourEnd;

        /// <summary>The label text of an earlier build, "Land" without a colour. A config file keeps the default it was made with,
        /// so this one, left as it was, means the default of today. Written with single spaces: both were made with two between
        /// the values, and are compared without looking at that.</summary>
        internal const string EarlierLabelText = "Land {0} " + NavalColour + "Naval {1}" + ColourEnd + " " + AirColour + "Air {2}" + ColourEnd;
        static string SingleSpaced(string s)
        {
            s = s.Trim();
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0) s = s.Replace("  ", " ");
            return s;
        }

        /// <summary>The two texts while the file uses security detection: {3} = the security value. The pin has no room for three
        /// numbers in a row, so it is two by two there: land and security above, naval and air below.</summary>
        internal const string SecurityPinText = LandColour + "{0}" + ColourEnd + "  " + SecurityColour + "{3}" + ColourEnd + "\n" + NavalColour + "{1}" + ColourEnd + "  " + AirColour + "{2}" + ColourEnd;
        internal const string SecurityLabelText = DefaultLabelText + " " + SecurityColour + "Security {3}" + ColourEnd;

        /// <summary>The format to use: a person's own text as it is, with the security value behind it when it has no {3}. The
        /// default (also as an older config file holds it) becomes the text for four values.</summary>
        internal static string FormatFor(string written, bool label, bool security)
        {
            written = written ?? "";
            if (label && (SingleSpaced(written) == EarlierLabelText || SingleSpaced(written) == DefaultLabelText)) written = DefaultLabelText;
            if (!label && written.Trim() == EarlierPinText) written = DefaultPinText;
            if (!security || written.Trim().Length == 0 || written.IndexOf("{3}", StringComparison.Ordinal) >= 0) return written;
            if (written.Trim() == (label ? DefaultLabelText : DefaultPinText)) return label ? SecurityLabelText : SecurityPinText;
            return written + (label ? " " : "  ") + SecurityColour + "{3}" + ColourEnd;
        }

        /// <summary>The game's number without the detection sign it writes behind it on a pin ("5 [StealthDetection]"):
        /// between four numbers there is no room for it. A text that has nothing else stays whole.</summary>
        internal static string WithoutSign(string gameText)
        {
            int at = gameText.EndsWith("]", StringComparison.Ordinal) ? gameText.LastIndexOf('[') : -1;
            string number = at < 0 ? "" : gameText.Substring(0, at).TrimEnd();
            return number.Length == 0 ? gameText : number;
        }

        /// <summary>Who gives one of the added values.</summary>
        internal sealed class Giver
        {
            public readonly int[] Share = new int[3];      // by UnitClass: thousandths of the unit's regular detection
            public int DistrictShare;                      // the same for a district
            public readonly Dictionary<string, int> UnitFixed = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> DistrictFixed = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> InfrastructureFixed = new Dictionary<string, int>(StringComparer.Ordinal);   // no share: infrastructure has no regular detection of its own
            public Giver() { }
            public Giver(UnitClass givesByDefault) { Share[(int)givesByDefault] = One; }

            /// <summary>True when something in the file can give this value at all.</summary>
            public bool Any
            {
                get
                {
                    if (DistrictShare > 0) return true;
                    foreach (int s in Share) if (s > 0) return true;
                    return AnyAboveZero(UnitFixed) || AnyAboveZero(DistrictFixed) || AnyAboveZero(InfrastructureFixed);
                }
            }
        }

        internal sealed class Config
        {
            // ---- which value wears a hidden unit down ----
            public readonly Kind[] RevealedBy = { Kind.Land, Kind.Naval, Kind.Air };   // by UnitClass
            public readonly Dictionary<string, Kind> UnitRevealedBy = new Dictionary<string, Kind>(StringComparer.Ordinal);
            // ---- who gives the added values ----
            public readonly Giver[] Givers = { new Giver(UnitClass.Sea), new Giver(UnitClass.Air), new Giver() };   // by NavalValue, AirValue, SecurityValue; security is given by nothing but what the file names
            public Giver Naval => Givers[NavalValue];
            public Giver Air => Givers[AirValue];
            public Giver Security => Givers[SecurityValue];
            /// <summary>False when the file neither gives security detection nor has a unit found by it: no screen speaks of it then.</summary>
            public bool UsesSecurity
            {
                get
                {
                    if (Security.Any) return true;
                    foreach (var k in RevealedBy) if ((k & Kind.Security) != 0) return true;
                    foreach (var k in UnitRevealedBy.Values) if ((k & Kind.Security) != 0) return true;
                    return false;
                }
            }
            /// <summary>False when no infrastructure gives anything: no city has to be looked at.</summary>
            public bool AnyInfrastructure => Naval.InfrastructureFixed.Count > 0 || Air.InfrastructureFixed.Count > 0 || Security.InfrastructureFixed.Count > 0;

            // ---- does the number of units count ----
            /// <summary>What every further unit counts for, of the one before it, for each value (NavalValue, AirValue,
            /// SecurityValue, LandValue): thousandths, 0 to 1000. 0 = the best alone, the game's rule.</summary>
            public readonly int[] QuantityFactor = new int[Published];
            public bool CountsQuantity { get { for (int v = 0; v < Published; v++) if (QuantityFactor[v] > 0 && (v != SecurityValue || UsesSecurity)) return true; return false; } }
            /// <summary>False = the land value is the game's own, on the screens and in the rule.</summary>
            public bool CountsLandQuantity => QuantityFactor[LandValue] > 0;
            /// <summary>The factor of every value the file uses when they are all the same, else -1.</summary>
            public int OneFactor
            {
                get
                {
                    for (int v = 0; v < Added; v++)
                        if (QuantityFactor[v] != QuantityFactor[LandValue] && (v != SecurityValue || UsesSecurity)) return -1;
                    return QuantityFactor[LandValue];
                }
            }

            // ---- how much of every detector a hidden unit shrugs off ----
            public readonly int[] Threshold = new int[3];   // by UnitClass; thousandths of detection
            public readonly Dictionary<string, int> UnitThreshold = new Dictionary<string, int>(StringComparer.Ordinal);
            public bool AnyThreshold
            {
                get
                {
                    foreach (int t in Threshold) if (t > 0) return true;
                    return AnyAboveZero(UnitThreshold);
                }
            }

            // ---- can a detector fail, or do better than it should ----
            /// <summary>Thousandths: how often a detector fails and how often it succeeds beyond itself, and what its detection
            /// is multiplied by then. Both chances 0 = every detector does what it always does, the game's rule.</summary>
            public int FailureChance, SuccessChance, FailureMultiplier = 0, SuccessMultiplier = 2 * One;
            public bool RollsDice => FailureChance > 0 || SuccessChance > 0;

            /// <summary>False when the file changes nothing: every read is then the game's own.</summary>
            public bool Changes => AnyTarget || CountsQuantity || AnyThreshold || RollsDice;

            /// <summary>False when no unit can ever be worn down by an added value.</summary>
            public bool AnyTarget
            {
                get
                {
                    foreach (var k in RevealedBy) if (k != Kind.Land) return true;
                    foreach (var k in UnitRevealedBy.Values) if (k != Kind.Land) return true;
                    return false;
                }
            }

            /// <summary>What finds some unit while nothing in the file gives any of it ("naval", "naval+security", each once): those
            /// units are never found. Worth a warning, since no error would ever show it. Null = none.</summary>
            public string FoundByNothing
            {
                get
                {
                    var given = Kind.Land;
                    for (int v = 0; v < Added; v++) if (Givers[v].Any) given |= KindOf(v);
                    var never = new List<string>();
                    foreach (var k in RevealedBy.Concat(UnitRevealedBy.Values))
                        if ((k & given) == 0 && !never.Contains(Word(k))) never.Add(Word(k));
                    return never.Count == 0 ? null : string.Join(", ", never);
                }
            }

            /// <summary>Hidden units whose threshold no detector can get past, by class and by name in the file. Said only where the file
            /// alone decides it: every value that finds them has fixed numbers and no share. Null = none.</summary>
            public string OutOfReach
            {
                get
                {
                    var names = new List<string>();
                    for (int c = 0; c < Threshold.Length; c++) if (Beyond(RevealedBy[c], Threshold[c])) names.Add(ClassNames[c]);
                    foreach (string unit in UnitThreshold.Keys.Union(UnitRevealedBy.Keys))
                    {
                        int c = ClassByName(unit);
                        if (!UnitRevealedBy.TryGetValue(unit, out var kind)) { if (c < 0) continue; kind = RevealedBy[c]; }
                        if (!UnitThreshold.TryGetValue(unit, out int threshold)) threshold = c < 0 ? 0 : Threshold[c];
                        if (Beyond(kind, threshold)) names.Add(unit);
                    }
                    return names.Count == 0 ? null : string.Join(", ", names);
                }
            }
            bool Beyond(Kind kind, int threshold)
            {
                if (threshold <= 0 || (kind & Kind.Land) != 0) return false;   // what gives land detection is the game's data
                bool given = false;
                for (int v = 0; v < Added; v++)
                {
                    if ((kind & KindOf(v)) == 0) continue;
                    var g = Givers[v];
                    if (g.DistrictShare > 0 || g.Share.Any(s => s > 0)) return false;
                    foreach (int gives in g.UnitFixed.Values.Concat(g.DistrictFixed.Values).Concat(g.InfrastructureFixed.Values))
                        if (gives > threshold) return false;
                    given |= g.Any;
                }
                return given;   // given by nothing at all is FoundByNothing's
            }
        }

        [ProcessLived("the names of the four values in the file: the game's own, then the added ones by index; never written")]
        static readonly string[] ValueKeys = { "land", "naval", "air", "security" };
        const string KindWords = "\"land\", \"naval\", \"air\", \"security\" or a list of them";

        [ProcessLived("the file's three class keys, in UnitClass order; never written")]
        static readonly string[] ClassKeys = { "land", "sea", "air" };

        /// <summary>
        /// The file's settings. A file that cannot be used is NULL plus a <paramref name="problem"/> that names the
        /// setting, never an exception and never a half-read file. One wrong value OR one name that is no setting
        /// switches the whole feature off: a setting in another spelling or letter case ("Sea", "revealdBy") that
        /// was read past would leave its default in force, and the simulation would run by a rule nobody wrote.
        /// A "comment" is allowed in every object. A setting written twice counts as its last (the JSON reader's
        /// rule); numbers are read to three decimals.
        /// </summary>
        internal static Config Parse(string json, out string problem)
        {
            problem = "";
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (Exception ex) { problem = "not a JSON object: " + ex.Message; return null; }
            var cfg = new Config();
            foreach (var p in root.Properties())
            {
                switch (p.Name)
                {
                    case "version": case "comment": break;
                    case "revealedBy":
                        if (!(p.Value is JObject by)) { problem = "\"revealedBy\" is not an object"; return null; }
                        foreach (var q in by.Properties())
                        {
                            int c = Array.IndexOf(ClassKeys, q.Name);
                            if (c >= 0)
                            {
                                if (!TryKind(q.Value, out cfg.RevealedBy[c])) { problem = $"revealedBy.{q.Name}: {Shown(q.Value)} is not " + KindWords; return null; }
                            }
                            else if (q.Name == "units")
                            {
                                if (!(q.Value is JObject units)) { problem = "revealedBy.units is not an object"; return null; }
                                foreach (var u in units.Properties())
                                {
                                    string name = u.Name.Trim();
                                    if (name == "comment") continue;
                                    if (name.Length == 0) { problem = "revealedBy.units has a line with no unit name"; return null; }
                                    if (!TryKind(u.Value, out Kind k)) { problem = $"revealedBy.units.{name}: {Shown(u.Value)} is not " + KindWords; return null; }
                                    cfg.UnitRevealedBy[name] = k;
                                }
                            }
                            else if (q.Name != "comment") { problem = $"revealedBy.{q.Name} is not a setting (the settings are land, sea, air and units, in lower case)"; return null; }
                        }
                        break;
                    case "navalDetection":
                        if (!ReadGiver(p.Name, p.Value, cfg.Naval, out problem)) return null;
                        break;
                    case "airDetection":
                        if (!ReadGiver(p.Name, p.Value, cfg.Air, out problem)) return null;
                        break;
                    case "securityDetection":
                        if (!ReadGiver(p.Name, p.Value, cfg.Security, out problem)) return null;
                        break;
                    case "unitQuantity":
                        if (!(p.Value is JObject quantity)) { problem = "\"unitQuantity\" is not an object"; return null; }
                        foreach (var q in quantity.Properties())
                        {
                            if (q.Name == "comment") continue;
                            if (q.Name != "diminishingFactor") { problem = $"unitQuantity.{q.Name} is not a setting (the setting is diminishingFactor)"; return null; }
                            if (q.Value is JObject each)   // one per value; a value that is not named keeps the game's rule
                            {
                                foreach (var f in each.Properties())
                                {
                                    if (f.Name == "comment") continue;
                                    int k = Array.IndexOf(ValueKeys, f.Name);
                                    if (k < 0) { problem = $"unitQuantity.diminishingFactor.{f.Name} is not a setting (the settings are land, naval, air and security, in lower case)"; return null; }
                                    if (!TryThousandths(f.Value, One, out cfg.QuantityFactor[k == 0 ? LandValue : k - 1])) { problem = $"unitQuantity.diminishingFactor.{f.Name}: {Shown(f.Value)} is not a number from 0 to 1"; return null; }
                                }
                                continue;
                            }
                            if (!TryThousandths(q.Value, One, out int all)) { problem = $"unitQuantity.diminishingFactor: {Shown(q.Value)} is not a number from 0 to 1, or one for each of land, naval, air and security"; return null; }
                            for (int v = 0; v < Published; v++) cfg.QuantityFactor[v] = all;
                        }
                        break;
                    case "stealthThreshold":
                        if (!(p.Value is JObject thresholds)) { problem = "\"stealthThreshold\" is not an object"; return null; }
                        foreach (var q in thresholds.Properties())
                        {
                            int c = Array.IndexOf(ClassKeys, q.Name);
                            if (c >= 0)
                            {
                                if (!TryThousandths(q.Value, MaxFixed, out cfg.Threshold[c])) { problem = $"stealthThreshold.{q.Name}: {Shown(q.Value)} is not a number from 0 to {MaxFixed / One}"; return null; }
                            }
                            else if (q.Name == "units")
                            {
                                if (!(q.Value is JObject units)) { problem = "stealthThreshold.units is not an object"; return null; }
                                foreach (var u in units.Properties())
                                {
                                    string name = u.Name.Trim();
                                    if (name == "comment") continue;
                                    if (name.Length == 0) { problem = "stealthThreshold.units has a line with no unit name"; return null; }
                                    if (!TryThousandths(u.Value, MaxFixed, out int t)) { problem = $"stealthThreshold.units.{name}: {Shown(u.Value)} is not a number from 0 to {MaxFixed / One}"; return null; }
                                    cfg.UnitThreshold[name] = t;
                                }
                            }
                            else if (q.Name != "comment") { problem = $"stealthThreshold.{q.Name} is not a setting (the settings are land, sea, air and units, in lower case)"; return null; }
                        }
                        break;
                    case "criticalDetection":
                        if (!(p.Value is JObject critical)) { problem = "\"criticalDetection\" is not an object"; return null; }
                        foreach (var q in critical.Properties())
                        {
                            if (q.Name == "comment") continue;
                            bool chance = q.Name == "failureChance" || q.Name == "successChance";
                            if (!chance && q.Name != "failureMultiplier" && q.Name != "successMultiplier")
                            { problem = $"criticalDetection.{q.Name} is not a setting (the settings are failureChance, failureMultiplier, successChance and successMultiplier)"; return null; }
                            int highest = chance ? One : MaxShare;
                            if (!TryThousandths(q.Value, highest, out int v)) { problem = $"criticalDetection.{q.Name}: {Shown(q.Value)} is not a number from 0 to {highest / One}"; return null; }
                            switch (q.Name)
                            {
                                case "failureChance": cfg.FailureChance = v; break;
                                case "failureMultiplier": cfg.FailureMultiplier = v; break;
                                case "successChance": cfg.SuccessChance = v; break;
                                default: cfg.SuccessMultiplier = v; break;
                            }
                        }
                        if (cfg.FailureChance + cfg.SuccessChance > One) { problem = "criticalDetection: failureChance and successChance together are more than 1"; return null; }
                        break;
                    default:
                        problem = $"\"{p.Name}\" is not a setting (the settings are revealedBy, navalDetection, airDetection, securityDetection, unitQuantity, stealthThreshold and criticalDetection)";
                        return null;
                }
            }
            return cfg;
        }

        /// <summary>One "navalDetection", "airDetection" or "securityDetection" block into its giver; false plus a problem on the first wrong line.</summary>
        static bool ReadGiver(string key, JToken value, Giver into, out string problem)
        {
            problem = "";
            if (!(value is JObject give)) { problem = $"\"{key}\" is not an object"; return false; }
            foreach (var q in give.Properties())
            {
                if (q.Name == "shareOfRegular")
                {
                    if (!(q.Value is JObject share)) { problem = $"{key}.shareOfRegular is not an object"; return false; }
                    foreach (var s in share.Properties())
                    {
                        if (s.Name == "comment") continue;
                        int c = Array.IndexOf(ClassKeys, s.Name);
                        if (c < 0 && s.Name != "districts") { problem = $"{key}.shareOfRegular.{s.Name} is not a setting (the settings are land, sea, air and districts, in lower case)"; return false; }
                        if (!TryThousandths(s.Value, MaxShare, out int v)) { problem = $"{key}.shareOfRegular.{s.Name}: {Shown(s.Value)} is not a number from 0 to {MaxShare / One}"; return false; }
                        if (c >= 0) into.Share[c] = v; else into.DistrictShare = v;
                    }
                }
                else if (q.Name == "units" || q.Name == "districts" || q.Name == "infrastructure")
                {
                    if (!(q.Value is JObject fixedValues)) { problem = $"{key}.{q.Name} is not an object"; return false; }
                    var values = q.Name == "units" ? into.UnitFixed : q.Name == "districts" ? into.DistrictFixed : into.InfrastructureFixed;
                    foreach (var u in fixedValues.Properties())
                    {
                        string name = u.Name.Trim();
                        if (name == "comment") continue;
                        if (name.Length == 0) { problem = $"{key}.{q.Name} has a line with no name"; return false; }
                        if (!TryThousandths(u.Value, MaxFixed, out int v)) { problem = $"{key}.{q.Name}.{name}: {Shown(u.Value)} is not a number from 0 to {MaxFixed / One}"; return false; }
                        values[name] = v;
                    }
                }
                else if (q.Name != "comment") { problem = $"{key}.{q.Name} is not a setting (the settings are shareOfRegular, units, districts and infrastructure)"; return false; }
            }
            return true;
        }

        internal const int MaxShare = 100 * One;       // a share of 100 = a hundred times the regular value
        internal const int MaxFixed = 10000 * One;     // far above any stealth pool in the game

        static string Shown(JToken t) => t == null ? "nothing" : t.Type == JTokenType.String ? "\"" + (string)t + "\"" : t.ToString(Newtonsoft.Json.Formatting.None);

        // one name, or a list of names: the highest of them
        static bool TryKind(JToken t, out Kind kind)
        {
            kind = 0;
            if (t is JArray list)
            {
                foreach (var one in list)
                {
                    if (one.Type != JTokenType.String || !TryKind(one, out Kind k)) return false;
                    kind |= k;
                }
                return kind != 0;
            }
            if (t == null || t.Type != JTokenType.String) return false;
            int i = Array.IndexOf(ValueKeys, ((string)t ?? "").Trim().ToLowerInvariant());
            if (i < 0) return false;
            kind = (Kind)(1 << i);
            return true;
        }

        /// <summary>The factors for the log: "0.5", or "land 0.5, naval 0.8, air 0" when they differ; security only while the file uses it.</summary>
        internal static string FactorWords(Config cfg)
        {
            if (cfg.OneFactor >= 0) return Number(cfg.OneFactor);
            var each = new List<string>();
            for (int i = 0; i < ValueKeys.Length; i++) if (i - 1 != SecurityValue || cfg.UsesSecurity) each.Add(ValueKeys[i] + " " + Number(cfg.QuantityFactor[i == 0 ? LandValue : i - 1]));
            return string.Join(", ", each);
        }

        /// <summary>The thresholds for the log: "land 0, sea 2, air 0, 3 unit line(s)".</summary>
        internal static string ThresholdWords(Config cfg)
        {
            var each = new List<string>();
            for (int c = 0; c < ClassKeys.Length; c++) each.Add(ClassKeys[c] + " " + Number(cfg.Threshold[c]));
            each.Add(cfg.UnitThreshold.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " unit line(s)");
            return string.Join(", ", each);
        }
        /// <summary>The critical rolls for the log: "failure 0.1 (x0), success 0.1 (x2)".</summary>
        internal static string CriticalWords(Config cfg) =>
            $"failure {Number(cfg.FailureChance)} (x{Number(cfg.FailureMultiplier)}), success {Number(cfg.SuccessChance)} (x{Number(cfg.SuccessMultiplier)})";
        internal static string Number(int thousandths) => (thousandths / (decimal)One).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A kind in the file's own words: "land", "naval+air".</summary>
        internal static string Word(Kind kind)
        {
            var names = new List<string>();
            for (int i = 0; i < ValueKeys.Length; i++) if ((kind & (Kind)(1 << i)) != 0) names.Add(ValueKeys[i]);
            return string.Join("+", names);
        }

        /// <summary>A JSON number as thousandths, exactly (decimal arithmetic: 0.1 is 100, never 99).</summary>
        static bool TryThousandths(JToken t, int max, out int value)
        {
            value = 0;
            if (t == null || (t.Type != JTokenType.Integer && t.Type != JTokenType.Float)) return false;
            decimal d;
            try { d = t.Value<decimal>(); } catch { return false; }
            if (d < 0m || d > max / (decimal)One) return false;
            value = (int)Math.Round(d * One, MidpointRounding.AwayFromZero);
            return true;
        }

        /// <summary>The game's UnitSpawnType as an int: Land 0, Maritime 1, Air 2, Missile 3. Anything else is land.</summary>
        internal static UnitClass ClassOf(int spawnType) =>
            spawnType == 1 ? UnitClass.Sea : spawnType == 2 || spawnType == 3 ? UnitClass.Air : UnitClass.Land;

        /// <summary>The class as the name in the file says it (UnitClass as an int), -1 when it does not. For texts only: the
        /// rule goes by the game's own class of the unit.</summary>
        internal static int ClassByName(string unit) =>
            unit.StartsWith("LandUnit_", StringComparison.Ordinal) ? 0 : unit.StartsWith("NavalUnit_", StringComparison.Ordinal) ? 1 : unit.StartsWith("AirUnit_", StringComparison.Ordinal) ? 2 : -1;

        /// <summary>The game's fixed point product: (a x b) / 1000 in a long, truncated.</summary>
        internal static long Times(int raw, int thousandths) => (long)raw * thousandths / One;

        /// <summary>Which value wears this unit down: its own line in the file, else its class's.</summary>
        internal static Kind RevealedBy(Config cfg, string unitName, UnitClass cls) =>
            unitName != null && cfg.UnitRevealedBy.TryGetValue(unitName, out var k) ? k : cfg.RevealedBy[(int)cls];

        /// <summary>How hard this unit is to find: its own line in the file, else its class's.</summary>
        internal static int ThresholdOf(Config cfg, string unitName, UnitClass cls) =>
            unitName != null && cfg.UnitThreshold.TryGetValue(unitName, out int t) ? t : cfg.Threshold[(int)cls];

        /// <summary>What one detector has left against a hidden unit with this threshold. 0 = it does not count.</summary>
        internal static long Past(long detection, int threshold) => Math.Max(0, detection - threshold);

        /// <summary>The same, times what the detector rolled (thousandths; One = nothing special): the roll is of what is LEFT, so
        /// an outdated detector has nothing to double.</summary>
        internal static long Past(long detection, int threshold, int roll) => Past(detection, threshold) * roll / One;

        /// <summary>
        /// One turn's (or one strike's) dice. Nothing is kept: what a detector rolls follows from the map's seed, the turn, the
        /// detector's id and the event, like the game's own random events. So every player's game rolls the same, a loaded save
        /// rolls again what it rolled, and no roll says anything about the next. default(Dice) = no dice.
        /// </summary>
        internal readonly struct Dice
        {
            readonly ulong start; readonly int failure, success, failed, critical;
            /// <summary>True when there is something to roll.</summary>
            public bool Any => failure > 0 || success > 0;
            /// <summary><paramref name="what"/> is 0 for the turn's own pass, or the id of an air strike.</summary>
            public Dice(Config cfg, int seed, int turn, ulong what)
            {
                failure = cfg.FailureChance; success = cfg.SuccessChance; failed = cfg.FailureMultiplier; critical = cfg.SuccessMultiplier;
                start = Mix(Mix(((ulong)(uint)seed << 32) | (uint)turn) ^ what);
            }
            /// <summary>What this detector's detection is multiplied by, in thousandths.</summary>
            public int Roll(ulong detector)
            {
                if (!Any) return One;
                int rolled = (int)(Mix(start ^ detector) % One);   // 0 to 999
                return rolled < failure ? failed : rolled >= One - success ? critical : One;
            }
            // the finalizer of SplitMix64: neighbouring ids and turns give unrelated numbers. Integers only: the same on every machine.
            static ulong Mix(ulong x)
            {
                unchecked
                {
                    x += 0x9E3779B97F4A7C15UL;
                    x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
                    x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
                    return x ^ (x >> 31);
                }
            }
        }

        /// <summary>
        /// How a whole hidden army or squadron is found: the values that find one of its units, and for each value the LOWEST
        /// threshold among the units it finds. A group hides as its easiest unit does, and the lower the threshold the more every
        /// detector has left, so per value that one unit decides. Empty = found by nothing in particular, no threshold.
        /// </summary>
        internal struct Hidden : IEquatable<Hidden>
        {
            public Kind Kind;
            int naval, air, security, land;
            public int this[int value] => value == NavalValue ? naval : value == AirValue ? air : value == SecurityValue ? security : land;
            public bool AnyThreshold => (naval | air | security | land) != 0;

            public void Add(Kind foundBy, int threshold)
            {
                Lower(Kind.Naval, foundBy, threshold, ref naval);
                Lower(Kind.Air, foundBy, threshold, ref air);
                Lower(Kind.Security, foundBy, threshold, ref security);
                Lower(Kind.Land, foundBy, threshold, ref land);
                Kind = Merge(Kind == 0 ? (Kind?)null : Kind, foundBy);
            }
            void Lower(Kind one, Kind foundBy, int threshold, ref int lowest)
            {
                if ((foundBy & one) != 0 && ((Kind & one) == 0 || threshold < lowest)) lowest = threshold;
            }
            public static Hidden Of(Kind foundBy, int threshold) { var h = new Hidden(); h.Add(foundBy, threshold); return h; }
            public bool Equals(Hidden o) => Kind == o.Kind && naval == o.naval && air == o.air && security == o.security && land == o.land;
            public override bool Equals(object o) => o is Hidden h && Equals(h);
            public override int GetHashCode() => (((((int)Kind * 397 ^ naval) * 397 ^ air) * 397) ^ security) * 397 ^ land;
        }

        /// <summary>
        /// The naval or air detection one unit gives: its own fixed value from the file, else its class's share of the
        /// regular detection it has right now (so a veterancy or technology bonus on the regular value carries over;
        /// a fixed value does not move with those).
        /// </summary>
        internal static long UnitGives(Giver giver, string unitName, UnitClass cls, int regularRaw) =>
            unitName != null && giver.UnitFixed.TryGetValue(unitName, out int f) ? f : Math.Max(0, Times(regularRaw, giver.Share[(int)cls]));

        internal static long DistrictGives(Giver giver, string districtName, int regularRaw) =>
            districtName != null && giver.DistrictFixed.TryGetValue(districtName, out int f) ? f : Math.Max(0, Times(regularRaw, giver.DistrictShare));

        /// <summary>What one built infrastructure gives: its own line in the file, else nothing.</summary>
        internal static int InfrastructureGives(Giver giver, string name) =>
            name != null && giver.InfrastructureFixed.TryGetValue(name, out int f) ? f : 0;

        /// <summary>
        /// The strength of many sources together: s1 + s2 r + s3 r^2 + ..., the strongest first, r = the factor. With 0 the
        /// strongest alone, with 1 the plain sum; below 1 never more than the strongest / (1 - r). Summed from the
        /// weakest up in millionths and cut to the game's thousandths once, at the end: the order the units come in does not
        /// matter, and two players get the same number. SORTS the first <paramref name="count"/> strengths in place.
        /// </summary>
        internal static long Together(long[] strengths, int count, int factor)
        {
            if (count <= 0) return 0;
            if (factor > 0 && count > 1) Array.Sort(strengths, 0, count);
            else
            {
                long best = 0;
                for (int i = 0; i < count; i++) best = Math.Max(best, strengths[i]);
                return best;
            }
            long sum = 0, most = long.MaxValue / One / 2;   // the next step, times the factor and with a strength on top, still fits
            for (int i = 0; i < count; i++)   // weakest first
                sum = Math.Min(most, Math.Max(0, strengths[i]) * One + sum * factor / One);
            return sum / One;
        }

        /// <summary>One empire's land detection in one territory when the number of units counts, or its detectors rolled: the
        /// game's own value, and what the units, the aircraft and the districts make other than the best of each (which are in
        /// that value), under the same detection factor. After a failed roll that is less than nothing; the value stays 0 or more.</summary>
        internal static int Land(int regularRaw, long units, long aircraft, long districts, int factorRaw)
        {
            long other = units + aircraft + districts;
            return other >= 0 ? (int)Math.Min(int.MaxValue, regularRaw + (long)UnderFactor(other, factorRaw)) : (int)Math.Max(0, regularRaw - (long)UnderFactor(-other, factorRaw));
        }

        /// <summary>One empire's naval or air detection in one territory: the game's own formula for the regular value,
        /// (best army + best squadron + best district) x the empire's detection factor, with the sum of the city's
        /// infrastructure inside the brackets. Clamp the final result to the game's raw fixed-point range.</summary>
        internal static int Territory(long bestArmy, long bestSquadron, long bestDistrict, long infrastructure, int factorRaw) =>
            UnderFactor(bestArmy + bestSquadron + bestDistrict + infrastructure, factorRaw);

        static int UnderFactor(long sum, int factorRaw)
        {
            if (sum <= 0 || factorRaw <= 0) return 0;
            // Compare before multiplying so an out-of-range product cannot overflow.
            if (sum > (long)int.MaxValue * One / factorRaw) return int.MaxValue;
            return (int)(sum * factorRaw / One);
        }

        /// <summary>
        /// The kind of a whole army or squadron from its units: every value that finds one of them, the highest counts
        /// (a submarine sailing with a surface ship is found by whichever detection is stronger: the group's stealth
        /// is its weakest member's). No unit at all is Land: the game's own value.
        /// </summary>
        internal static Kind Merge(Kind? soFar, Kind next) => soFar == null ? next : soFar.Value | next;
        internal const Kind All = Kind.Land | Kind.Naval | Kind.Air | Kind.Security;

        /// <summary>The detection that applies to a hidden army of this kind.</summary>
        internal static int Against(Kind kind, int landRaw, int navalRaw, int airRaw, int securityRaw = 0)
        {
            int best = (kind & Kind.Land) != 0 ? landRaw : 0;
            if ((kind & Kind.Naval) != 0) best = Math.Max(best, navalRaw);
            if ((kind & Kind.Air) != 0) best = Math.Max(best, airRaw);
            if ((kind & Kind.Security) != 0) best = Math.Max(best, securityRaw);
            return best;
        }

        /// <summary>True when an air strike by aircraft of this kind is looked at: only what the air value finds.</summary>
        internal static bool SeenStriking(Kind kind) => (kind & Kind.Air) != 0;
        /// <summary>The stealth one aircraft has left after a strike into a territory with this air detection: the game's own turn, max(stealth - detection, 0).</summary>
        internal static int AfterStrike(int stealthRaw, int airRaw) => (int)Math.Max(0, stealthRaw - (long)Math.Max(0, airRaw));

        /// <summary>A detection value as the game shows one: rounded UP to a whole number (its Rounding.Ceil).</summary>
        internal static string Shown(int raw) =>
            (raw <= 0 ? 0 : 1 + (raw - 1) / One).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// What the popup says about the numbers, a line each, from the file's own settings: where the value comes
        /// from and which hidden units it finds. English only: the game's language files are the game's.
        /// </summary>
        internal static string Explain(Config cfg)
        {
            var sb = new System.Text.StringBuilder(LandColour + "Land" + ColourEnd + " is the game's normal detection, from any unit or district.");
            Finds(sb, cfg, Kind.Land);
            for (int v = 0; v < Added; v++)
            {
                if (v == SecurityValue && !cfg.UsesSecurity) continue;
                string givers = GiversOf(cfg.Givers[v]);
                sb.Append('\n').Append(v == NavalValue ? NavalColour : v == AirValue ? AirColour : SecurityColour).Append(ValueNames[v + 1]).Append(ColourEnd)
                  .Append(givers == null ? " detection is given by nothing." : " comes from " + givers + ".");
                Finds(sb, cfg, KindOf(v));
                if (v == AirValue && StrikesAreWatched(cfg)) sb.Append(" Hidden aircraft it finds striking here are named, and lose ").Append(AnyAirThreshold(cfg) ? "up to " : "").Append("that much stealth.");
            }
            for (int c = 0; c < ClassNames.Length; c++)   // a class found by more than one value
            {
                var kind = cfg.RevealedBy[c];
                if ((kind & (kind - 1)) == 0) continue;
                sb.Append("\nHidden ").Append(ClassNames[c]).Append(" are found by the highest of ").Append(Listed(NamesOf(kind))).Append('.');
            }
            foreach (var kind in Mixed(cfg))              // and units with a line of their own that are
                sb.Append("\nHidden ").Append(Listed(UnitsFoundBy(cfg, kind))).Append(" are found by the highest of ").Append(Listed(NamesOf(kind))).Append('.');
            int one = cfg.OneFactor;
            if (one >= One) sb.Append("\nEvery unit adds its full detection.");
            else if (one > 0)
                sb.Append("\nMore units detect more: the strongest counts in full, the next for ").Append(Percent(one)).Append(", the one after for ")
                  .Append(Percent(one / (decimal)One * one)).Append(", and so on.");
            else if (one < 0)
            {
                sb.Append("\nMore units detect more. Each one counts for this much of the one before it: ");
                for (int i = 0; i < ValueNames.Length; i++)
                    if (i - 1 != SecurityValue || cfg.UsesSecurity)
                        sb.Append(i == 0 ? "" : ", ").Append(ValueNames[i]).Append(' ').Append(Percent(cfg.QuantityFactor[i == 0 ? LandValue : i - 1]));
                sb.Append('.');
            }
            Thresholds(sb, cfg);
            Rolls(sb, cfg);
            return sb.ToString();
        }
        // "Every turn each unit, aircraft and district has a 10% chance to detect nothing and a 10% chance to detect double. ..."
        static void Rolls(System.Text.StringBuilder sb, Config cfg)
        {
            if (!cfg.RollsDice) return;
            sb.Append(StrikesAreWatched(cfg) ? "\nEvery turn and at every air strike, each" : "\nEvery turn each").Append(" unit, aircraft and district has ");
            if (cfg.FailureChance > 0) sb.Append(Chance(cfg.FailureChance)).Append(TimesWord(cfg.FailureMultiplier));
            if (cfg.FailureChance > 0 && cfg.SuccessChance > 0) sb.Append(" and ");
            if (cfg.SuccessChance > 0) sb.Append(Chance(cfg.SuccessChance)).Append(TimesWord(cfg.SuccessMultiplier));
            sb.Append(". The numbers shown here do not include that.");
        }
        static string Chance(int thousandths)
        {
            string p = Percent(thousandths);
            bool vowel = p[0] == '8' || p.StartsWith("11", StringComparison.Ordinal) || p.StartsWith("18", StringComparison.Ordinal);   // an eight, an eleven, an eighteen
            return (vowel ? "an " : "a ") + p + " chance to detect ";
        }
        static string TimesWord(int multiplier) => multiplier == 0 ? "nothing" : multiplier == 2 * One ? "double" : Number(multiplier) + " times as much";
        // "Harder to find: Nuclear Submarines (5) and all other ships (2), but not Steam Submarines. ...": the highest first
        static void Thresholds(System.Text.StringBuilder sb, Config cfg)
        {
            if (!cfg.AnyThreshold) return;
            List<string> harder = new List<string>(), not = new List<string>();
            foreach (var line in cfg.UnitThreshold.OrderByDescending(x => x.Value))   // a stable sort: the file's order among equals
            {
                string words = UnitWords(line.Key);
                int c = ClassByName(line.Key);
                if (line.Value == 0 && (c < 0 || cfg.Threshold[c] == 0)) continue;   // an exception only to its own class
                var into = line.Value > 0 ? harder : not;
                if (line.Value > 0) words += " (" + Number(line.Value) + ")";
                if (!into.Contains(words)) into.Add(words);
            }
            Cut(harder);
            for (int c = 0; c < ClassNames.Length; c++)
                if (cfg.Threshold[c] > 0) harder.Add((cfg.UnitThreshold.Any(x => x.Value > 0 && ClassByName(x.Key) == c) ? "all other " : "") + ClassNames[c] + " (" + Number(cfg.Threshold[c]) + ")");
            sb.Append("\nHarder to find: ").Append(Listed(harder));
            if (not.Count > 0) { Cut(not); sb.Append(", but not ").Append(Listed(not)); }
            sb.Append(". That much is taken off each detector first; one with nothing left finds nothing.");
        }
        static List<string> NamesOf(Kind kind)
        {
            var names = new List<string>();
            for (int i = 0; i < ValueNames.Length; i++) if ((kind & (Kind)(1 << i)) != 0) names.Add(ValueNames[i]);
            return names;
        }
        // the units with a line of their own that exactly these values find, in the file's order; a long list is cut
        const int MostNames = 8;
        static List<string> UnitsFoundBy(Config cfg, Kind kind)
        {
            var names = new List<string>();
            foreach (var line in cfg.UnitRevealedBy)
                if (line.Value == kind && UnitWords(line.Key) is string words && !names.Contains(words)) names.Add(words);
            Cut(names);
            return names;
        }
        static void Cut(List<string> names)
        {
            if (names.Count <= MostNames) return;
            int more = names.Count - MostNames + 1;
            names.RemoveRange(MostNames - 1, more);
            names.Add(more.ToString(System.Globalization.CultureInfo.InvariantCulture) + " other kinds of units");
        }
        static List<Kind> Mixed(Config cfg)
        {
            var kinds = new List<Kind>();
            foreach (var kind in cfg.UnitRevealedBy.Values) if ((kind & (kind - 1)) != 0 && !kinds.Contains(kind)) kinds.Add(kind);
            return kinds;
        }
        /// <summary>A unit's name in words, from the game's internal one: "LandUnit_Era6_Common_SpecialForces" is "Special Forces".
        /// The last part that is not a number; near what the game calls the unit, not always the same.</summary>
        internal static string UnitWords(string name)
        {
            string last = name;
            foreach (string part in name.Split('_')) if (part.Length > 0 && !char.IsDigit(part[0])) last = part;
            var sb = new System.Text.StringBuilder(last.Length + 4);
            for (int i = 0; i < last.Length; i++)
            {
                if (i > 0 && char.IsUpper(last[i]) && char.IsLower(last[i - 1])) sb.Append(' ');
                sb.Append(last[i]);
            }
            return sb.ToString();
        }
        [ProcessLived("the four values as the popup writes them, in the order of ValueKeys; never written")]
        static readonly string[] ValueNames = { "Land", "Naval", "Air", "Security" };
        [ProcessLived("three words of the popup, never written")]
        static readonly string[] ClassNames = { "land units", "ships", "aircraft" };   // by UnitClass
        // of thousandths, to a hundredth of a percent and without zeros that say nothing: "50%", "12.5%", "6.25%"
        static string Percent(decimal thousandths) => (thousandths / 10m).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) + "%";
        static void Finds(System.Text.StringBuilder sb, Config cfg, Kind kind)
        {
            var names = new List<string>();
            for (int c = 0; c < ClassNames.Length; c++) if (cfg.RevealedBy[c] == kind) names.Add(ClassNames[c]);
            if (names.Count > 0) sb.Append(" It finds hidden ").Append(Listed(names)).Append('.');
            var units = UnitsFoundBy(cfg, kind);
            if (units.Count > 0) sb.Append(" It alone finds hidden ").Append(Listed(units)).Append('.');
        }
        static bool StrikesAreWatched(Config cfg) => GiversOf(cfg.Air) != null && AnySeenStriking(cfg);
        static bool AnySeenStriking(Config cfg)
        {
            foreach (var kind in cfg.UnitRevealedBy.Values) if (SeenStriking(kind)) return true;
            return SeenStriking(cfg.RevealedBy[(int)UnitClass.Air]);
        }
        static bool AnyAirThreshold(Config cfg)
        {
            if (cfg.Threshold[(int)UnitClass.Air] > 0) return true;
            foreach (var line in cfg.UnitThreshold) if (line.Value > 0 && (ClassByName(line.Key) < 0 || ClassByName(line.Key) == (int)UnitClass.Air)) return true;
            return false;
        }
        // the file's own names are the game's internal ones, so a thing with a value of its own is "certain units"
        static string GiversOf(Giver giver)
        {
            var names = new List<string>();
            for (int c = 0; c < ClassNames.Length; c++) if (giver.Share[c] > 0) names.Add(ClassNames[c]);
            if (AnyAboveZero(giver.UnitFixed)) names.Add("certain units");
            if (giver.DistrictShare > 0) names.Add("districts"); else if (AnyAboveZero(giver.DistrictFixed)) names.Add("certain districts");
            if (AnyAboveZero(giver.InfrastructureFixed)) names.Add("certain infrastructure");
            return Listed(names);
        }
        static bool AnyAboveZero(Dictionary<string, int> values)
        {
            foreach (int v in values.Values) if (v > 0) return true;
            return false;
        }
        static string Listed(List<string> names)
        {
            int last = names.Count - 1;
            return last < 0 ? null : last == 0 ? names[0] : string.Join(", ", names.GetRange(0, last)) + " and " + names[last];
        }

        /// <summary>
        /// The pin's or popup's text: the game's own when there is none of the added values, else the format
        /// with {0} = the game's text without its detection sign, {1} = the naval value, {2} = the air value and {3} = the security value. One pass by hand, not string.Format: the format is a
        /// person's config text, a stray brace must not throw on the UI thread, and a game text that itself holds
        /// "{1}" must not be filled in a second time. A format without {0} still gets the game's text in front, so
        /// the regular value can never be configured away. zeroToo: two zeros are written as well (the popup and
        /// the selected line, where the reader asked about this territory; a pin stays as the game drew it).
        /// </summary>
        internal static string PinText(string format, string gameText, int navalRaw, int airRaw, bool zeroToo = false, int securityRaw = 0)
        {
            gameText = gameText ?? "";
            if (navalRaw <= 0 && airRaw <= 0 && securityRaw <= 0 && !zeroToo) return gameText;
            format = (format ?? "").Trim();
            if (format.Length == 0) return gameText;
            string naval = Shown(navalRaw), air = Shown(airRaw), security = Shown(securityRaw);
            gameText = WithoutSign(gameText);
            bool namesGame = format.IndexOf("{0}", StringComparison.Ordinal) >= 0;
            var sb = new System.Text.StringBuilder(format.Length + gameText.Length + naval.Length + air.Length + 1);
            if (!namesGame) sb.Append(gameText).Append(' ');
            for (int i = 0; i < format.Length; i++)
            {
                char which = i + 2 < format.Length && format[i] == '{' && format[i + 2] == '}' ? format[i + 1] : '\0';
                if (which < '0' || which > '3') { sb.Append(format[i]); continue; }
                sb.Append(which == '0' ? gameText : which == '1' ? naval : which == '2' ? air : security);
                i += 2;
            }
            return sb.ToString();
        }
    }
}
