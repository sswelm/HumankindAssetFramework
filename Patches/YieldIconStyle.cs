// YieldIconStyle.cs — the game side of the yield icon restyle (2026-12-09, docs/Yield-Icons.md).
//
// The rules (names, file format, pixel arithmetic) are in YieldIconRules.cs and are tested there. This file only
// carries them into the running game, and every step of it is a thing that has to be SEEN in the game: it cannot be
// executed outside one.
//
//   1. Find the game's output layer "FeedbacksMeshOutput" in the renderer's own list of layers.
//   2. Walk its render passes' materials (the same three slots the unit retexture and the district albedo use).
//      The first time a material is seen, its own values and its own sheet are kept: that is "the game's look".
//   3. Enabled: write the chosen values, and bind a copy of the game's sheet with the author's pictures in their cells.
//      Not enabled: put back what was kept. Nothing of ours stays on a material.
//   4. Do it again every few frames: the game rebuilds these materials when textures stream in or the detail
//      setting changes, and a rebuilt material is the game's own look again (measured on the district layers).
//
// Main thread only: Plugin.Update's poll and the dialog. No Harmony hook.

using System;
using System.Collections.Generic;
using System.IO;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using static HumankindAssetFramework.UniversalInject;   // GetMember, MemberInt
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework
{
    internal static class YieldIconStyle
    {
        /// <summary>What is applied. The dialog edits it in place and calls <see cref="Changed"/>.</summary>
        internal static R.Settings Live = new R.Settings();
        /// <summary>True from an edit in the dialog until Save or Back to saved.</summary>
        internal static bool Unsaved;
        /// <summary>Set by the plugin each frame: the dialog needs the game's values even while the restyle is off.</summary>
        internal static bool DialogOpen;

        // What the dialog shows. Plain text, replaced whole.
        internal static string LayerStatus = "not looked for yet";
        internal static string SheetStatus = "";
        internal static string FileStatus = "";
        internal static string ExportStatus = "";
        [ProcessLived("the dialog's lines about the icon files: rebuilt whole each time the files are read")]
        internal static readonly List<string> IconLines = new List<string>();
        [ProcessLived("the dialog's lines about files that were not used: rebuilt whole each time the files are read")]
        internal static readonly List<string> LeftLines = new List<string>();

        const int ReassertFrames = 15;        // the district layers' measured rate: a rebuilt material shows for a blink
        const float FindEverySeconds = 1f;
        const int ScanEveryTries = 5;
        const float WaitForFullSheet = 20f;   // seconds after the layer is found before a low-detail sheet is used as the base

        static bool fileRead;
        static bool dirty;
        static bool readIconsAgain;
        static int frame;

        static UnityEngine.Object layer;
        static bool hadLayer;
        static float nextFindAt, layerFoundAt;
        static int findTries;
        static bool touched;                  // a material carries a value or a sheet of ours

        static Texture2D sheet;               // ours
        static Texture sheetBase;             // the game's sheet it was made from
        static int sheetScale, sheetIcons;
        static string sheetFolder;

        sealed class Slot
        {
            public Material Mat;
            public Texture Sheet;             // the game's own
            public float[][] Own;             // the game's own value per Look; null = the shader has no such property
            public bool Ours;
        }

        [SessionScoped(Manual = "YieldIconStyle.Forget: emptied when the layer object is lost, which is when its materials die")]
        static readonly Dictionary<int, Slot> slots = new Dictionary<int, Slot>();
        [ProcessLived("per-tick scratch: the layer's live materials")]
        static readonly List<Material> mats = new List<Material>();
        [ProcessLived("per-tick scratch: material ids to drop")]
        static readonly List<int> dead = new List<int>();
        [ProcessLived("literal field-name table: the material slots of one render pass")]
        static readonly string[] MatFields = { "currentRenderMaterial", "runTimeRenderMaterial", "highResRunTimeRenderMaterial" };
        [ProcessLived("shader property ids of the literal Looks table: filled once")]
        static int[] lookIds;
        static int sheetId;

        // ---- the dialog's side ----

        internal static void Changed() { dirty = true; Unsaved = true; }
        internal static void ReadIconsAgain() { readIconsAgain = true; dirty = true; }
        internal static string FilePath => Path.Combine(Paths.ConfigPath, R.FileName);

        internal static string IconFolderPath()
        {
            string f = (Live.IconFolder ?? "").Trim();
            if (f.Length == 0) return Path.Combine(Paths.ConfigPath, R.DefaultIconFolder);
            try { return Path.IsPathRooted(f) ? f : Path.Combine(Paths.ConfigPath, f); }
            catch (ArgumentException) { return Path.Combine(Paths.ConfigPath, R.DefaultIconFolder); }   // characters a path cannot hold
        }

        /// <summary>The game's own value of a look: from a live material when one was read, else the bundle's value of 2026-12-09.</summary>
        internal static float[] OwnValue(int look, out bool fromGame)
        {
            Slot best = null;
            foreach (var s in slots.Values)
            {
                if (s.Own == null || s.Own[look] == null || s.Mat == null) continue;
                if (best == null || Area(s.Sheet) > Area(best.Sheet)) best = s;   // the full-detail material, when both are alive
            }
            fromGame = best != null;
            return fromGame ? best.Own[look] : R.Looks[look].Bundle;
        }

        internal static void ReadFile()
        {
            fileRead = true;
            var problems = new List<string>();
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) { Live = new R.Settings(); FileStatus = "no " + R.FileName + " yet: the game's own look"; }
                else
                {
                    Live = R.Parse(File.ReadAllText(path), problems);
                    FileStatus = problems.Count == 0 ? "read " + R.FileName : R.FileName + ": " + string.Join("; ", problems);
                    foreach (var p in problems) Plugin.Log.LogWarning($"[YieldIcons] {R.FileName}: {p}");
                    Plugin.Log.LogInfo($"[YieldIcons] {R.FileName}: {(Live.Enabled ? "on" : "off")}, {Live.Look.Count} look value(s), sheet x{Live.SheetScale}");
                }
            }
            catch (Exception ex)
            {
                Live = new R.Settings();
                FileStatus = R.FileName + " could not be read: " + ex.Message;
                Plugin.Log.LogError($"[YieldIcons] {R.FileName} could not be read, the game's own look is used: " + ex);
            }
            Unsaved = false; dirty = true; readIconsAgain = true;
        }

        internal static void SaveFile()
        {
            try
            {
                File.WriteAllText(FilePath, R.ToJson(Live));
                Unsaved = false;
                FileStatus = "saved " + R.FileName;
                Plugin.Log.LogInfo("[YieldIcons] saved " + FilePath);
            }
            catch (Exception ex)
            {
                FileStatus = "NOT saved: " + ex.Message;
                Plugin.Log.LogError($"[YieldIcons] {R.FileName} could not be written: " + ex);
            }
        }

        // ---- the poll ----

        internal static void Tick()
        {
            if (!fileRead) ReadFile();
            if (!Live.Enabled && !touched && !DialogOpen) { dirty = false; return; }   // nothing of ours in the game and nobody looking
            frame++;
            if (!dirty && (frame % ReassertFrames) != 0) return;
            if (!FindLayer()) return;   // dirty stays: applied as soon as the layer is there
            Walk();
            dirty = false;
        }

        static bool FindLayer()
        {
            if (layer != null) return true;   // UnityEngine.Object's own test: false once the game destroyed it
            if (hadLayer) Forget();
            float now = Time.realtimeSinceStartup;
            if (now < nextFindAt) return false;
            nextFindAt = now + FindEverySeconds;

            var amType = GameBinding.AnimationManager;
            var mgr = amType != null ? AccessTools.Property(amType, "Instance")?.GetValue(null) : null;
            if (mgr == null) { LayerStatus = "no game loaded"; return false; }
            var renderer = GetMember(mgr, "FxComponentRenderer");
            if (!(GetMember(renderer, "fxOutputLayers") is Array layers))
            {
                LayerStatus = "the renderer's list of layers could not be read (a game update?)";
                Plugin.LogOnceWarning("yieldicons:nolayers", "[YieldIcons] the renderer's list of output layers could not be read: the yield icons keep the game's own look.");
                return false;
            }
            string where = "the renderer's list";
            foreach (var l in layers)
                if (l is UnityEngine.Object o && o != null && o.name == R.LayerName) { layer = o; break; }
            // The list read above is the one the unit layers register in. Should the yields' layer live in another
            // renderer's list, it is still a loaded object: every fifth try looks among all loaded layers by name.
            // That walk is slow (every loaded object of the type), which is why it is not the first way.
            if (layer == null && (++findTries % ScanEveryTries) == 0 && GameBinding.FxOutputLayer != null)
            {
                where = "all loaded layers";
                foreach (var o in Resources.FindObjectsOfTypeAll(GameBinding.FxOutputLayer))
                    if (o != null && o.name == R.LayerName) { layer = o; break; }
            }
            if (layer == null) { LayerStatus = $"the layer '{R.LayerName}' is not loaded yet ({layers.Length} layers)"; return false; }
            hadLayer = true; layerFoundAt = now; findTries = 0;
            Plugin.Log.LogInfo($"[YieldIcons] found the layer '{R.LayerName}' in {where}");
            return true;
        }

        // The layer object is gone (the session ended): everything read from it is stale.
        static void Forget()
        {
            hadLayer = false; layer = null; touched = false;
            slots.Clear();
            if (sheet != null) UnityEngine.Object.Destroy(sheet);
            sheet = null; sheetBase = null; sheetIcons = 0;
            LayerStatus = "the layer is gone (no game loaded)";
        }

        static void Walk()
        {
            if (lookIds == null)
            {
                var ids = new int[R.Looks.Length];
                for (int i = 0; i < ids.Length; i++) ids[i] = Shader.PropertyToID(R.Looks[i].Property);
                sheetId = Shader.PropertyToID(R.SheetProperty);
                lookIds = ids;
            }

            mats.Clear();
            if (GetMember(layer, "RenderOutputs") is Array ros)
                foreach (var ro in ros)
                    foreach (var fld in MatFields)
                        if (GetMember(ro, fld) is Material m && m != null && !mats.Contains(m)) mats.Add(m);
            if (mats.Count == 0) { LayerStatus = "layer found, its materials are not loaded yet"; return; }

            // keep the game's own values of every material not seen before
            int missing = 0;
            foreach (var m in mats)
            {
                int id = m.GetInstanceID();
                if (!slots.TryGetValue(id, out var s) || !ReferenceEquals(s.Mat, m)) slots[id] = s = Capture(m);
                foreach (var own in s.Own) if (own == null) missing++;
            }
            if (slots.Count > mats.Count)
            {
                dead.Clear();
                foreach (var kv in slots) if (kv.Value.Mat == null) dead.Add(kv.Key);   // destroyed by the game
                foreach (var id in dead) slots.Remove(id);
            }
            LayerStatus = $"layer found, {mats.Count} material(s)" + (missing > 0 ? $", {missing} look propert{(missing == 1 ? "y is" : "ies are")} not on the shader (a game update?)" : "");

            bool on = Live.Enabled;
            Texture2D ours = on ? EnsureSheet() : null;
            if (!on) SheetStatus = "off: the game's own icons";
            bool any = false;
            foreach (var m in mats)
            {
                var s = slots[m.GetInstanceID()];
                if (on) Apply(m, s, ours);
                else if (s.Ours) Restore(m, s);
                any |= s.Ours;
            }
            touched = any;
        }

        static Slot Capture(Material m)
        {
            var s = new Slot { Mat = m, Own = new float[R.Looks.Length][] };
            for (int i = 0; i < R.Looks.Length; i++)
                if (m.HasProperty(lookIds[i])) s.Own[i] = Read(m, i);
            if (m.HasProperty(sheetId))
            {
                var t = m.GetTexture(sheetId);
                s.Sheet = t != null && ReferenceEquals(t, sheet) ? sheetBase : t;   // never keep our own sheet as "the game's"
            }
            return s;
        }

        static float[] Read(Material m, int i)
        {
            switch (R.Looks[i].Kind)
            {
                case R.Kind.Number: return new[] { m.GetFloat(lookIds[i]) };
                case R.Kind.Pair: { var v = m.GetVector(lookIds[i]); return new[] { v.x, v.y, v.z, v.w }; }   // z and w kept, so Restore and Write put them back
                default: { var c = m.GetColor(lookIds[i]); return new[] { c.r, c.g, c.b, c.a }; }
            }
        }

        static void Write(Material m, int i, float[] own, float[] v)
        {
            switch (R.Looks[i].Kind)
            {
                case R.Kind.Number:
                    if (m.GetFloat(lookIds[i]) != v[0]) m.SetFloat(lookIds[i], v[0]);
                    break;
                case R.Kind.Pair:
                {
                    var want = new Vector4(v[0], v[1], own[2], own[3]);
                    if (m.GetVector(lookIds[i]) != want) m.SetVector(lookIds[i], want);
                    break;
                }
                default:
                {
                    var want = new Color(v[0], v[1], v[2], v[3]);
                    if (m.GetColor(lookIds[i]) != want) m.SetColor(lookIds[i], want);
                    break;
                }
            }
        }

        static void Apply(Material m, Slot s, Texture2D ours)
        {
            for (int i = 0; i < R.Looks.Length; i++)
            {
                var own = s.Own[i];
                if (own == null) continue;
                // a look that is not set is written too: taking a value out in the dialog puts the game's own back
                Write(m, i, own, Live.Look.TryGetValue(R.Looks[i].Key, out var v) && v != null && v.Length == R.Looks[i].Size ? v : own);
            }
            if (m.HasProperty(sheetId))
            {
                Texture want = ours != null ? ours : s.Sheet;
                if (want != null && !ReferenceEquals(m.GetTexture(sheetId), want)) m.SetTexture(sheetId, want);
            }
            s.Ours = true;
        }

        static void Restore(Material m, Slot s)
        {
            for (int i = 0; i < R.Looks.Length; i++)
                if (s.Own[i] != null) Write(m, i, s.Own[i], s.Own[i]);
            if (s.Sheet != null && m.HasProperty(sheetId) && !ReferenceEquals(m.GetTexture(sheetId), s.Sheet)) m.SetTexture(sheetId, s.Sheet);
            s.Ours = false;
        }

        // ---- the sheet ----

        static long Area(Texture t) => t != null ? (long)t.width * t.height : 0;

        static Texture GameSheet()
        {
            Texture best = null;
            foreach (var s in slots.Values)
                if (s.Mat != null && s.Sheet != null && Area(s.Sheet) > Area(best)) best = s.Sheet;
            return best;
        }

        // Our sheet for the current settings, or null = the game's own (no icon files, or nothing to make one from yet).
        static Texture2D EnsureSheet()
        {
            var best = GameSheet();
            if (best == null) { SheetStatus = "the layer's materials hold no sheet yet"; return sheetIcons > 0 ? sheet : null; }
            if (best.width < R.FullSheetSize && Time.realtimeSinceStartup - layerFoundAt < WaitForFullSheet)
            {
                SheetStatus = $"waiting for the game's full sheet (now {best.width}x{best.height})";
                return sheetIcons > 0 ? sheet : null;   // the next re-assert looks again
            }
            string folder = IconFolderPath();
            if (!readIconsAgain && ReferenceEquals(best, sheetBase) && sheetScale == Live.SheetScale && string.Equals(folder, sheetFolder, StringComparison.OrdinalIgnoreCase))
                return sheetIcons > 0 ? sheet : null;
            readIconsAgain = false;
            Build(best, folder);
            return sheetIcons > 0 ? sheet : null;
        }

        static List<R.Entry> ReadEntries()
        {
            var list = new List<R.Entry>();
            var atlas = GetMember(layer, "atlas");
            if (!(GetMember(atlas, "atlasEntries") is Array entries) || !(GetMember(atlas, "elementData") is Array data)) return list;
            foreach (var e in entries)
            {
                int index = MemberInt(e, "Index", -1);
                if (index < 0 || index >= data.Length) continue;
                if (!(GetMember(data.GetValue(index), "Uvs") is Vector4 uv)) continue;
                list.Add(new R.Entry { ShortPath = GetMember(e, "ShortPath") as string ?? "", U0 = uv.x, V0 = uv.y, U1 = uv.z, V1 = uv.w });
            }
            return list;
        }

        static void Build(Texture best, string folder)
        {
            IconLines.Clear(); LeftLines.Clear();
            sheetBase = best; sheetScale = Live.SheetScale; sheetFolder = folder;
            int icons = 0;
            Texture2D made = null;
            try
            {
                var entries = ReadEntries();
                if (entries.Count == 0)
                {
                    SheetStatus = "the layer's sheet table could not be read (a game update?): the game's own icons";
                    Plugin.LogOnceWarning("yieldicons:noentries", "[YieldIcons] the sheet's cell table could not be read: the icons keep the game's own pictures.");
                    return;
                }
                var names = new List<string>();
                if (Directory.Exists(folder))
                    foreach (var p in Directory.GetFiles(folder, "*.png")) names.Add(Path.GetFileName(p));
                var placed = R.Place(entries, names, LeftLines);
                if (placed.Count == 0)
                {
                    SheetStatus = Directory.Exists(folder) ? "no icon file in the folder names a yield: the game's own icons" : "the icon folder does not exist yet: the game's own icons";
                    return;
                }

                int w = R.SheetSize(best.width, Live.SheetScale), h = R.SheetSize(best.height, Live.SheetScale);
                bool linear = IsLinear(best);
                var px = ReadPixels(best, w, h, linear);
                if (px == null) { SheetStatus = "the game's sheet could not be copied: the game's own icons"; return; }

                foreach (var pl in placed)
                {
                    if (!R.PixelRect(entries[pl.Entry], w, h, out int x, out int y, out int cw, out int ch))
                    { LeftLines.Add($"{pl.File}: its cell lies outside the sheet"); continue; }
                    var icon = LoadPng(Path.Combine(folder, pl.File), out int iw, out int ih, out string why);
                    if (icon == null) { LeftLines.Add($"{pl.File}: {why}"); continue; }
                    var cell = R.Resample(icon, iw, ih, cw, ch);
                    R.Bleed(cell, cw, ch, 8);
                    if (cell == null || !R.Blit(px, w, h, x, y, cell, cw, ch)) { LeftLines.Add($"{pl.File}: could not be placed"); continue; }
                    IconLines.Add($"{pl.Label}: {pl.File} ({iw}x{ih} -> {cw}x{ch})");
                    icons++;
                }
                if (icons == 0) { SheetStatus = "no icon file could be used: the game's own icons"; return; }

                // Smaller levels when the game's sheet has them: the icons are a few pixels wide from high above the
                // map, and a sheet without levels shimmers there (the unit skins' lesson, UniversalInject.Retexture).
                // Asked of the game's sheet, not assumed. SetPixelData fills the top level; Apply makes the rest.
                bool mips = best.mipmapCount > 1;
                made = new Texture2D(w, h, TextureFormat.RGBA32, mips, linear) { name = "HAF_YieldIconSheet" };
                made.filterMode = best.filterMode; made.wrapMode = best.wrapMode; made.anisoLevel = best.anisoLevel; made.mipMapBias = best.mipMapBias;
                made.SetPixelData(px, 0);
                made.Apply(mips, true);
                SheetStatus = $"{icons} icon(s) of yours on a {w}x{h} sheet (the game's is {best.width}x{best.height})";
                Plugin.Log.LogInfo($"[YieldIcons] sheet {w}x{h}, {made.mipmapCount} level(s) (the game's: {best.width}x{best.height}, {best.mipmapCount} level(s), {(linear ? "linear" : "sRGB")}) with {icons} icon(s) from {folder}"
                    + (LeftLines.Count > 0 ? $"; {LeftLines.Count} file(s) not used" : ""));
                foreach (var l in LeftLines) Plugin.Log.LogWarning("[YieldIcons] not used: " + l);
            }
            catch (Exception ex)
            {
                icons = 0;
                if (made != null) { UnityEngine.Object.Destroy(made); made = null; }
                SheetStatus = "the sheet could not be made: " + ex.Message;
                Plugin.Log.LogError("[YieldIcons] the sheet could not be made, the game's own icons stay: " + ex);
            }
            finally
            {
                // the old sheet goes whatever happened: this Walk rebinds every material before the frame is drawn
                if (sheet != null) UnityEngine.Object.Destroy(sheet);
                sheet = made; sheetIcons = icons;
            }
        }

        // A sheet in linear space has to be copied and rebuilt in linear space, or its colours shift. The game's is
        // sRGB like every albedo; asked, not assumed, because the copy is silent either way.
        static bool IsLinear(Texture t)
        {
            try { return !UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat); }
            catch (Exception) { return false; }
        }

        // The texture's pixels at this size, RGBA rows in the texture's own order. The game's sheet is compressed and
        // not readable, so it goes through a RenderTexture: the shape of the three readbacks in UniversalInject
        // (active target restored FIRST, the pooled target released, the temporary texture destroyed).
        static byte[] ReadPixels(Texture src, int w, int h, bool linear)
        {
            var prev = RenderTexture.active;
            RenderTexture rt = null;
            Texture2D t = null;
            try
            {
                rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
                Graphics.Blit(src, rt);
                RenderTexture.active = rt;
                t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
                t.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                return t.GetRawTextureData();
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[YieldIcons] copy of '" + (src != null ? src.name : "?") + "' failed: " + ex.Message); return null; }
            finally
            {
                RenderTexture.active = prev;
                if (rt != null) RenderTexture.ReleaseTemporary(rt);
                if (t != null) UnityEngine.Object.DestroyImmediate(t);
            }
        }

        static byte[] LoadPng(string path, out int w, out int h, out string why)
        {
            w = h = 0; why = "";
            Texture2D t = null;
            try
            {
                t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!ImageConversion.LoadImage(t, File.ReadAllBytes(path))) { why = "not a picture Unity can read"; return null; }
                w = t.width; h = t.height;
                var c = t.GetPixels32();   // whatever format the loader chose, as RGBA
                var px = new byte[c.Length * 4];
                for (int i = 0; i < c.Length; i++) { px[i * 4] = c[i].r; px[i * 4 + 1] = c[i].g; px[i * 4 + 2] = c[i].b; px[i * 4 + 3] = c[i].a; }
                return px;
            }
            catch (Exception ex) { why = ex.Message; return null; }
            finally { if (t != null) UnityEngine.Object.DestroyImmediate(t); }
        }

        // ---- the export: the game's own cells as files to paint over ----

        internal static void ExportGameIcons()
        {
            try
            {
                if (layer == null) { ExportStatus = "no game loaded: load a game first"; return; }
                var best = GameSheet();
                if (best == null) { ExportStatus = "the game's sheet is not loaded yet"; return; }
                var entries = ReadEntries();
                if (entries.Count == 0) { ExportStatus = "the sheet's cell table could not be read"; return; }
                bool linear = IsLinear(best);
                int w = best.width, h = best.height;
                var px = ReadPixels(best, w, h, linear);
                if (px == null) { ExportStatus = "the game's sheet could not be copied"; return; }
                string dir = Path.Combine(IconFolderPath(), "game");
                Directory.CreateDirectory(dir);
                int n = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (!R.PixelRect(entries[i], w, h, out int x, out int y, out int cw, out int ch)) continue;
                    var cell = R.Crop(px, w, h, x, y, cw, ch);
                    if (cell == null) continue;
                    WritePng(Path.Combine(dir, R.ExportName(entries, i)), cell, cw, ch, linear);
                    n++;
                }
                WritePng(Path.Combine(dir, "_sheet.png"), px, w, h, linear);
                ExportStatus = $"wrote {n} icon(s) and _sheet.png ({w}x{h}) to {dir}";
                Plugin.Log.LogInfo("[YieldIcons] " + ExportStatus);
            }
            catch (Exception ex)
            {
                ExportStatus = "export failed: " + ex.Message;
                Plugin.Log.LogError("[YieldIcons] export: " + ex);
            }
        }

        static void WritePng(string path, byte[] px, int w, int h, bool linear)
        {
            Texture2D t = null;
            try
            {
                t = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
                t.LoadRawTextureData(px);
                File.WriteAllBytes(path, ImageConversion.EncodeToPNG(t));
            }
            finally { if (t != null) UnityEngine.Object.DestroyImmediate(t); }
        }
    }
}
