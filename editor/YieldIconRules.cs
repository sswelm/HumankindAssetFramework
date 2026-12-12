// YieldIconRules.cs — the PURE rules of the yield icon restyle (2026-12-09, docs/Yield-Icons.md).
//
// No game type, no Unity type, no reflection: the tests drive every rule here directly. YieldIconStyle.cs is the glue
// that finds the game's layer, reads its sheet and writes the answer onto the materials; YieldIconWindow.cs is the
// dialog that edits a Settings object.
//
// ONE SOURCE, TWO ASSEMBLIES (2026-12-11). This file, YieldClusterRules.cs and YieldIconFile.cs live in editor/ and
// are compiled twice: by Unity into the authoring package (the Yield Icons window, YieldIconEditorWindow.cs), and by
// the plugin's project, which links them (HumankindAssetFramework.csproj). Unity compiles nothing outside a package,
// so the package is where they have to be. What the editor's window reads, holds to a limit and writes is therefore
// what the game reads. Keep them to C# 9 and to what both sides have: System, Newtonsoft.Json, and the two
// attributes below (the plugin's own; editor/YieldIconPluginAttributes.cs gives the editor theirs).
//
// What the game does (read from its code, bundles and disassembled shaders on 2026-12-09, nothing invented here):
//   * The map's tile yields are one GPU particle per yield, drawn through the output layer "FeedbacksMeshOutput".
//   * Each yield's picture is a 128 px cell of that layer's sheet (material property _MainTex, 1024 x 1024). The
//     icon pass outputs the sheet's own colours, so a fully coloured, shaded picture is drawn as it is painted
//     where it is opaque. Where it is semi-transparent the pass before it has drawn the picture's shape in the
//     disc's colour (black outside the disc), so soft edges and shadows come out darker than painted.
//   * The disc behind the icon and the numeral beside it are drawn by the pixel shader from plain material
//     properties. Those are the Looks below.
//   * The sheet is always sampled at its full size (level 0, six taps a pixel): smaller levels are never read.
// This file knows the NAMES (property names, sheet cell names) and the arithmetic on pixels. Everything else is read
// from the running game, so a sheet whose layout changes in a game update is still cut where the game says.

using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace HumankindAssetFramework
{
    internal static class YieldIconRules
    {
        internal const string FileName = "haf_yield_icons.json";
        internal const string DefaultIconFolder = "haf_yield_icons";
        /// <summary>The game's output layer that draws the tile yields (and the district placement preview).</summary>
        internal const string LayerName = "FeedbacksMeshOutput";
        internal const string SheetProperty = "_MainTex";

        // ---- the look: material properties of the layer's shader ----

        internal enum Kind { Number, Pair, Colour }

        internal sealed class Look
        {
            public readonly string Key;        // the name in the file and in Settings.Look
            public readonly string Property;   // the shader's property
            public readonly Kind Kind;
            public readonly string Label;
            public readonly string Hint;       // what the value does, for the dialog's tooltip (read from the disassembled shader)
            public readonly float Min, Max;    // the dialog's slider range; a file may hold any value inside the hard limits
            /// <summary>The value in the game's bundle on 2026-12-09. For the dialog before the game's own value is read (its sliders are off until then), and for the docs. Never written to a material.</summary>
            public readonly float[] Bundle;
            public Look(string key, string property, Kind kind, string label, string hint, float min, float max, params float[] bundle)
            { Key = key; Property = property; Kind = kind; Label = label; Hint = hint; Min = min; Max = max; Bundle = bundle; }
            public int Size => Kind == Kind.Number ? 1 : Kind == Kind.Pair ? 2 : 4;
        }

        // What each value does and the span in which the shader draws something sensible were read from the shader's
        // disassembly ("Amplitude/ParticleRenderFeedback Implementation"); which register is which property comes
        // from the shader's own parameter records (C:/tmp/haf-build/fims/probe_blob.py, 2026-12-10). Not seen in
        // the game. The material also carries _NumberStroke ("number outline"): no program of the compiled shader
        // has a parameter record for it, so it is not here.
        [ProcessLived("literal table of the shader properties the dialog edits")]
        internal static readonly Look[] Looks =
        {
            new Look("iconSize",        "_IconSize",            Kind.Number, "Icon size",
                     "Width of the picture, as a share of the sheet. Above 0.125 the picture is cut to its middle. The disc does not follow.",
                     0.01f, 0.125f, 0.076f),
            new Look("iconAltitude",    "_IconAltitude",        Kind.Number, "Icon picture shift",
                     "Moves the picture only: its disc and its number stay. Read from the shader as a shift along the map, not a lift. The clusters and HAF's single icon move with it.",
                     -0.3f, 0.3f, 0.08f),
            new Look("discRadius",      "_IconDiscRadius",      Kind.Number, "Disc radius",
                     "In the unit of Icon size. Above 0.1 the disc is cut flat left and right. 0 = no disc, and black under the picture's soft edges.",
                     0f, 0.1f, 0.048f),
            new Look("discStroke",      "_DiscStroke",          Kind.Number, "Border width",
                     "The ring round the disc and round the number's disc: one value for both.",
                     0f, 0.5f, 0.1f),
            new Look("discColour",      "_DiscInteriorColor",   Kind.Colour, "Disc colour",
                     "Also drawn under the picture's soft edges, whatever its alpha: with alpha 0, give it the colour of your picture's edge.",
                     0f, 1f, 0.196f, 0.196f, 0.196f, 1f),
            new Look("discBorderColour","_DiscBorderColor",     Kind.Colour, "Border colour",
                     "The ring's colour, for the disc and for the number's disc.",
                     0f, 1f, 0.196f, 0.196f, 0.196f, 0.451f),
            new Look("numberSize",      "_NumberSize",          Kind.Number, "Number size",
                     "0 takes the digits away. The disc behind them stays: see Number disc radius.",
                     0f, 3f, 1.2f),
            new Look("numberPosition",  "_NumberPosition",      Kind.Pair,   "Number position",
                     "Where the number sits. The icon's middle is 1.5, 1.5 and the icon is 3 wide.",
                     -2f, 5f, 2.27f, 0.33f),
            new Look("numberThickness", "_NumberThickness",     Kind.Number, "Number thickness",
                     "How heavy the digits are drawn.",
                     0f, 1f, 0.495f),
            new Look("numberColour",    "_NumberStandardColor", Kind.Colour, "Number colour",
                     "The digits on the map. In the district preview a changed amount keeps the preview's own green or red.",
                     0f, 1f, 0.196f, 0.196f, 0.196f, 0.949f),
            new Look("numberDiscRadius","_NumberDiscRadius",    Kind.Number, "Number disc radius",
                     "Under 0 = the game sizes it to the number (about 0.5 to 0.66). Above 0 = this radius; under the border width the disc is gone.",
                     -1f, 1f, -1f),
            new Look("numberDiscColour","_NumberDiscColor",     Kind.Colour, "Number disc colour",
                     "The disc behind the digits.",
                     0f, 1f, 1f, 1f, 1f, 0.824f),
        };

        /// <summary>
        /// The folder the pictures are read from: blank = <see cref="DefaultIconFolder"/> in the game's config
        /// folder, a relative path is taken from that folder, a rooted one is used as it is. A setting a path
        /// cannot hold gives the default folder. One rule for the game and for the editor's window.
        /// </summary>
        internal static string IconFolderPath(string configDir, string setting)
        {
            string f = (setting ?? "").Trim();
            string fallback = System.IO.Path.Combine(configDir ?? "", DefaultIconFolder);
            if (f.Length == 0) return fallback;
            try { return System.IO.Path.IsPathRooted(f) ? f : System.IO.Path.Combine(configDir ?? "", f); }
            catch (ArgumentException) { return fallback; }   // characters a path cannot hold
        }

        /// <summary>What a file may hold for a number or a position. Colours are 0 to 1.</summary>
        internal const float HardLimit = 100f;

        internal static int LookIndex(string key)
        {
            for (int i = 0; i < Looks.Length; i++) if (string.Equals(Looks[i].Key, key, StringComparison.Ordinal)) return i;
            return -1;
        }

        internal static float Clamp(Look look, float v)
        {
            if (float.IsNaN(v) || float.IsInfinity(v)) return look.Kind == Kind.Colour ? 0f : look.Min;
            if (look.Kind == Kind.Colour) return v < 0f ? 0f : v > 1f ? 1f : v;
            return v < -HardLimit ? -HardLimit : v > HardLimit ? HardLimit : v;
        }

        // ---- settings: what the dialog edits and the file holds ----

        internal sealed class Settings
        {
            /// <summary>Off = the game's own look. Nothing of ours stays on a material.</summary>
            public bool Enabled;
            /// <summary>1 = the sheet at the game's size (128 px cells), 2 = twice that (256 px cells).</summary>
            public int SheetScale = 1;
            /// <summary>Blank = BepInEx/config/haf_yield_icons. A relative path is taken from BepInEx/config.</summary>
            public string IconFolder = "";
            /// <summary>Look key to its value (1, 2 or 4 numbers). A key that is absent keeps the game's own value.</summary>
            [MainThread("the dialog and YieldIconStyle.Tick, both on Unity's main thread")]
            public readonly Dictionary<string, float[]> Look = new Dictionary<string, float[]>(StringComparer.Ordinal);
            /// <summary>Small amounts as that many icons (YieldClusterRules). Only with <see cref="Enabled"/>.</summary>
            public readonly YieldClusterRules.Settings Clusters = new YieldClusterRules.Settings();
        }

        /// <summary>
        /// The settings in the file's text. Text that is not JSON gives the defaults (off) and says so; a wrong entry
        /// is left out and named in <paramref name="problems"/>, and the rest of the file is used. A value outside
        /// what a material can take is held to the limit, used, and named as well.
        /// </summary>
        internal static Settings Parse(string json, List<string> problems)
        {
            var s = new Settings();
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (Exception ex) { problems?.Add("not valid JSON, nothing in it is used: " + ex.Message); return s; }

            foreach (var p in root.Properties())
            {
                switch (p.Name)
                {
                    case "enabled":
                        if (p.Value.Type == JTokenType.Boolean) s.Enabled = (bool)p.Value;
                        else problems?.Add("\"enabled\" is not true or false: left off");
                        break;
                    case "sheetScale":
                    {
                        // By its text, not by a cast: a number too large for an int would throw out of here and
                        // take the whole file with it.
                        string scale = p.Value.Type == JTokenType.Integer ? p.Value.ToString() : "";
                        if (scale == "1" || scale == "2") s.SheetScale = scale == "2" ? 2 : 1;
                        else problems?.Add("\"sheetScale\" is not 1 or 2: 1 is used");
                        break;
                    }
                    case "iconFolder":
                        if (p.Value.Type == JTokenType.String) s.IconFolder = ((string)p.Value ?? "").Trim();
                        else problems?.Add("\"iconFolder\" is not text: the default folder is used");
                        break;
                    case "look":
                        if (p.Value is JObject look) ParseLook(look, s, problems);
                        else problems?.Add("\"look\" is not an object: the game's own look is used");
                        break;
                    case "clusters":
                        if (p.Value is JObject clusters) YieldClusterRules.Parse(clusters, s.Clusters, problems);
                        else problems?.Add("\"clusters\" is not an object: small amounts keep their number");
                        break;
                    default:
                        problems?.Add($"\"{p.Name}\" is not a setting of this file: ignored");
                        break;
                }
            }
            return s;
        }

        static void ParseLook(JObject look, Settings s, List<string> problems)
        {
            foreach (var p in look.Properties())
            {
                int i = LookIndex(p.Name);
                if (i < 0) { problems?.Add($"look \"{p.Name}\" is not known: ignored"); continue; }
                var def = Looks[i];
                var values = new List<float>(4);
                bool numbers = true;
                if (p.Value is JArray arr) { foreach (var t in arr) numbers &= AddNumber(t, values); }
                else numbers = AddNumber(p.Value, values);
                if (!numbers || values.Count != def.Size)
                {
                    problems?.Add($"look \"{p.Name}\" needs {(def.Size == 1 ? "one number" : def.Size + " numbers in [ ]")}: the game's own value is used");
                    continue;
                }
                var v = new float[def.Size];
                bool held = false;
                for (int k = 0; k < v.Length; k++) { v[k] = Clamp(def, values[k]); held |= v[k] != values[k]; }
                // Used, and said: a colour written 0 to 255 would otherwise turn white without a word.
                if (held)
                    problems?.Add(def.Kind == Kind.Colour
                        ? $"look \"{p.Name}\": a colour runs from 0 to 1, what lies outside is held to that"
                        : $"look \"{p.Name}\": held to {Text(v[0])}{(v.Length > 1 ? ", " + Text(v[1]) : "")} (the file may hold -{Text(HardLimit)} to {Text(HardLimit)})");
                s.Look[def.Key] = v;
            }
        }

        static bool AddNumber(JToken t, List<float> into)
        {
            if (t == null || (t.Type != JTokenType.Float && t.Type != JTokenType.Integer)) return false;
            into.Add((float)(double)t);
            return true;
        }

        /// <summary>The file's text for these settings. Looks are written in the table's order, so two equal settings give equal text.</summary>
        internal static string ToJson(Settings s)
        {
            var look = new JObject();
            foreach (var def in Looks)
            {
                if (!s.Look.TryGetValue(def.Key, out var v) || v == null || v.Length != def.Size) continue;
                if (def.Size == 1) look[def.Key] = Round(v[0]);
                else { var a = new JArray(); foreach (var f in v) a.Add(Round(f)); look[def.Key] = a; }
            }
            var root = new JObject
            {
                ["enabled"] = s.Enabled,
                ["sheetScale"] = s.SheetScale == 2 ? 2 : 1,
                ["iconFolder"] = s.IconFolder ?? "",
                ["look"] = look,
                ["clusters"] = YieldClusterRules.ToJson(s.Clusters),
            };
            return root.ToString(Formatting.Indented);
        }

        // Four decimals: a float's own digits (0.07599999755620956) would make the file unreadable and no slider is finer.
        static double Round(float f) => Math.Round((double)f, 4);

        internal static string Text(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        // ---- the sheet's cells ----

        /// <summary>A file name an author can use in place of the sheet's own cell name.</summary>
        internal sealed class Cell
        {
            public readonly string File;        // without ".png"
            public readonly string SheetName;   // the game's name of the cell
            public readonly string Label;
            public Cell(string file, string sheetName, string label) { File = file; SheetName = sheetName; Label = label; }
        }

        // Which cell each tile yield draws: read from the game's Feedback_Fims_<yield> elements on 2026-12-09
        // (the plain glyphs, the "_2" pictures; the disc behind them is drawn by the shader).
        [ProcessLived("literal table: the seven tile yields and the sheet cell each one draws")]
        internal static readonly Cell[] Cells =
        {
            new Cell("Food",        "FIMS_Food_2_2048",        "Food"),
            new Cell("Industry",    "FIMS_Indus_2_2048",       "Industry"),
            new Cell("Money",       "FIMS_Money_2_2048",       "Money"),
            new Cell("Science",     "FIMS_Science_2_2048",     "Science"),
            new Cell("Influence",   "FIMS_Influence_2_2048",   "Influence"),
            new Cell("Faith",       "FIMS_Faith_2_2048",       "Faith"),
            new Cell("PublicOrder", "FIMS_PublicOrder_2_2048", "Stability"),
        };

        /// <summary>One cell of the game's sheet: its name and its rectangle in texture coordinates (0 to 1, from the bottom left).</summary>
        internal struct Entry
        {
            public string ShortPath;
            public float U0, V0, U1, V1;
        }

        /// <summary>
        /// The name a cell goes by in a file name: the game's name, and "#2", "#3" for the second and third cell
        /// that carry the same name (the game's sheet has two "FIMS_NoFood_2048").
        /// </summary>
        internal static string SheetName(IList<Entry> entries, int index)
        {
            string name = entries[index].ShortPath ?? "";
            int nth = 1;
            for (int i = 0; i < index; i++)
                if (string.Equals(entries[i].ShortPath, name, StringComparison.OrdinalIgnoreCase)) nth++;
            return nth == 1 ? name : name + "#" + nth.ToString(CultureInfo.InvariantCulture);
        }

        internal static int FindEntry(IList<Entry> entries, string sheetName)
        {
            for (int i = 0; i < entries.Count; i++)
                if (string.Equals(SheetName(entries, i), sheetName, StringComparison.OrdinalIgnoreCase)) return i;
            return -1;
        }

        internal struct Placement
        {
            public string File;      // the file name as given
            public int Entry;        // index in the entries
            public string Label;     // the yield, or the sheet's name of the cell
        }

        /// <summary>
        /// Which file goes in which cell. A file is named after a yield ("Food.png") or after the sheet's own cell
        /// name ("Chevron.png", "FIMS_NoFood_2048#2.png"). A file that names no cell, and a second file for a cell
        /// that already has one, go to <paramref name="left"/> with the reason: never used in silence.
        /// </summary>
        internal static List<Placement> Place(IList<Entry> entries, IEnumerable<string> fileNames, List<string> left)
        {
            var files = new List<string>();
            foreach (var f in fileNames ?? new string[0])
                if (!string.IsNullOrEmpty(f) && f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) files.Add(f);
            files.Sort(StringComparer.OrdinalIgnoreCase);

            var placed = new List<Placement>();
            var taken = new Dictionary<int, string>();
            // The yield names first: "Food.png" wins over "FIMS_Food_2_2048.png" whatever the alphabet says.
            for (int pass = 0; pass < 2; pass++)
                foreach (var file in files)
                {
                    string stem = file.Substring(0, file.Length - 4);
                    Cell cell = null;
                    foreach (var c in Cells) if (string.Equals(c.File, stem, StringComparison.OrdinalIgnoreCase)) { cell = c; break; }
                    if ((pass == 0) != (cell != null)) continue;
                    int entry = FindEntry(entries, cell != null ? cell.SheetName : stem);
                    if (entry < 0)
                    {
                        left?.Add(cell != null ? $"{file}: the game's sheet has no cell \"{cell.SheetName}\" (a game update?)"
                                               : $"{file}: no yield and no sheet cell has this name");
                        continue;
                    }
                    if (taken.TryGetValue(entry, out var first)) { left?.Add($"{file}: its cell already has {first}"); continue; }
                    taken[entry] = file;
                    placed.Add(new Placement { File = file, Entry = entry, Label = cell != null ? cell.Label : SheetName(entries, entry) });
                }
            return placed;
        }

        /// <summary>The file name the export gives a cell: the yield's name when it has one, else the sheet's.</summary>
        internal static string ExportName(IList<Entry> entries, int index)
        {
            string sheetName = SheetName(entries, index);
            foreach (var c in Cells) if (string.Equals(c.SheetName, sheetName, StringComparison.OrdinalIgnoreCase)) return c.File + ".png";
            return sheetName + ".png";
        }

        /// <summary>A cell's rectangle in pixels of a sheet of this size, from the bottom left. False when it is empty or outside the sheet.</summary>
        internal static bool PixelRect(Entry e, int width, int height, out int x, out int y, out int w, out int h)
        {
            x = (int)Math.Round(e.U0 * (double)width); y = (int)Math.Round(e.V0 * (double)height);
            w = (int)Math.Round(e.U1 * (double)width) - x; h = (int)Math.Round(e.V1 * (double)height) - y;
            return w > 0 && h > 0 && x >= 0 && y >= 0 && x + w <= width && y + h <= height;
        }

        // ---- pixels: RGBA, four bytes a pixel, rows in the texture's own order ----

        /// <summary>
        /// The picture at another size, by area: every target pixel is the average of the source area it covers,
        /// with colour weighted by alpha (a transparent pixel has no colour to give). A picture made larger keeps
        /// its pixels as squares: paint at the cell's size or larger.
        /// </summary>
        internal static byte[] Resample(byte[] src, int sw, int sh, int dw, int dh)
        {
            if (src == null || sw <= 0 || sh <= 0 || dw <= 0 || dh <= 0 || src.Length < sw * sh * 4) return null;
            var dst = new byte[dw * dh * 4];
            if (sw == dw && sh == dh) { Buffer.BlockCopy(src, 0, dst, 0, dst.Length); return dst; }
            double sx = sw / (double)dw, sy = sh / (double)dh;
            for (int y = 0; y < dh; y++)
            {
                double fy0 = y * sy, fy1 = (y + 1) * sy;
                int iy0 = (int)Math.Floor(fy0), iy1 = Math.Min(sh, (int)Math.Ceiling(fy1));
                for (int x = 0; x < dw; x++)
                {
                    double fx0 = x * sx, fx1 = (x + 1) * sx;
                    int ix0 = (int)Math.Floor(fx0), ix1 = Math.Min(sw, (int)Math.Ceiling(fx1));
                    double total = 0, sumA = 0, r = 0, g = 0, b = 0, pr = 0, pg = 0, pb = 0;
                    for (int iy = iy0; iy < iy1; iy++)
                    {
                        double wy = Math.Min(iy + 1, fy1) - Math.Max(iy, fy0);
                        if (wy <= 0) continue;
                        for (int ix = ix0; ix < ix1; ix++)
                        {
                            double wx = Math.Min(ix + 1, fx1) - Math.Max(ix, fx0);
                            if (wx <= 0) continue;
                            double w = wx * wy;
                            int o = (iy * sw + ix) * 4;
                            double a = src[o + 3];
                            total += w; sumA += w * a;
                            r += w * a * src[o]; g += w * a * src[o + 1]; b += w * a * src[o + 2];
                            pr += w * src[o]; pg += w * src[o + 1]; pb += w * src[o + 2];
                        }
                    }
                    int d = (y * dw + x) * 4;
                    if (total <= 0) continue;
                    if (sumA > 0) { dst[d] = ToByte(r / sumA); dst[d + 1] = ToByte(g / sumA); dst[d + 2] = ToByte(b / sumA); }
                    else { dst[d] = ToByte(pr / total); dst[d + 1] = ToByte(pg / total); dst[d + 2] = ToByte(pb / total); }
                    dst[d + 3] = ToByte(sumA / total);
                }
            }
            return dst;
        }

        static byte ToByte(double v) => v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5);

        /// <summary>
        /// Gives every transparent pixel the colour of the picture beside it. The game samples the sheet
        /// between pixels and multiplies colour by alpha afterwards, so black under the transparent part shows as a
        /// dark rim round the icon; the game's own cells carry the icon's colour edge to edge for the same reason.
        /// Alpha is not changed. <paramref name="passes"/> pixels outward from the picture, then the picture's
        /// average colour for what is left.
        ///
        /// A pixel under <see cref="FaintAlpha"/> counts as transparent here: paint tools leave black at alpha 1
        /// or 2 round a soft edge (the 2026-12-10 drill's sample pictures had 136 such pixels each), and beside
        /// an opaque pixel that black makes the same rim. Its own colour shows at under 3 %, so nothing seen is lost.
        /// </summary>
        internal static void Bleed(byte[] px, int w, int h, int passes)
        {
            if (px == null || w <= 0 || h <= 0 || px.Length < w * h * 4) return;
            int n = w * h;
            var known = new bool[n];
            double ar = 0, ag = 0, ab = 0, aw = 0;
            for (int i = 0; i < n; i++)
            {
                int a = px[i * 4 + 3];
                if (a < FaintAlpha) continue;
                known[i] = true;
                ar += a * px[i * 4]; ag += a * px[i * 4 + 1]; ab += a * px[i * 4 + 2]; aw += a;
            }
            if (aw <= 0) return;   // nothing is drawn above the faint limit: no colour to spread
            var next = new bool[n];
            for (int pass = 0; pass < passes; pass++)
            {
                bool any = false;
                Array.Copy(known, next, n);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int i = y * w + x;
                        if (known[i]) continue;
                        int r = 0, g = 0, b = 0, c = 0;
                        for (int dy = -1; dy <= 1; dy++)
                        {
                            int yy = y + dy; if (yy < 0 || yy >= h) continue;
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                int xx = x + dx; if (xx < 0 || xx >= w) continue;
                                int j = yy * w + xx;
                                if (!known[j]) continue;
                                r += px[j * 4]; g += px[j * 4 + 1]; b += px[j * 4 + 2]; c++;
                            }
                        }
                        if (c == 0) continue;
                        px[i * 4] = (byte)(r / c); px[i * 4 + 1] = (byte)(g / c); px[i * 4 + 2] = (byte)(b / c);
                        next[i] = true; any = true;
                    }
                var swap = known; known = next; next = swap;
                if (!any) break;
            }
            byte mr = ToByte(ar / aw), mg = ToByte(ag / aw), mb = ToByte(ab / aw);
            for (int i = 0; i < n; i++)
                if (!known[i]) { px[i * 4] = mr; px[i * 4 + 1] = mg; px[i * 4 + 2] = mb; }
        }

        /// <summary>Alpha (of 255) under which a pixel's colour is taken from the picture beside it. See <see cref="Bleed"/>.</summary>
        internal const int FaintAlpha = 8;

        /// <summary>Writes the picture over a rectangle of the sheet (colour and alpha, nothing of the old cell stays). False when it does not fit.</summary>
        internal static bool Blit(byte[] dst, int dw, int dh, int x, int y, byte[] src, int sw, int sh)
        {
            if (dst == null || src == null || sw <= 0 || sh <= 0 || x < 0 || y < 0 || x + sw > dw || y + sh > dh) return false;
            if (dst.Length < dw * dh * 4 || src.Length < sw * sh * 4) return false;
            for (int row = 0; row < sh; row++)
                Buffer.BlockCopy(src, row * sw * 4, dst, ((y + row) * dw + x) * 4, sw * 4);
            return true;
        }

        /// <summary>A rectangle of the sheet as a picture of its own (the export). Null when it does not fit.</summary>
        internal static byte[] Crop(byte[] src, int sw, int sh, int x, int y, int w, int h)
        {
            if (src == null || w <= 0 || h <= 0 || x < 0 || y < 0 || x + w > sw || y + h > sh || src.Length < sw * sh * 4) return null;
            var dst = new byte[w * h * 4];
            for (int row = 0; row < h; row++)
                Buffer.BlockCopy(src, ((y + row) * sw + x) * 4, dst, row * w * 4, w * 4);
            return dst;
        }

        /// <summary>
        /// Whether a sheet of this width is the game's full one. The layer holds a small stand-in (64 px on
        /// 2026-12-10) and loads the full sheet only while yields are drawn, dropping it again after 10,000 frames
        /// without any. Full is the game's known size or more, or, should a game update change that size, the larger
        /// of two sheets the layer holds at once.
        /// </summary>
        internal static bool IsFullSheet(int width, int smallestWidthHeld)
            => width >= FullSheetSize || (smallestWidthHeld > 0 && width > smallestWidthHeld);

        /// <summary>
        /// Whether our sheet has to be made again. Asked for, never made, other settings, or a LARGER game sheet
        /// than the one it was made from. Not for another object of the same size: the game drops and reloads its
        /// full sheet as yields are hidden and shown, and the pictures in it are the same.
        /// </summary>
        internal static bool NeedsBuild(bool asked, bool made, int madeFromWidth, int madeFromHeight, int madeScale, string madeFolder,
                                        int width, int height, int scale, string folder)
            => asked || !made || madeScale != scale || !string.Equals(madeFolder, folder, StringComparison.OrdinalIgnoreCase)
               || (long)width * height > (long)madeFromWidth * madeFromHeight;

        /// <summary>The sheet's size for a base of this size: never under the game's full 1024, times the scale, at most 4096.</summary>
        internal static int SheetSize(int baseSize, int scale)
        {
            int s = Math.Max(baseSize, FullSheetSize) * (scale == 2 ? 2 : 1);
            return Math.Min(s, 4096);
        }

        /// <summary>The game's full sheet. A smaller one on a material is the low-detail stand-in shown while the full one loads.</summary>
        internal const int FullSheetSize = 1024;
    }
}
