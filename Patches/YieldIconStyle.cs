// YieldIconStyle.cs — the game side of the yield icon restyle (2026-12-09, docs/Yield-Icons.md).
//
// The rules (names, file format, pixel arithmetic, when a sheet is made again) are in YieldIconRules.cs and are
// tested there. This file only carries them into the running game, and every step of it is a thing that has to be
// SEEN in the game: it cannot be executed outside one.
//
//   1. Find the game's output layer "FeedbacksMeshOutput" in the renderer's own list of layers.
//   2. Walk its render passes' materials (the same three slots the unit retexture and the district albedo use).
//      The first time a material is seen, its own values and its own sheet are kept: that is "the game's look".
//      The game makes these materials as copies of asset materials this file never writes to, so a new copy
//      always holds the game's own values.
//   3. Enabled: write the chosen values, and bind a copy of the game's sheet with the author's pictures in their cells.
//      Not enabled: put back what was kept. Nothing of ours stays on a material.
//   4. Do it again every few frames: the game makes the full-detail copy of a material when yields come on screen
//      and destroys it after 10,000 frames without any, and a new copy is the game's own look again.
//
// Main thread only: Plugin.Update's poll and the dialog. No Harmony hook.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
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
        /// <summary>Set by the plugin each frame from [YieldIcons] YieldIconStyle. False = as if not enabled: what is on the materials is put back.</summary>
        internal static bool Allowed = true;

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
        const float LookAgainAfter = 5f;      // seconds a found layer may be without materials before it is looked for again

        static bool fileRead;
        static bool fileHadProblems;          // the last read left something out: the first Save keeps the file as it was
        static bool dirty;
        static bool readIconsAgain;
        static int frame;

        static UnityEngine.Object layer;
        static bool hadLayer;
        static float nextFindAt, noMaterialsSince;
        static int findTries, loggedLayerId;
        static bool touched;                  // a material carries a value or a sheet of ours
        static int missingMask, statusKey = -1;   // looks the shader does not have, one bit each; what LayerStatus was written for

        static Texture2D sheet;               // ours; null = the game's own (nothing to place, or not made yet)
        static bool made;                     // a sheet was made, or tried, for the inputs below
        static int madeFromWidth, madeFromHeight, madeScale;
        static string madeFolder;
        static string madeStatus = "";        // the Sheet line of that making
        static int sheetGeneration;           // one up at every making: what was painted from our sheet is made again

        sealed class Slot
        {
            public Material Mat;
            public Texture Sheet;             // the game's own
            public float[][] Own;             // the game's own value per Look; null = the shader has no such property
            public bool Ours;
        }

        [SessionScoped(Manual = "YieldIconStyle.Forget empties it when the layer object is lost or stays without materials; Walk drops the entry of a material the game destroyed")]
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
        static FieldInfo managerField;
        static bool managerFieldLooked;

        // ---- the dialog's side ----

        internal static void Changed() { dirty = true; Unsaved = true; }
        internal static void ReadIconsAgain() { readIconsAgain = true; dirty = true; }
        internal static string FilePath => Path.Combine(Paths.ConfigPath, R.FileName);
        static bool On => Live.Enabled && Allowed;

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

        /// <summary>True when the layer's materials were read and their shader has no such property: the row does nothing.</summary>
        internal static bool Missing(int look) => (missingMask & (1 << look)) != 0;

        internal static void ReadFile()
        {
            fileRead = true;
            fileHadProblems = false;
            var problems = new List<string>();
            try
            {
                string path = FilePath;
                if (!File.Exists(path)) { Live = new R.Settings(); FileStatus = "no " + R.FileName + " yet: the game's own look"; }
                else
                {
                    Live = R.Parse(YieldIconFile.Read(path), problems);
                    fileHadProblems = problems.Count > 0;
                    FileStatus = problems.Count == 0 ? "read " + R.FileName : R.FileName + ": " + string.Join("; ", problems);
                    foreach (var p in problems) Plugin.Log.LogWarning($"[YieldIcons] {R.FileName}: {p}");
                    Plugin.Log.LogInfo($"[YieldIcons] {R.FileName}: {(Live.Enabled ? "on" : "off")}, {Live.Look.Count} look value(s), sheet x{Live.SheetScale}");
                }
            }
            catch (Exception ex)
            {
                Live = new R.Settings();
                fileHadProblems = true;   // unread, not absent: Save must not be the end of it
                FileStatus = R.FileName + " could not be read: " + ex.Message;
                Plugin.Log.LogError($"[YieldIcons] {R.FileName} could not be read, the game's own look is used: " + ex);
            }
            Unsaved = false; dirty = true; readIconsAgain = true;
        }

        internal static void SaveFile()
        {
            try
            {
                // A file that was read with something left out (a typo, an entry of a newer HAF) is kept beside the
                // new one: Save writes only what was understood, and the author's own text would be gone.
                string kept = "";
                if (YieldIconFile.Save(FilePath, R.ToJson(Live), fileHadProblems))
                {
                    kept = "; the file as it was is " + R.FileName + ".bak";
                }
                fileHadProblems = false;
                Unsaved = false;
                FileStatus = "saved " + R.FileName + kept;
                Plugin.Log.LogInfo("[YieldIcons] saved " + FilePath + kept);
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
            if (!Allowed && !touched) return;   // switched off in the config and nothing of ours in the game: not even the file is read
            if (!fileRead) ReadFile();
            if (!On && !touched && !DialogOpen) { dirty = false; return; }   // nothing of ours in the game and nobody looking
            frame++;
            if (!dirty && (frame % ReassertFrames) != 0) return;
            if (!FindLayer()) return;   // dirty stays: applied as soon as the layer is there
            // dirty goes whatever Walk does: a Walk that throws would otherwise run again every frame. The poll
            // logs the error once; the dialog says it here. The re-assert tries again 15 frames on.
            try { Walk(); }
            catch (Exception ex) { LayerStatus = "stopped by an error, see the BepInEx log: " + ex.Message; statusKey = -1; throw; }
            finally { dirty = false; }
        }

        // The game's AnimationManager, without asking for it. Its public Instance getter LOADS the manager when it is
        // not there yet (the main menu), and this poll runs once a second: the static field behind the getter is
        // read instead, which is null until the game itself made it.
        static object Manager()
        {
            if (!managerFieldLooked)
            {
                managerFieldLooked = true;
                var t = GameBinding.AnimationManager;
                managerField = t != null ? AccessTools.Field(t, "instance") : null;
                if (managerField == null)
                    Plugin.LogOnceWarning("yieldicons:nomanager", "[YieldIcons] the game's AnimationManager could not be read (a game update?): the yield icons keep the game's own look.");
            }
            return managerField?.GetValue(null);
        }

        static bool FindLayer()
        {
            if (layer != null) return true;   // UnityEngine.Object's own test: false once the game destroyed it
            if (hadLayer) Forget();
            float now = Time.realtimeSinceStartup;
            if (now < nextFindAt) return false;
            nextFindAt = now + FindEverySeconds;

            var mgr = Manager();
            if (managerField == null) { LayerStatus = "the game's AnimationManager could not be read (a game update?)"; return false; }
            // No manager, or a manager without its renderer: the main menu and the loading screen. Not a fault.
            var renderer = mgr != null ? GetMember(mgr, "FxComponentRenderer") : null;
            if (renderer == null) { LayerStatus = "no game loaded"; return false; }
            if (!(GetMember(renderer, "fxOutputLayers") is Array layers))
            {
                LayerStatus = "the renderer's list of layers could not be read (a game update?)";
                Plugin.LogOnceWarning("yieldicons:nolayers", "[YieldIcons] the renderer's list of output layers could not be read: the yield icons keep the game's own look.");
                return false;
            }
            string where = "the renderer's list";
            foreach (var l in layers)
                if (l is UnityEngine.Object o && o != null && o.name == R.LayerName) { layer = o; break; }
            // The list read above is the one the yields' layer registers in (FxComponentFIMS asks the same manager
            // for its renderer). Should a game update move it, it is still a loaded object: every fifth try looks
            // among all loaded layers by name. That walk is slow (every loaded object of the type), which is why
            // it is not the first way, and it runs only with a game loaded.
            if (layer == null && (++findTries % ScanEveryTries) == 0 && GameBinding.FxOutputLayer != null)
            {
                where = "all loaded layers";
                foreach (var o in Resources.FindObjectsOfTypeAll(GameBinding.FxOutputLayer))
                    if (o != null && o.name == R.LayerName) { layer = o; break; }
            }
            if (layer == null) { LayerStatus = $"the layer '{R.LayerName}' is not loaded yet ({layers.Length} layers)"; return false; }
            hadLayer = true; findTries = 0; noMaterialsSince = 0f; statusKey = -1;
            int id = layer.GetInstanceID();
            if (id != loggedLayerId) { loggedLayerId = id; Plugin.Log.LogInfo($"[YieldIcons] found the layer '{R.LayerName}' in {where}"); }
            return true;
        }

        // The layer object is gone (the session ended) or stayed without materials: everything read from it is stale.
        static void Forget()
        {
            hadLayer = false; layer = null; touched = false;
            slots.Clear();
            if (sheet != null) UnityEngine.Object.Destroy(sheet);
            sheet = null; made = false; madeStatus = "";
            missingMask = 0; statusKey = -1; noMaterialsSince = 0f;
            SheetStatus = ""; IconLines.Clear(); LeftLines.Clear();
            LayerStatus = "no game loaded";
            YieldIconClusters.SessionLost();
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
            if (mats.Count == 0)
            {
                // The game unloads a layer's materials and keeps the layer object. A layer that stays without them
                // may be one the game no longer draws (a second load in one process): after a few seconds it is
                // looked for again, in the renderer's list first.
                float now = Time.realtimeSinceStartup;
                if (noMaterialsSince <= 0f) noMaterialsSince = now;
                LayerStatus = "layer found, its materials are not loaded yet"; statusKey = -1;
                if (now - noMaterialsSince > LookAgainAfter) { Forget(); LayerStatus = "the layer has no materials: looking for it again"; }
                return;
            }
            noMaterialsSince = 0f;

            // keep the game's own values of every material not seen before
            int mask = 0;
            foreach (var m in mats)
            {
                int id = m.GetInstanceID();
                if (!slots.TryGetValue(id, out var s) || !ReferenceEquals(s.Mat, m)) slots[id] = s = Capture(m);
                for (int i = 0; i < s.Own.Length; i++) if (s.Own[i] == null) mask |= 1 << i;
            }
            if (slots.Count > mats.Count)
            {
                dead.Clear();
                foreach (var kv in slots) if (kv.Value.Mat == null) dead.Add(kv.Key);   // destroyed by the game
                foreach (var id in dead) slots.Remove(id);
            }
            missingMask = mask;
            int key = mats.Count * 0x10000 + mask;
            if (key != statusKey)
            {
                statusKey = key;
                string names = "";
                for (int i = 0; i < R.Looks.Length; i++) if ((mask & (1 << i)) != 0) names += (names.Length > 0 ? ", " : "") + R.Looks[i].Property;
                LayerStatus = $"layer found, {mats.Count} material(s)" + (mask != 0 ? "; not on the game's shader (a game update?): " + names : "");
                if (mask != 0) Plugin.LogOnceWarning("yieldicons:missing:" + mask, "[YieldIcons] not on the layer's shader, so these do nothing: " + names);
            }

            bool on = On;
            Texture2D ours = on ? EnsureSheet() : null;
            if (!on) SheetStatus = Allowed ? "off: the game's own icons" : "switched off in the config file: the game's own icons";
            bool any = false;
            foreach (var m in mats)
            {
                var s = slots[m.GetInstanceID()];
                if (on) Apply(m, s, ours);
                else if (s.Ours) Restore(m, s);
                any |= s.Ours;
            }
            // small amounts as icons: after the sheet and the materials above, which it paints from
            YieldIconClusters.Step(layer, on);
            touched = any || YieldIconClusters.Active;
        }

        static Slot Capture(Material m)
        {
            var s = new Slot { Mat = m, Own = new float[R.Looks.Length][] };
            for (int i = 0; i < R.Looks.Length; i++)
                if (m.HasProperty(lookIds[i])) s.Own[i] = Read(m, i);
            if (m.HasProperty(sheetId))
            {
                var t = m.GetTexture(sheetId);
                // Never keep our own sheet as "the game's". It cannot be on a material not seen before (the game
                // copies from its assets); should it be, the game's sheet of another material stands in.
                s.Sheet = t != null && ReferenceEquals(t, sheet) ? GameSheet(out _) : t;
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

        // The largest sheet the layer's live materials hold, and the width of the smallest: the game's small
        // stand-in and its full sheet are on two materials while yields are drawn.
        static Texture GameSheet(out int smallestWidth)
        {
            Texture best = null;
            smallestWidth = 0;
            foreach (var s in slots.Values)
            {
                if (s.Mat == null || s.Sheet == null) continue;
                if (Area(s.Sheet) > Area(best)) best = s.Sheet;
                if (smallestWidth == 0 || s.Sheet.width < smallestWidth) smallestWidth = s.Sheet.width;
            }
            return best;
        }

        // Our sheet for the current settings, or null = the game's own (no icon files, or nothing to make one from yet).
        static Texture2D EnsureSheet()
        {
            var best = GameSheet(out int smallest);
            if (best == null) { SheetStatus = "the layer's materials hold no sheet yet"; return sheet; }
            string folder = IconFolderPath();
            bool wanted = R.NeedsBuild(readIconsAgain, made, madeFromWidth, madeFromHeight, madeScale, madeFolder, best.width, best.height, Live.SheetScale, folder);
            if (!R.IsFullSheet(best.width, smallest))
            {
                // Only the stand-in is loaded: the game loads its full sheet when yields come on screen. Nothing is
                // made from the stand-in (its cells are 8 px); a sheet made earlier stays as it is.
                SheetStatus = !wanted ? madeStatus
                    : $"waiting for the game's full sheet (it holds a {best.width}x{best.height} stand-in until yields show on the map)" + (sheet != null ? "; the sheet made before stays until then" : "");
                return sheet;
            }
            if (!wanted) { SheetStatus = madeStatus; return sheet; }
            readIconsAgain = false;
            Build(best, folder);
            return sheet;
        }

        /// <summary>
        /// The picture the map's yield icons are drawn from now: our sheet when one is made, else the game's.
        /// <paramref name="full"/> is false while the game holds only its small stand-in.
        /// </summary>
        internal static Texture IconSource(out bool full, out int generation)
        {
            generation = sheetGeneration;
            if (sheet != null) { full = true; return sheet; }
            var best = GameSheet(out int smallest);
            full = best != null && R.IsFullSheet(best.width, smallest);
            return best;
        }

        internal static List<R.Entry> ReadEntries()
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

        // Makes our sheet from the game's full one, or leaves `sheet` null when there is nothing to place. Every
        // exit records what it was made from and its Sheet line, so the same inputs are not tried again each walk.
        static void Build(Texture best, string folder)
        {
            IconLines.Clear(); LeftLines.Clear();
            made = true; madeFromWidth = best.width; madeFromHeight = best.height; madeScale = Live.SheetScale; madeFolder = folder;
            Texture2D result = null;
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
                    SheetStatus = !Directory.Exists(folder) ? "the icon folder does not exist yet: the game's own icons"
                        : names.Count == 0 ? "no PNG file in the icon folder: the game's own icons"
                        : "no PNG file in the icon folder names a yield or a sheet cell: the game's own icons";
                    return;
                }

                int w = R.SheetSize(best.width, Live.SheetScale), h = R.SheetSize(best.height, Live.SheetScale);
                bool linear = IsLinear(best);
                var px = ReadPixels(best, w, h, linear);
                if (px == null) { SheetStatus = "the game's sheet could not be copied: the game's own icons"; return; }

                int icons = 0;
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

                // No smaller levels: the game's shader reads the sheet at its full size only (level 0, six taps a
                // pixel, read from its disassembly), so a chain of them would be memory nothing reads.
                result = new Texture2D(w, h, TextureFormat.RGBA32, false, linear) { name = "HAF_YieldIconSheet" };
                result.filterMode = best.filterMode; result.wrapMode = best.wrapMode; result.anisoLevel = best.anisoLevel;
                result.LoadRawTextureData(px);
                result.Apply(false, true);
                SheetStatus = $"{icons} icon(s) of yours on a {w}x{h} sheet (the game's is {best.width}x{best.height})";
                Plugin.Log.LogInfo($"[YieldIcons] sheet {w}x{h} (the game's: {best.width}x{best.height}, {(linear ? "linear" : "sRGB")}) with {icons} icon(s) from {folder}");
            }
            catch (Exception ex)
            {
                if (result != null) { UnityEngine.Object.Destroy(result); result = null; }
                SheetStatus = "the sheet could not be made: " + ex.Message;
                Plugin.Log.LogError("[YieldIcons] the sheet could not be made, the game's own icons stay: " + ex);
            }
            finally
            {
                // the old sheet goes whatever happened: this Walk rebinds every material before the frame is drawn
                if (sheet != null) UnityEngine.Object.Destroy(sheet);
                sheet = result;
                sheetGeneration++;
                madeStatus = SheetStatus;
                foreach (var l in LeftLines) Plugin.Log.LogWarning("[YieldIcons] not used: " + l);
            }
        }

        // A sheet in linear space has to be copied and rebuilt in linear space, or its colours shift. The game's is
        // sRGB like every albedo; asked, not assumed, because the copy is silent either way.
        internal static bool IsLinear(Texture t)
        {
            try { return !UnityEngine.Experimental.Rendering.GraphicsFormatUtility.IsSRGBFormat(t.graphicsFormat); }
            catch (Exception) { return false; }
        }

        // The texture's pixels at this size, RGBA rows in the texture's own order. The game's sheet is compressed and
        // not readable, so it goes through a RenderTexture: the shape of the three readbacks in UniversalInject
        // (active target restored FIRST, the pooled target released, the temporary texture destroyed).
        internal static byte[] ReadPixels(Texture src, int w, int h, bool linear)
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
                var best = GameSheet(out int smallest);
                if (best == null) { ExportStatus = "the game's sheet is not loaded yet"; return; }
                // The stand-in's cells are 8 px: nothing to paint over. The game loads the full sheet for as long
                // as yields are drawn, so the way to it is to show them.
                if (!R.IsFullSheet(best.width, smallest))
                {
                    ExportStatus = $"nothing written: the game holds only a {best.width}x{best.height} stand-in of its sheet now. Show the yields on the map, then export again.";
                    return;
                }
                var entries = ReadEntries();
                if (entries.Count == 0) { ExportStatus = "the sheet's cell table could not be read"; return; }
                bool linear = IsLinear(best);
                int w = best.width, h = best.height;
                var px = ReadPixels(best, w, h, linear);
                if (px == null) { ExportStatus = "the game's sheet could not be copied"; return; }
                string dir = Path.Combine(IconFolderPath(), "game");
                Directory.CreateDirectory(dir);
                int n = 0, skipped = 0;
                for (int i = 0; i < entries.Count; i++)
                {
                    byte[] cell = R.PixelRect(entries[i], w, h, out int x, out int y, out int cw, out int ch) ? R.Crop(px, w, h, x, y, cw, ch) : null;
                    if (cell == null) { skipped++; continue; }
                    WritePng(Path.Combine(dir, R.ExportName(entries, i)), cell, cw, ch, linear);
                    n++;
                }
                WritePng(Path.Combine(dir, "_sheet.png"), px, w, h, linear);
                ExportStatus = $"wrote {n} icon(s) and _sheet.png ({w}x{h}) to {dir}" + (skipped > 0 ? $"; {skipped} cell(s) of the table lie outside the sheet and were left out" : "");
                Plugin.Log.LogInfo("[YieldIcons] " + ExportStatus);
            }
            catch (Exception ex)
            {
                ExportStatus = "export stopped part way (files written so far stay): " + ex.Message;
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
