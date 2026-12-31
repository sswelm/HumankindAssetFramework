// NavalStealthRules.cs — the PURE rules of the two added detection values, naval and air (2026-12-29, air 2026-12-30).
//
// No game type, no Unity type, no reflection: the tests drive every rule here directly, and the patch
// (NavalStealthPatch.cs) is only the glue that reads the game's state into these calls and carries the answer out.
//
// The game's own rule (StealthAncillary, decompiled 2026-12-29): every territory has ONE detection value per empire,
// (best army + best squadron + best district) x the empire's bonus factor, and a hidden army or squadron loses that
// many stealth points a turn to the highest HOSTILE value in its territory, whatever kind of unit it is. A destroyer
// and a spy catcher wear a submarine down alike.
//
// With haf_naval_stealth.json in BepInEx/config there are three values: the game's own (called "land"), "naval" and
// "air". The file says:
//   * who GIVES naval and who gives air detection - per class (land / sea / air units, districts) a share of the regular
//     detection the thing already has; per unit or district NAME a fixed value that replaces the share; and per
//     infrastructure NAME a fixed value, which every territory of the city that built it gets on top;
//   * which value WEARS a hidden unit DOWN - per class, and per unit name: one of the three, or a list of them (the
//     highest counts).
// Without the file every rule here is unused and the game is vanilla.
//
// Every number is the game's fixed point: an int holding thousandths (2000 = 2). The arithmetic is the game's own
// (FixedPoint.operator*: a long product divided by 1000, truncated), so two players with the same file compute the
// same value to the bit.

using System;
using System.Collections.Generic;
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
        [Flags] internal enum Kind { Land = 1, Naval = 2, Air = 4 }

        /// <summary>The values HAF adds, as indexes: naval 0, air 1.</summary>
        internal const int NavalValue = 0, AirValue = 1, Added = 2;
        internal static Kind KindOf(int value) => value == NavalValue ? Kind.Naval : Kind.Air;

        const string NavalColour = "<c=6EC6FF>", AirColour = "<c=F2C14E>", ColourEnd = "</c>";   // the game's own text markup

        /// <summary>The look of the Intelligence screen's round pin when a territory has naval or air detection: {0} = the
        /// game's own text, {1} = the naval value, {2} = the air value. Two lines: the pin is a circle 64 wide, and a text
        /// that does not fit in it is cut by the game and closed with a dot.</summary>
        internal const string DefaultPinText = "{0}\n" + NavalColour + "{1}" + ColourEnd + "  " + AirColour + "{2}" + ColourEnd;

        /// <summary>The same for the pin's popup and the selected territory's line, which have the room for words. "Land" is the
        /// regular value's name there: what else it finds is in the popup's sentence (Explain).</summary>
        internal const string DefaultLabelText = "Land {0}  " + NavalColour + "Naval {1}" + ColourEnd + "  " + AirColour + "Air {2}" + ColourEnd;

        /// <summary>Who gives one of the added values.</summary>
        internal sealed class Giver
        {
            public readonly int[] Share = new int[3];      // by UnitClass: thousandths of the unit's regular detection
            public int DistrictShare;                      // the same for a district
            public readonly Dictionary<string, int> UnitFixed = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> DistrictFixed = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> InfrastructureFixed = new Dictionary<string, int>(StringComparer.Ordinal);   // no share: infrastructure has no regular detection of its own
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
            public readonly Giver[] Givers = { new Giver(UnitClass.Sea), new Giver(UnitClass.Air) };   // by NavalValue, AirValue
            public Giver Naval => Givers[NavalValue];
            public Giver Air => Givers[AirValue];
            /// <summary>False when no infrastructure gives anything: no city has to be looked at.</summary>
            public bool AnyInfrastructure => Naval.InfrastructureFixed.Count > 0 || Air.InfrastructureFixed.Count > 0;

            /// <summary>False when no unit can ever be worn down by an added value: every read is then the game's own.</summary>
            public bool AnyTarget
            {
                get
                {
                    foreach (var k in RevealedBy) if (k != Kind.Land) return true;
                    foreach (var k in UnitRevealedBy.Values) if (k != Kind.Land) return true;
                    return false;
                }
            }

            /// <summary>The added value that finds some unit alone and that nothing in the file gives: those units are never
            /// found. Worth a warning, since no error would ever show it. Null = none.</summary>
            public string FoundByNothing
            {
                get
                {
                    for (int v = 0; v < Added; v++)
                    {
                        if (Givers[v].Any) continue;
                        foreach (var k in RevealedBy) if (k == KindOf(v)) return ValueKeys[v + 1];
                        foreach (var k in UnitRevealedBy.Values) if (k == KindOf(v)) return ValueKeys[v + 1];
                    }
                    return null;
                }
            }
        }

        [ProcessLived("the names of the three values in the file: the game's own, then the added ones by index; never written")]
        static readonly string[] ValueKeys = { "land", "naval", "air" };
        const string KindWords = "\"land\", \"naval\", \"air\" or a list of them";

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
                    default:
                        problem = $"\"{p.Name}\" is not a setting (the settings are revealedBy, navalDetection and airDetection)";
                        return null;
                }
            }
            return cfg;
        }

        /// <summary>One "navalDetection" or "airDetection" block into its giver; false plus a problem on the first wrong line.</summary>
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

        /// <summary>The game's fixed point product: (a x b) / 1000 in a long, truncated.</summary>
        internal static long Times(int raw, int thousandths) => (long)raw * thousandths / One;

        /// <summary>Which value wears this unit down: its own line in the file, else its class's.</summary>
        internal static Kind RevealedBy(Config cfg, string unitName, UnitClass cls) =>
            unitName != null && cfg.UnitRevealedBy.TryGetValue(unitName, out var k) ? k : cfg.RevealedBy[(int)cls];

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

        /// <summary>One empire's naval or air detection in one territory: the game's own formula for the regular value,
        /// (best army + best squadron + best district) x the empire's detection factor, with the sum of the city's
        /// infrastructure inside the brackets. Clamp the final result to the game's raw fixed-point range.</summary>
        internal static int Territory(long bestArmy, long bestSquadron, long bestDistrict, long infrastructure, int factorRaw)
        {
            long sum = bestArmy + bestSquadron + bestDistrict + infrastructure;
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
        internal const Kind All = Kind.Land | Kind.Naval | Kind.Air;

        /// <summary>The detection that applies to a hidden army of this kind.</summary>
        internal static int Against(Kind kind, int landRaw, int navalRaw, int airRaw)
        {
            int best = (kind & Kind.Land) != 0 ? landRaw : 0;
            if ((kind & Kind.Naval) != 0) best = Math.Max(best, navalRaw);
            if ((kind & Kind.Air) != 0) best = Math.Max(best, airRaw);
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
        /// What the popup says about the three numbers, a line each, from the file's own settings: where the value comes
        /// from and which hidden units it finds. English only: the game's language files are the game's.
        /// </summary>
        internal static string Explain(Config cfg)
        {
            var sb = new System.Text.StringBuilder("<c=FFFFFF>Land" + ColourEnd + " is the game's normal detection, from any unit or district.");
            Finds(sb, cfg, Kind.Land);
            for (int v = 0; v < Added; v++)
            {
                string givers = GiversOf(cfg.Givers[v]);
                sb.Append('\n').Append(v == NavalValue ? NavalColour + "Naval" : AirColour + "Air").Append(ColourEnd)
                  .Append(givers == null ? " detection is given by nothing." : " comes from " + givers + ".");
                Finds(sb, cfg, KindOf(v));
                if (v == AirValue && givers != null && AnySeenStriking(cfg)) sb.Append(" Hidden aircraft lose that much stealth when they strike here.");
            }
            for (int c = 0; c < ClassNames.Length; c++)   // a class found by more than one value
            {
                var kind = cfg.RevealedBy[c];
                if ((kind & (kind - 1)) == 0) continue;
                var names = new List<string>();
                if ((kind & Kind.Land) != 0) names.Add("Land");
                if ((kind & Kind.Naval) != 0) names.Add("Naval");
                if ((kind & Kind.Air) != 0) names.Add("Air");
                sb.Append("\nHidden ").Append(ClassNames[c]).Append(" are found by the highest of ").Append(Listed(names)).Append('.');
            }
            if (cfg.UnitRevealedBy.Count > 0) sb.Append("\nSome units have a setting of their own.");
            return sb.ToString();
        }
        [ProcessLived("three words of the popup, never written")]
        static readonly string[] ClassNames = { "land units", "ships", "aircraft" };   // by UnitClass
        static void Finds(System.Text.StringBuilder sb, Config cfg, Kind kind)
        {
            var names = new List<string>();
            for (int c = 0; c < ClassNames.Length; c++) if (cfg.RevealedBy[c] == kind) names.Add(ClassNames[c]);
            if (names.Count > 0) sb.Append(" It finds hidden ").Append(Listed(names)).Append('.');
        }
        static bool AnySeenStriking(Config cfg)
        {
            foreach (var kind in cfg.UnitRevealedBy.Values) if (SeenStriking(kind)) return true;
            return SeenStriking(cfg.RevealedBy[(int)UnitClass.Air]);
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
        /// The pin's or popup's text: the game's own when there is no naval and no air detection, else the format
        /// with {0} = the game's text, {1} = the naval value and {2} = the air value. One pass by hand, not string.Format: the format is a
        /// person's config text, a stray brace must not throw on the UI thread, and a game text that itself holds
        /// "{1}" must not be filled in a second time. A format without {0} still gets the game's text in front, so
        /// the regular value can never be configured away. zeroToo: two zeros are written as well (the popup and
        /// the selected line, where the reader asked about this territory; a pin stays as the game drew it).
        /// </summary>
        internal static string PinText(string format, string gameText, int navalRaw, int airRaw, bool zeroToo = false)
        {
            gameText = gameText ?? "";
            if (navalRaw <= 0 && airRaw <= 0 && !zeroToo) return gameText;
            format = (format ?? "").Trim();
            if (format.Length == 0) return gameText;
            string naval = Shown(navalRaw), air = Shown(airRaw);
            bool namesGame = format.IndexOf("{0}", StringComparison.Ordinal) >= 0;
            var sb = new System.Text.StringBuilder(format.Length + gameText.Length + naval.Length + air.Length + 1);
            if (!namesGame) sb.Append(gameText).Append(' ');
            for (int i = 0; i < format.Length; i++)
            {
                char which = i + 2 < format.Length && format[i] == '{' && format[i + 2] == '}' ? format[i + 1] : '\0';
                if (which != '0' && which != '1' && which != '2') { sb.Append(format[i]); continue; }
                sb.Append(which == '0' ? gameText : which == '1' ? naval : air);
                i += 2;
            }
            return sb.ToString();
        }
    }
}
