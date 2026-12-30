// NavalStealthRules.cs — the PURE rules of the second detection value, "naval stealth detection" (2026-12-29).
//
// No game type, no Unity type, no reflection: the tests drive every rule here directly, and the patch
// (NavalStealthPatch.cs) is only the glue that reads the game's state into these calls and carries the answer out.
//
// The game's own rule (StealthAncillary, decompiled 2026-12-29): every territory has ONE detection value per empire,
// (best army + best squadron + best district) x the empire's bonus factor, and a hidden army or squadron loses that
// many stealth points a turn to the highest HOSTILE value in its territory, whatever kind of unit it is. A destroyer
// and a spy catcher wear a submarine down alike.
//
// With haf_naval_stealth.json in BepInEx/config there are two values. The file says, at two levels each:
//   * who GIVES naval detection - per class (land / sea / air units, districts) a share of the regular detection the
//     thing already has, and per unit or district NAME a fixed value that replaces the share;
//   * which value WEARS a hidden unit DOWN - per class "regular", "naval" or "both" (the higher of the two), and per
//     unit name the same choice.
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

        /// <summary>Which detection wears a hidden unit down. Both = whichever is higher in that territory.</summary>
        internal enum Kind { Regular = 0, Naval = 1, Both = 2 }

        const string NavalColour = "<c=6EC6FF>", ColourEnd = "</c>";   // the game's own text markup

        /// <summary>The look of the Intelligence screen's round pin when a territory has naval detection: {0} = the game's
        /// own text, {1} = the naval value. Two lines: the pin is a circle 64 wide, and a text that does not fit in it
        /// is cut by the game and closed with a dot.</summary>
        internal const string DefaultPinText = "{0}\n" + NavalColour + "{1} [StealthDetection]" + ColourEnd;

        /// <summary>The same for the pin's popup and the selected territory's line, which have the room for words. "Land" is the
        /// regular value's name there: what else it finds is in the popup's sentence (Explain).</summary>
        internal const string DefaultLabelText = "Land {0}   " + NavalColour + "Naval {1}" + ColourEnd;

        internal sealed class Config
        {
            // ---- which value wears a hidden unit down ----
            public readonly Kind[] RevealedBy = { Kind.Regular, Kind.Naval, Kind.Regular };   // by UnitClass
            public readonly Dictionary<string, Kind> UnitRevealedBy = new Dictionary<string, Kind>(StringComparer.Ordinal);
            // ---- who gives naval detection ----
            public readonly int[] Share = { 0, One, 0 };   // by UnitClass: thousandths of the unit's regular detection
            public int DistrictShare;                      // the same for a district
            public readonly Dictionary<string, int> UnitFixed = new Dictionary<string, int>(StringComparer.Ordinal);
            public readonly Dictionary<string, int> DistrictFixed = new Dictionary<string, int>(StringComparer.Ordinal);

            /// <summary>True when something in the file can give naval detection at all. False with a class found by the
            /// naval value means those units are never found: worth a warning, since no error would ever show it.</summary>
            public bool AnyNavalGiver
            {
                get
                {
                    if (DistrictShare > 0) return true;
                    foreach (int s in Share) if (s > 0) return true;
                    foreach (int v in UnitFixed.Values) if (v > 0) return true;
                    foreach (int v in DistrictFixed.Values) if (v > 0) return true;
                    return false;
                }
            }

            /// <summary>False when no unit can ever be worn down by the naval value: every read is then the game's own.</summary>
            public bool AnyNavalTarget
            {
                get
                {
                    foreach (var k in RevealedBy) if (k != Kind.Regular) return true;
                    foreach (var k in UnitRevealedBy.Values) if (k != Kind.Regular) return true;
                    return false;
                }
            }
        }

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
                                if (!TryKind(q.Value, out cfg.RevealedBy[c])) { problem = $"revealedBy.{q.Name}: {Shown(q.Value)} is not \"regular\", \"naval\" or \"both\""; return null; }
                            }
                            else if (q.Name == "units")
                            {
                                if (!(q.Value is JObject units)) { problem = "revealedBy.units is not an object"; return null; }
                                foreach (var u in units.Properties())
                                {
                                    string name = u.Name.Trim();
                                    if (name == "comment") continue;
                                    if (name.Length == 0) { problem = "revealedBy.units has a line with no unit name"; return null; }
                                    if (!TryKind(u.Value, out Kind k)) { problem = $"revealedBy.units.{name}: {Shown(u.Value)} is not \"regular\", \"naval\" or \"both\""; return null; }
                                    cfg.UnitRevealedBy[name] = k;
                                }
                            }
                            else if (q.Name != "comment") { problem = $"revealedBy.{q.Name} is not a setting (the settings are land, sea, air and units, in lower case)"; return null; }
                        }
                        break;
                    case "navalDetection":
                        if (!(p.Value is JObject give)) { problem = "\"navalDetection\" is not an object"; return null; }
                        foreach (var q in give.Properties())
                        {
                            if (q.Name == "shareOfRegular")
                            {
                                if (!(q.Value is JObject share)) { problem = "navalDetection.shareOfRegular is not an object"; return null; }
                                foreach (var s in share.Properties())
                                {
                                    if (s.Name == "comment") continue;
                                    int c = Array.IndexOf(ClassKeys, s.Name);
                                    if (c < 0 && s.Name != "districts") { problem = $"navalDetection.shareOfRegular.{s.Name} is not a setting (the settings are land, sea, air and districts, in lower case)"; return null; }
                                    if (!TryThousandths(s.Value, MaxShare, out int v)) { problem = $"navalDetection.shareOfRegular.{s.Name}: {Shown(s.Value)} is not a number from 0 to {MaxShare / One}"; return null; }
                                    if (c >= 0) cfg.Share[c] = v; else cfg.DistrictShare = v;
                                }
                            }
                            else if (q.Name == "units" || q.Name == "districts")
                            {
                                if (!(q.Value is JObject fixedValues)) { problem = $"navalDetection.{q.Name} is not an object"; return null; }
                                var into = q.Name == "units" ? cfg.UnitFixed : cfg.DistrictFixed;
                                foreach (var u in fixedValues.Properties())
                                {
                                    string name = u.Name.Trim();
                                    if (name == "comment") continue;
                                    if (name.Length == 0) { problem = $"navalDetection.{q.Name} has a line with no name"; return null; }
                                    if (!TryThousandths(u.Value, MaxFixed, out int v)) { problem = $"navalDetection.{q.Name}.{name}: {Shown(u.Value)} is not a number from 0 to {MaxFixed / One}"; return null; }
                                    into[name] = v;
                                }
                            }
                            else if (q.Name != "comment") { problem = $"navalDetection.{q.Name} is not a setting (the settings are shareOfRegular, units and districts)"; return null; }
                        }
                        break;
                    default:
                        problem = $"\"{p.Name}\" is not a setting (the settings are revealedBy and navalDetection)";
                        return null;
                }
            }
            return cfg;
        }

        internal const int MaxShare = 100 * One;       // a share of 100 = a hundred times the regular value
        internal const int MaxFixed = 10000 * One;     // far above any stealth pool in the game; three of them still add up inside an int

        static string Shown(JToken t) => t == null ? "nothing" : t.Type == JTokenType.String ? "\"" + (string)t + "\"" : t.ToString(Newtonsoft.Json.Formatting.None);

        static bool TryKind(JToken t, out Kind kind)
        {
            kind = Kind.Regular;
            if (t == null || t.Type != JTokenType.String) return false;
            switch (((string)t ?? "").Trim().ToLowerInvariant())
            {
                case "regular": kind = Kind.Regular; return true;
                case "naval": kind = Kind.Naval; return true;
                case "both": kind = Kind.Both; return true;
                default: return false;
            }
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
        internal static int Times(int raw, int thousandths) => (int)((long)raw * thousandths / One);

        /// <summary>Which value wears this unit down: its own line in the file, else its class's.</summary>
        internal static Kind RevealedBy(Config cfg, string unitName, UnitClass cls) =>
            unitName != null && cfg.UnitRevealedBy.TryGetValue(unitName, out var k) ? k : cfg.RevealedBy[(int)cls];

        /// <summary>
        /// The naval detection one unit gives: its own fixed value from the file, else its class's share of the
        /// regular detection it has right now (so a veterancy or technology bonus on the regular value carries over;
        /// a fixed value does not move with those).
        /// </summary>
        internal static int UnitGives(Config cfg, string unitName, UnitClass cls, int regularRaw) =>
            unitName != null && cfg.UnitFixed.TryGetValue(unitName, out int f) ? f : Math.Max(0, Times(regularRaw, cfg.Share[(int)cls]));

        internal static int DistrictGives(Config cfg, string districtName, int regularRaw) =>
            districtName != null && cfg.DistrictFixed.TryGetValue(districtName, out int f) ? f : Math.Max(0, Times(regularRaw, cfg.DistrictShare));

        /// <summary>One empire's naval detection in one territory: the game's own formula for the regular value,
        /// (best army + best squadron + best district) x the empire's detection factor.</summary>
        internal static int Territory(int bestArmy, int bestSquadron, int bestDistrict, int factorRaw) =>
            Math.Max(0, Times(bestArmy + bestSquadron + bestDistrict, factorRaw));

        /// <summary>
        /// The kind of a whole army or squadron from its units: the one kind they share, or Both when they differ
        /// (a submarine sailing with a surface ship is found by whichever detection is stronger: the group's stealth
        /// is its weakest member's). No unit at all is Regular: the game's own value.
        /// </summary>
        internal static Kind Merge(Kind? soFar, Kind next) => soFar == null || soFar.Value == next ? next : Kind.Both;

        /// <summary>The detection that applies to a hidden army of this kind.</summary>
        internal static int Against(Kind kind, int regularRaw, int navalRaw) =>
            kind == Kind.Regular ? regularRaw : kind == Kind.Naval ? navalRaw : Math.Max(regularRaw, navalRaw);

        /// <summary>A detection value as the game shows one: rounded UP to a whole number (its Rounding.Ceil).</summary>
        internal static string Shown(int raw) =>
            (raw <= 0 ? 0 : (raw + One - 1) / One).ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// What the popup says about the two numbers, a line each, from the file's own settings: where the value comes
        /// from and which hidden units it finds. English only: the game's language files are the game's.
        /// </summary>
        internal static string Explain(Config cfg)
        {
            string regular = Classes(cfg, Kind.Regular), naval = Classes(cfg, Kind.Naval), both = Classes(cfg, Kind.Both);
            var sb = new System.Text.StringBuilder("<c=FFFFFF>Land" + ColourEnd + " is the game's normal detection, from any unit or district.");
            if (regular != null) sb.Append(" It finds hidden ").Append(regular).Append('.');
            string givers = NavalGivers(cfg);
            sb.Append('\n').Append(NavalColour + "Naval" + ColourEnd).Append(givers == null ? " detection is given by nothing." : " comes from " + givers + ".");
            if (naval != null) sb.Append(" It finds hidden ").Append(naval).Append('.');
            if (both != null) sb.Append("\nThe higher of the two finds hidden ").Append(both).Append('.');
            if (cfg.UnitRevealedBy.Count > 0) sb.Append("\nSome units have a setting of their own.");
            return sb.ToString();
        }
        [ProcessLived("three words of the popup, never written")]
        static readonly string[] ClassNames = { "land units", "ships", "aircraft" };   // by UnitClass
        static string Classes(Config cfg, Kind kind)
        {
            var names = new List<string>();
            for (int c = 0; c < ClassNames.Length; c++) if (cfg.RevealedBy[c] == kind) names.Add(ClassNames[c]);
            return Listed(names);
        }
        // the file's own names are the game's internal ones, so a thing with a value of its own is "certain units"
        static string NavalGivers(Config cfg)
        {
            var names = new List<string>();
            for (int c = 0; c < ClassNames.Length; c++) if (cfg.Share[c] > 0) names.Add(ClassNames[c]);
            if (AnyAboveZero(cfg.UnitFixed)) names.Add("certain units");
            if (cfg.DistrictShare > 0) names.Add("districts"); else if (AnyAboveZero(cfg.DistrictFixed)) names.Add("certain districts");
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
        /// The pin's or popup's text: the game's own when there is no naval detection, else the format with
        /// {0} = the game's text and {1} = the naval value. One pass by hand, not string.Format: the format is a
        /// person's config text, a stray brace must not throw on the UI thread, and a game text that itself holds
        /// "{1}" must not be filled in a second time. A format without {0} still gets the game's text in front, so
        /// the regular value can never be configured away. zeroToo: a naval value of 0 is written as well (the popup and
        /// the selected line, where the reader asked about this territory; a pin stays as the game drew it).
        /// </summary>
        internal static string PinText(string format, string gameText, int navalRaw, bool zeroToo = false)
        {
            gameText = gameText ?? "";
            if (navalRaw <= 0 && !zeroToo) return gameText;
            format = (format ?? "").Trim();
            if (format.Length == 0) return gameText;
            string naval = Shown(navalRaw);
            bool namesGame = format.IndexOf("{0}", StringComparison.Ordinal) >= 0;
            var sb = new System.Text.StringBuilder(format.Length + gameText.Length + naval.Length + 1);
            if (!namesGame) sb.Append(gameText).Append(' ');
            for (int i = 0; i < format.Length; i++)
            {
                char which = i + 2 < format.Length && format[i] == '{' && format[i + 2] == '}' ? format[i + 1] : '\0';
                if (which != '0' && which != '1') { sb.Append(format[i]); continue; }
                sb.Append(which == '0' ? gameText : naval);
                i += 2;
            }
            return sb.ToString();
        }
    }
}
