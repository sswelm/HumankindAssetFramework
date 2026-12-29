// YieldIconClusters.cs — the game side of "small amounts as icons" (2026-12-10, docs/Yield-Icons.md).
//
// The rules (which slot becomes which type, where the icons sit in a cell, the pixel work) are in
// YieldClusterRules.cs and are tested there. This file carries them into the running game. The hook and the cell
// table and session guards run against the game's own assemblies in tools/yield_cluster_drill.sh. Creating and
// registering the layer, swapping its type buffer and binding its materials still need the running game.
//
//   1. The icons: for each yield the author's PNG when the icon folder has one, else the game's own glyph, cut once
//      from the game's full sheet and kept (the game drops that sheet when its own layer has drawn nothing for a while).
//   2. Our sheet: one cell per yield and amount (7 x 5), each painted with that many copies of the yield's icon.
//   3. Our layer: a copy of the game's "FeedbacksMeshOutput" with only its icon pass, so what it draws has no disc
//      and no number, and with a cell table of its own. Added to the renderer the way the game adds a layer
//      (GetLayerIndexAddItIFN), which also gives its cells their places in the game's shared table of cells. It
//      belongs to one renderer object and is kept for as long as that renderer holds it.
//   4. The type table: FxComponentFIMS holds one row per icon type (which layer, which cell). Ours is the game's
//      rows followed by 42 more that point at our layer and our cells. It replaces the game's buffer; the game's own
//      rows are the same in it, so nothing changes for a type the game sends. It stays in place when the feature is
//      switched off (the game's own buffer was released): rows nobody sends a type for.
//   5. The recode: a prefix on FxComponentFIMS.SetTileEncodedContent sends a recoded COPY of what the game
//      packed. The game's own array is never written, so switching this off is sending that array as it is.
//   6. HAF's shader (level 3, when ticked): our layer's material is given HAF's own shader in place of the
//      game's (YieldIconShader.cs). It stands the icons up and writes an amount over its icon, so the recode
//      then sends the larger amounts to our layer as well. It is on the material before any tile is recoded
//      for it, and the tiles are sent again without those amounts before it comes off.
//
// One fact carries the safety of all of it: recodedOnGpu, set by the hook itself. Whenever the layer or the table
// the recoded tiles need is in doubt, the game's own tiles are sent first.
//
// Main thread only: YieldIconStyle.Tick (Plugin.Update's poll) and the hook, which the game calls from its
// presentation code on the main thread (it ends in ComputeBuffer.SetData).

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;
using static HumankindAssetFramework.UniversalInject;   // GetMember, MemberInt, MemberBool
using C = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework
{
    internal static class YieldIconClusters
    {
        /// <summary>The dialog's line.</summary>
        internal static string Status = "";
        /// <summary>True while the hook recodes what the game sends.</summary>
        internal static bool Active;
        /// <summary>The dialog's line about HAF's shader.</summary>
        internal static string ShaderStatus = "";

        const string LayerName = R.LayerName + "_HAFClusters";
        const string IconPassKeyword = "ICON";
        const float RepaintAfter = 0.15f;      // seconds the sliders rest before the sheet is painted again
        const int MaxRebinds = 4;              // in RebindWindow seconds: more is a binding that does not hold
        const float RebindWindow = 30f;

        // ---- the binding to one yield renderer object (a game session) ----
        static UnityEngine.Object fims;        // the game's FxComponentFIMS
        static object controller;              // the game's PresentationFimsController
        static object ourBuffer;               // the type table in the game's field
        [SessionScoped(Manual = "YieldIconClusters.Unbind: the type table's rows of the yield renderer object that is gone")]
        static Array ourRows;
        static int baseTypes;                  // the game's own rows
        static int atlasLoadIndex = -1;
        static bool recodedOnGpu;              // the last tiles this renderer was sent were recoded: set by the hook only
        static string failed;                  // not tried again until the box is ticked anew or a new game is loaded
        static int pushedMax;
        static bool pushedNumbers;             // the tiles were recoded for HAF's shader: larger amounts on our layer too
        static int lastChanged, lastTiles;
        static int rebinds;
        static float rebindsSince;

        // ---- our layer: belongs to one renderer object ----
        static UnityEngine.Object clone;
        /// <summary>HAF's own layer for icon clusters, or null: drawn in the game's icon pass (CameraIconTurn turns it with the map).</summary>
        internal static UnityEngine.Object Layer => clone;
        static object cloneRenderer;
        static int cloneIndex = -1;

        // ---- the icons and our sheet: kept across sessions, the pictures are the same ----
        [ProcessLived("the game's own seven glyphs, cut once from its full sheet: they do not change while the game runs")]
        static byte[][] gameIcons;
        [ProcessLived("widths of the glyphs above")]
        static int[] gameWidths;
        [ProcessLived("heights of the glyphs above")]
        static int[] gameHeights;
        static bool gameLinear;
        [ProcessLived("the seven pictures the sheet is painted from (an author's PNG or the game's glyph): replaced whole when the files are read again")]
        static byte[][] icons;
        [ProcessLived("widths of the pictures above, replaced with them")]
        static int[] iconWidths;
        [ProcessLived("heights of the pictures above, replaced with them")]
        static int[] iconHeights;
        static string iconsKey;
        static int iconsVersion;
        static string iconsLine = "";
        static Texture2D sheet;
        static string sheetKey = "", wantedKey = "";
        static bool sheetShader;              // the sheet in use includes the large icons
        static float wantedSince;
        static string sheetLine = "";
        static bool sheetLogged;

        [SessionScoped(Manual = "YieldIconClusters.Sweep: a layer of a renderer that is gone, destroyed once that renderer has unloaded it")]
        static readonly List<UnityEngine.Object> retired = new List<UnityEngine.Object>();
        [ProcessLived("scratch of the hook: the tiles' words, sized to the map")]
        static int[] words;
        [ProcessLived("scratch of the hook: the recoded tiles in the game's own element type, sized to the map")]
        static Array recoded;
        [ProcessLived("one-argument scratch for MethodInfo.Invoke")]
        static readonly object[] oneArg = new object[1];
        [ProcessLived("literal field-name table: the material slots of one render pass")]
        static readonly string[] MatFields = { "currentRenderMaterial", "runTimeRenderMaterial", "highResRunTimeRenderMaterial" };
        [ProcessLived("literal field-name table: the full-detail material references a private layer does without")]
        static readonly string[] GuidFields = { "midResMaterialGuid", "highResMaterialGuid" };

        static int sheetId, iconSizeId, iconAltitudeId, standId, numberId, digitBoxId, digitsId, markId;
        static bool idsLooked;
        [ProcessLived("the ten digits' places on our sheet, as the shader is given them: the sheet's layout is fixed")]
        static Vector4[] digitPlaces;
        static string shaderLine = "";

        // ---- reflection, looked up once ----
        static bool bound, bindable;
        static FieldInfo rootField, tableField, rowsField, contentField;
        static MethodInfo setContent, contentSetData, addLayer, getAssetIndex;

        static bool Bind()
        {
            if (bound) return bindable;
            bound = true;
            var root = GameBinding.PresentationRoot;
            var f = GameBinding.FxComponentFIMS;
            if (root == null || f == null) return false;
            rootField = AccessTools.Field(root, "PresentationFimsController");
            tableField = AccessTools.Field(f, "fimsiEvolverMaterialInfoBuffer");
            rowsField = AccessTools.Field(f, "fimsiEvolverMaterialBufferContent");
            contentField = AccessTools.Field(f, "contentBuffer");
            setContent = AccessTools.Method(f, "SetTileEncodedContent");
            if (contentField != null && setContent != null)
            {
                var ps = setContent.GetParameters();
                if (ps.Length == 1 && ps[0].ParameterType.IsArray)
                    contentSetData = contentField.FieldType.GetMethod("SetData", new[] { ps[0].ParameterType });
            }
            bindable = rootField != null && tableField != null && rowsField != null && contentField != null && setContent != null && contentSetData != null;
            return bindable;
        }

        // ---- the poll: called by YieldIconStyle.Walk with the game's layer in hand ----

        internal static void Step(UnityEngine.Object gameLayer, bool restyleOn)
        {
            var s = YieldIconStyle.Live.Clusters;
            bool want = restyleOn && s.Enabled;
            try
            {
                Sweep();
                if (!want)
                {
                    Stop();
                    failed = null; rebinds = 0;
                    Status = !s.Enabled ? "off: every amount keeps its number" : "off with the restyle";
                    ShaderStatus = "";
                    return;
                }
                ShaderStatus = "";     // said anew at the end of a walk that got there: a walk that stops early says nothing of the shader
                if (!Bind()) { Fail("the game's yield renderer could not be read (a game update?)"); return; }
                if (!FindSession()) return;
                if (failed != null) { Status = failed; return; }
                if (!EnsureIcons()) return;
                if (!PrepareShaderChange(s)) return;
                if (!EnsureSheet(s)) return;
                if (!EnsureLayer(gameLayer)) return;
                int max = s.Max < 1 ? 1 : s.Max > C.MaxCount ? C.MaxCount : s.Max;
                bool numbers = AssertMaterials(gameLayer, s);
                if (!Active || pushedMax != max || pushedNumbers != numbers)
                {
                    pushedMax = max; pushedNumbers = numbers;
                    Active = true;
                    bool sent = Push();
                    // The hook says so itself when it recoded. Tiles sent and not recoded: the hook is not on the game's method.
                    if (sent && !recodedOnGpu) { Fail("the recode hook is not in place (the plugin's start-up lines in the BepInEx log name a hook that patched nothing)"); return; }
                    Plugin.Log.LogInfo(sent
                        ? $"[YieldIcons] clusters on: amounts 1 to {max} as icons, {lastChanged} yield(s) on the whole map recoded; layer {cloneIndex}, types {baseTypes} to {baseTypes + C.TypeCount - 1}"
                        : $"[YieldIcons] clusters on: amounts 1 to {max} as icons from the game's next yield update; layer {cloneIndex}, types {baseTypes} to {baseTypes + C.TypeCount - 1}");
                }
                Status = $"on: amounts 1 to {max} as icons ({lastChanged} on the whole map now{(pushedNumbers ? ", the larger amounts included" : "")}). {iconsLine} {sheetLine}";
                ShaderStatus = shaderLine;
            }
            catch (Exception ex)
            {
                Fail("stopped by an error, see the BepInEx log: " + (ex.InnerException ?? ex).Message);
                Plugin.Log.LogError("[YieldIcons] clusters: " + ex);
            }
        }

        // Before repainting OR swapping a material: retain everything the current upload needs until it
        // has been replaced. A missing controller array or GPU buffer is a wait, not a successful downgrade.
        static bool PrepareShaderChange(C.Settings s)
        {
            if (!pushedNumbers || !recodedOnGpu || (s.Shader && YieldIconShader.Ready(out _))) return true;
            pushedNumbers = false;
            if (Push()) return true;
            pushedNumbers = true;
            Status = "waiting for the game's yield upload before switching the shader off";
            ShaderStatus = "HAF's shader is still drawing the previous upload";
            return false;
        }

        static void Fail(string why)
        {
            Stop();
            failed = why + ". Every amount keeps its number; untick and tick the box to try again.";
            Status = failed;
            Plugin.LogOnceWarning("yieldclusters:" + why, "[YieldIcons] clusters: " + why);
        }

        // Recode off, and the game's own array sent as it is when the renderer holds recoded tiles. Never throws.
        static void Stop()
        {
            bool was = Active || recodedOnGpu;
            Active = false;
            if (recodedOnGpu)
            {
                try { Push(); }
                catch (Exception ex) { Plugin.LogOnceWarning("yieldclusters:stop", "[YieldIcons] clusters: the game's own yields could not be sent back, they return with the game's next yield update: " + (ex.InnerException ?? ex).Message); }
            }
            if (was) Plugin.Log.LogInfo("[YieldIcons] clusters off: the game's own types again");
        }

        /// <summary>
        /// The restyle lost the game's layer (YieldIconStyle.Forget) and stops calling Step: the game's own tiles go
        /// back. What is bound stays as it is and is looked at again when Step is called again.
        /// </summary>
        internal static void LayerLost() { Stop(); }

        // Another yield renderer object, or none: what was bound to the old one went with it.
        static void Unbind()
        {
            Active = false; recodedOnGpu = false;
            fims = null; controller = null; ourBuffer = null; ourRows = null; baseTypes = 0; atlasLoadIndex = -1;
            failed = null; pushedMax = 0; pushedNumbers = false; rebinds = 0; lastChanged = 0; lastTiles = 0;
        }

        // A layer the renderer still holds is not destroyed under it: its own unload reads the object.
        static void Sweep()
        {
            for (int i = retired.Count - 1; i >= 0; i--)
            {
                var o = retired[i];
                if (o == null) { retired.RemoveAt(i); continue; }
                if (MemberBool(o, "Loaded", false)) continue;
                UnityEngine.Object.Destroy(o);
                retired.RemoveAt(i);
            }
        }

        static bool FindSession()
        {
            var ctrl = rootField.GetValue(null);
            var f = ctrl != null ? GetMember(ctrl, "fimsRenderer") as UnityEngine.Object : null;
            if (f == null)
            {
                // A destroyed Unity wrapper still carries the old session's failure and table references.
                if (!ReferenceEquals(fims, null)) Unbind();
                Status = "no game loaded";
                return false;
            }
            if (!ReferenceEquals(f, fims)) { Unbind(); fims = f; }
            controller = ctrl;
            // These can disappear while the component survives a reload. Stop before returning a waiting
            // status, otherwise subsequent game uploads still receive types for a layer that is unavailable.
            if (GetMember(fims, "textureAtlasManager") == null || GetMember(fims, "fxComponentRenderer") == null)
            {
                Stop();
                Status = "the game's yield renderer is not loaded yet";
                return false;
            }
            return true;
        }

        // ---- 1. the icons ----

        static bool EnsureIcons()
        {
            string folder = YieldIconStyle.IconFolderPath();
            string key = YieldIconStyle.IconRequest + "|" + folder;
            if (icons != null && key == iconsKey) return true;

            var entries = YieldIconStyle.ReadEntries();
            if (entries.Count == 0) { Fail("the game's cell table could not be read (a game update?)"); return false; }
            var names = new List<string>();
            if (Directory.Exists(folder))
                foreach (var p in Directory.GetFiles(folder, "*.png")) names.Add(Path.GetFileName(p));
            var files = C.YieldFiles(entries, names);

            var read = new byte[C.Yields][];
            var widths = new int[C.Yields]; var heights = new int[C.Yields];
            int mine = 0; string unread = "";
            for (int t = 0; t < C.Yields; t++)
            {
                if (files[t] == null) continue;
                read[t] = YieldIconStyle.LoadPng(Path.Combine(folder, files[t]), out widths[t], out heights[t], out string why);
                if (read[t] != null) mine++;
                else unread += (unread.Length > 0 ? ", " : "") + files[t] + " (" + why + ")";
            }
            if (mine < C.Yields)
            {
                // The game's own glyphs for the rest. Cut once and kept: the game drops its full sheet when its own
                // layer has drawn nothing for a while, which is what happens once every amount in view is a cluster.
                if (gameIcons == null)
                {
                    var full = YieldIconStyle.GameFullSheet();
                    if (full == null) return WaitForGameIcons();
                    if (!ReadGameIcons(full, entries)) return false;
                }
                for (int t = 0; t < C.Yields; t++)
                    if (read[t] == null) { read[t] = gameIcons[t]; widths[t] = gameWidths[t]; heights[t] = gameHeights[t]; }
            }
            icons = read; iconWidths = widths; iconHeights = heights; iconsKey = key; iconsVersion++;
            iconsLine = mine == 0 ? "The game's own icons." : mine == C.Yields ? "Your seven pictures." : $"{mine} of your pictures, the game's for the rest.";
            if (unread.Length > 0) { iconsLine += " Not readable: " + unread + "."; Plugin.Log.LogWarning("[YieldIcons] clusters: not readable, the game's icon is used: " + unread); }
            Plugin.Log.LogInfo($"[YieldIcons] cluster icons: {mine} from {folder}, {C.Yields - mine} of the game's");
            return true;
        }

        // Let the game's layer draw while its glyphs are needed. Keeping the old clusters active can keep
        // that layer idle forever, so its full sheet would never load after custom PNGs were removed.
        static bool WaitForGameIcons()
        {
            Stop();
            Status = "waiting for the game's full icon sheet: show the yields on the map";
            return false;
        }

        static bool ReadGameIcons(Texture full, List<R.Entry> entries)
        {
            bool linear = YieldIconStyle.IsLinear(full);
            int w = full.width, h = full.height;
            var px = YieldIconStyle.ReadPixels(full, w, h, linear);
            if (px == null) { Fail("the game's icon sheet could not be copied"); return false; }
            var read = new byte[C.Yields][];
            var widths = new int[C.Yields]; var heights = new int[C.Yields];
            for (int t = 0; t < C.Yields; t++)
            {
                int e = R.FindEntry(entries, C.SheetName(t));
                if (e >= 0 && R.PixelRect(entries[e], w, h, out int x, out int y, out widths[t], out heights[t])) read[t] = R.Crop(px, w, h, x, y, widths[t], heights[t]);
                if (read[t] == null) { Fail($"the game's sheet has no icon for {C.TypeNames[t]} (a game update?)"); return false; }
            }
            gameIcons = read; gameWidths = widths; gameHeights = heights; gameLinear = linear;
            Plugin.Log.LogInfo($"[YieldIcons] the game's seven yield glyphs read from '{full.name}' {w}x{h}");
            return true;
        }

        // ---- 2. our sheet ----

        static bool EnsureSheet(C.Settings s)
        {
            string key = C.SheetKey(s, iconsVersion);
            if (sheet != null && key == sheetKey) return true;
            if (sheet != null && sheetShader == s.Shader)
            {
                // A slider being dragged asks for another sheet every frame. The one in use stays until the
                // sliders have rested; the walk that follows (15 frames at most) paints the new one.
                // A shader toggle cannot wait: enabling it sends types whose large-icon cells must exist.
                float now = Time.realtimeSinceStartup;
                if (key != wantedKey) { wantedKey = key; wantedSince = now; }
                if (now - wantedSince < RepaintAfter) return true;
            }

            var started = System.Diagnostics.Stopwatch.StartNew();
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            var buf = C.PaintSheet(icons, iconWidths, iconHeights, s, out int unscaled);
            if (buf == null) { Fail($"the icon of {(unscaled >= 0 ? C.TypeNames[unscaled] : "a yield")} could not be scaled"); return false; }
            var made = new Texture2D(C.SheetPx, C.SheetPx, TextureFormat.RGBA32, false, gameIcons != null && gameLinear) { name = "HAF_YieldClusterSheet" };
            made.filterMode = FilterMode.Bilinear; made.wrapMode = TextureWrapMode.Clamp;
            made.LoadRawTextureData(buf);
            made.Apply(false, true);
            if (sheet != null) UnityEngine.Object.Destroy(sheet);   // AssertMaterials binds the new one before the frame is drawn
            sheet = made; sheetKey = key; wantedKey = key;
            sheetShader = s.Shader;
            sheetLine = $"Icons {iconPx} px, rim {rimPx} px, in {C.CellPx} px cells.";
            string line = $"[YieldIcons] cluster sheet {C.SheetPx}x{C.SheetPx} painted in {started.ElapsedMilliseconds} ms (icon {iconPx} px, rim {rimPx} px)";
            if (!sheetLogged) { sheetLogged = true; Plugin.Log.LogInfo(line); } else Plugin.Diag(line);   // every slider rest paints one
            return true;
        }

        // ---- 3 and 4. our layer and the type table ----

        static bool EnsureLayer(UnityEngine.Object gameLayer)
        {
            var manager = GetMember(fims, "textureAtlasManager");
            var renderer = GetMember(fims, "fxComponentRenderer");
            if (manager == null || renderer == null) { Stop(); Status = "the game's yield renderer is not loaded yet"; return false; }

            bool layerHolds = clone != null && ReferenceEquals(cloneRenderer, renderer) && cloneIndex >= 0
                              && MemberBool(clone, "Loaded", false) && MemberInt(clone, "LayerIndex", -1) == cloneIndex;
            bool tableHolds = ourBuffer != null && ReferenceEquals(tableField.GetValue(fims), ourBuffer)
                              && MemberInt(manager, "LoadIndex", -2) == atlasLoadIndex;
            if (layerHolds && tableHolds) return true;

            // What the recoded tiles need is stale. The recode stops here; the new binding follows in this same call
            // and Step sends the tiles again after it. Should it not come about, the game's own tiles go back: here
            // for a plain "not yet", in Fail for a refusal, in Step's catch for a throw.
            Active = false;
            float now = Time.realtimeSinceStartup;
            if (rebinds == 0 || now - rebindsSince > RebindWindow) { rebinds = 0; rebindsSince = now; }
            if (++rebinds > MaxRebinds) { Fail($"its place in the game's renderer does not hold (made anew {MaxRebinds} times in {RebindWindow:0} seconds)"); return false; }
            bool ok = Rebind(gameLayer, manager, renderer);
            if (!ok) Stop();
            return ok;
        }

        static bool Rebind(UnityEngine.Object gameLayer, object manager, object renderer)
        {
            var rows = rowsField.GetValue(fims) as Array;
            if (rows == null || rows.Length == 0) { Status = "the game's yield renderer is not loaded yet"; return false; }
            // Our table may still be in the field (only the layer or the cell table was reloaded): the game's own
            // rows are its first ones either way.
            int own = ReferenceEquals(rows, ourRows) ? baseTypes : rows.Length;
            if (own < C.Yields || own + C.TypeCount > C.TypeLimit) { Fail($"the game's table has {own} icon types: no room for {C.TypeCount} more under {C.TypeLimit} (a game update?)"); return false; }
            var rowType = rows.GetType().GetElementType();
            var contentType = setContent.GetParameters()[0].ParameterType.GetElementType();
            if (Marshal.SizeOf(contentType) != C.WordsPerTile * 4) { Fail("a tile's packed yields are no longer four words (a game update?)"); return false; }
            FieldInfo rowTexture = AccessTools.Field(rowType, "TextureIndex"), rowLayer = AccessTools.Field(rowType, "OutputLayer");
            if (rowTexture == null || rowLayer == null) { Fail("the game's type table could not be read (a game update?)"); return false; }

            if (addLayer == null) addLayer = AccessTools.Method(renderer.GetType(), "GetLayerIndexAddItIFN");
            if (getAssetIndex == null) getAssetIndex = AccessTools.Method(manager.GetType(), "GetAssetIndex");
            if (addLayer == null || getAssetIndex == null || GameBinding.Guid == null) { Fail("the game's renderer could not be read (a game update?)"); return false; }

            // The game's own seven rows must be what this file takes them for: each yield's type drawn by the
            // game's layer from the cell of that yield's name. Otherwise a cluster would show another yield's icon.
            int gameIndex = MemberInt(gameLayer, "LayerIndex", -1);
            string mismatch = CheckGameRows(gameLayer, manager, rows, rowTexture, rowLayer, gameIndex);
            if (mismatch != null) { Fail(mismatch); return false; }

            // Our layer belongs to the renderer it was added to. Another renderer object: a new copy, and the old
            // one is destroyed once its renderer has unloaded it.
            if (clone != null && !ReferenceEquals(cloneRenderer, renderer)) { retired.Add(clone); clone = null; cloneIndex = -1; }
            if (clone == null) { if (!MakeLayer(gameLayer)) return false; cloneRenderer = renderer; }
            oneArg[0] = clone;
            int index = (int)addLayer.Invoke(renderer, oneArg);
            if (index < 0 || !MemberBool(clone, "Loaded", false)) { Fail("the renderer did not take our layer"); return false; }
            cloneIndex = index;
            // Loaded says the layer is in the list, not that its pass can draw: a pass without a material draws
            // nothing, and the small amounts would be gone from the map with the line saying "on".
            if (!HasMaterial(clone)) { Fail("our layer got no material from the game (its pass did not load)"); return false; }

            var table = Array.CreateInstance(rowType, own + C.TypeCount);
            Array.Copy(rows, table, own);
            for (int t = 0; t < C.Yields; t++)
                for (int n = 1; n <= C.MaxCount; n++)
                {
                    int cell = C.Cell(t, n);
                    int texture = AssetIndex(manager, C.CellGuid(cell), index);
                    if (texture < 2) { Fail($"our cell {cell} got no place in the game's table of cells (answer {texture})"); return false; }
                    object row = rows.GetValue(t);          // the yield's own row: its fading and its bounds stay
                    rowTexture.SetValue(row, texture);
                    rowLayer.SetValue(row, index);
                    table.SetValue(row, own + cell);
                }
            // a larger amount drawn by HAF's shader: the yield's one large icon
            for (int t = 0; t < C.Yields; t++)
            {
                int cell = C.BigCell(t);
                int texture = AssetIndex(manager, C.CellGuid(cell), index);
                if (texture < 2) { Fail($"our cell {cell} got no place in the game's table of cells (answer {texture})"); return false; }
                object row = rows.GetValue(t);
                rowTexture.SetValue(row, texture);
                rowLayer.SetValue(row, index);
                table.SetValue(row, own + cell);
            }

            var bufferType = tableField.FieldType;
            var old = tableField.GetValue(fims);
            ConstructorInfo ctor = null;
            foreach (var c in bufferType.GetConstructors()) if (c.GetParameters().Length == 4) ctor = c;
            var create = bufferType.GetMethod("Create", new[] { typeof(bool) });
            var setData = bufferType.GetMethod("SetData", new[] { table.GetType() });
            var release = bufferType.GetMethod("Release", Type.EmptyTypes);
            if (ctor == null || create == null || setData == null || release == null) { Fail("the game's buffer type could not be read (a game update?)"); return false; }
            var optionType = ctor.GetParameters()[3].ParameterType;
            var buffer = ctor.Invoke(new object[] { "FIMSIEvolverMaterialInfo", table.Length, Activator.CreateInstance(rowType), Enum.ToObject(optionType, 1) });   // 1 = CPUWritable, as the game makes it
            create.Invoke(buffer, new object[] { false });
            oneArg[0] = table;
            setData.Invoke(buffer, oneArg);

            // The two fields and what this file knows of them change together, before anything that can throw:
            // a table in the game's field that this file does not know as its own would be counted as the game's.
            tableField.SetValue(fims, buffer);
            rowsField.SetValue(fims, table);
            ourBuffer = buffer; ourRows = table; baseTypes = own;
            atlasLoadIndex = MemberInt(manager, "LoadIndex", -2);
            // The buffer that was in the field is nobody's now: the game releases what its field holds when it
            // unloads, and that is ours from here on.
            if (old != null && !ReferenceEquals(old, buffer))
            {
                try { release.Invoke(old, null); }
                catch (Exception ex) { Plugin.LogOnceWarning("yieldclusters:release", "[YieldIcons] clusters: the replaced type table could not be released: " + (ex.InnerException ?? ex).Message); }
            }
            Plugin.Log.LogInfo($"[YieldIcons] cluster layer '{LayerName}' is layer {index}; the type table has {table.Length} rows ({own} of the game's)");
            return true;
        }

        static bool HasMaterial(UnityEngine.Object layer)
        {
            if (GetMember(layer, "RenderOutputs") is Array passes)
                foreach (var p in passes)
                    if (GetMember(p, "currentRenderMaterial") is Material m && m != null) return true;
            return false;
        }

        static int AssetIndex(object manager, string guid, int layerIndex)
        {
            var g = Activator.CreateInstance(GameBinding.Guid, new object[] { guid });
            return (int)getAssetIndex.Invoke(manager, new[] { g, (object)layerIndex });
        }

        static string CheckGameRows(UnityEngine.Object gameLayer, object manager, Array rows, FieldInfo rowTexture, FieldInfo rowLayer, int gameIndex)
        {
            if (gameIndex < 0) return "the game's layer has no place in the renderer";
            var gameAtlas = GetMember(gameLayer, "atlas");
            if (!(GetMember(gameAtlas, "atlasEntries") is Array entries)) return "the game's cell table could not be read (a game update?)";
            for (int t = 0; t < C.Yields; t++)
            {
                string sheetName = C.SheetName(t);
                string guid = null;
                foreach (var e in entries)
                    if (string.Equals(GetMember(e, "ShortPath") as string, sheetName, StringComparison.OrdinalIgnoreCase)) { guid = GetMember(e, "Guid") as string; break; }
                if (guid == null) return $"the game's sheet has no cell \"{sheetName}\" (a game update?)";
                object row = rows.GetValue(t);
                int layer = (int)rowLayer.GetValue(row), texture = (int)rowTexture.GetValue(row);
                int expected = AssetIndex(manager, guid, gameIndex);
                if (layer != gameIndex || texture != expected)
                    return $"the game's icon type {t} is not {C.TypeNames[t]} as expected (layer {layer} cell {texture}, expected layer {gameIndex} cell {expected}): a game update?";
            }
            return null;
        }

        // A copy of the game's layer with only the icon pass, and a cell table of its own.
        static bool MakeLayer(UnityEngine.Object gameLayer)
        {
            var atlasType = GameBinding.FxTextureAtlas;
            if (atlasType == null) { Fail("the game's cell table type could not be read (a game update?)"); return false; }

            var layer = UnityEngine.Object.Instantiate(gameLayer);
            layer.name = LayerName;
            var passes = GetMember(layer, "renderOutputs") as Array;
            object iconPass = null;
            if (passes != null)
                foreach (var p in passes)
                    if (string.Equals(GetMember(p, "materialKeyword") as string, IconPassKeyword, StringComparison.Ordinal)) iconPass = p;
            if (iconPass == null) { UnityEngine.Object.Destroy(layer); Fail("the game's layer has no icon pass (a game update?)"); return false; }
            // No full-detail material of its own: the copy the game makes of the pass's material at load is what
            // draws (the recipe of the district layers, DistrictInject.ClonePrivateOutputLayer), with our sheet on it.
            foreach (var name in GuidFields)
            {
                var gf = AccessTools.Field(iconPass.GetType(), name);
                if (gf != null) gf.SetValue(iconPass, Activator.CreateInstance(gf.FieldType));
            }
            var only = Array.CreateInstance(passes.GetType().GetElementType(), 1);
            only.SetValue(iconPass, 0);
            AccessTools.Field(layer.GetType(), "renderOutputs").SetValue(layer, only);
            AccessTools.Field(layer.GetType(), "useProxys")?.SetValue(layer, false);
            // The game's layer starts with room for no particle and grows from a count it reads back from the
            // graphics card a frame later; until then the kernel drops what does not fit. Ours starts with the
            // room the game's layer has now, so the small amounts do not blink away as they change layers.
            int room = MemberInt(gameLayer, "AllocatedParticleCount", 0);
            if (room > 0) AccessTools.Field(layer.GetType(), "allocatedParticleCountLowerBound")?.SetValue(layer, room);

            var table = ScriptableObject.CreateInstance(atlasType);
            table.name = LayerName + "_Atlas";
            if (!FillAtlas(table, sheet)) { UnityEngine.Object.Destroy(layer); UnityEngine.Object.Destroy(table); Fail("the game's cell record could not be read (a game update?)"); return false; }
            AccessTools.Field(layer.GetType(), "atlas").SetValue(layer, table);

            clone = layer;
            return true;
        }

        /// <summary>
        /// Our cells in the game's own cell table type: one entry per cell with its name and its rectangle on our
        /// sheet. What the game reads of it when the layer is added is FxComponentTextureAtlasManager.AddMapping:
        /// atlasEntries (Guid, Index), elementData (Uvs, TileXY). False when a member is not there.
        /// </summary>
        internal static bool FillAtlas(object table, Texture2D ourSheet)
        {
            var atlasType = GameBinding.FxTextureAtlas;
            var entryType = GameBinding.AtlasEntry;
            var dataType = GameBinding.FxTextureAtlasStruct;
            var outputType = GameBinding.FxAtlasOutputEntry;
            if (table == null || atlasType == null || entryType == null || dataType == null || outputType == null) return false;
            var entries = Array.CreateInstance(entryType, C.TypeCount);
            var data = Array.CreateInstance(dataType, C.TypeCount);
            FieldInfo uvs = AccessTools.Field(dataType, "Uvs"), tile = AccessTools.Field(dataType, "TileXY");
            FieldInfo guid = AccessTools.Field(entryType, "Guid"), full = AccessTools.Field(entryType, "FullPath"), shortPath = AccessTools.Field(entryType, "ShortPath"), index = AccessTools.Field(entryType, "Index");
            FieldInfo fEntries = AccessTools.Field(atlasType, "atlasEntries"), fData = AccessTools.Field(atlasType, "elementData"), fOutputs = AccessTools.Field(atlasType, "outputEntries"), fOwner = AccessTools.Field(atlasType, "owner");
            FieldInfo outName = AccessTools.Field(outputType, "Name"), outTexture = AccessTools.Field(outputType, "unityTextureRef");
            if (uvs == null || tile == null || guid == null || full == null || shortPath == null || index == null) return false;
            if (fEntries == null || fData == null || fOutputs == null || fOwner == null || outName == null || outTexture == null) return false;
            for (int t = 0; t < C.Yields; t++)
                for (int n = 1; n <= C.MaxCount; n++)
                {
                    int cell = C.Cell(t, n);
                    object e = Activator.CreateInstance(entryType);
                    guid.SetValue(e, C.CellGuid(cell));
                    full.SetValue(e, "");
                    shortPath.SetValue(e, "HAF_" + C.TypeNames[t] + "_x" + n);
                    index.SetValue(e, cell);
                    entries.SetValue(e, cell);
                    object d = Activator.CreateInstance(dataType);
                    C.CellUv(cell, out float u0, out float v0, out float u1, out float v1);
                    uvs.SetValue(d, new Vector4(u0, v0, u1, v1));
                    tile.SetValue(d, Convert.ChangeType(0x00010001, tile.FieldType));   // one picture: 1 x 1, as every cell of the game's own table
                    data.SetValue(d, cell);
                }
            for (int t = 0; t < C.Yields; t++)
            {
                int cell = C.BigCell(t);
                object e = Activator.CreateInstance(entryType);
                guid.SetValue(e, C.CellGuid(cell));
                full.SetValue(e, "");
                shortPath.SetValue(e, "HAF_" + C.TypeNames[t] + "_large");
                index.SetValue(e, cell);
                entries.SetValue(e, cell);
                object d = Activator.CreateInstance(dataType);
                C.CellUv(cell, out float u0, out float v0, out float u1, out float v1);
                uvs.SetValue(d, new Vector4(u0, v0, u1, v1));
                tile.SetValue(d, Convert.ChangeType(0x00010001, tile.FieldType));
                data.SetValue(d, cell);
            }
            fEntries.SetValue(table, entries);
            fData.SetValue(table, data);
            var outputs = Array.CreateInstance(outputType, 1);
            object output = Activator.CreateInstance(outputType);
            outName.SetValue(output, "HAF_YieldClusterSheet");
            outTexture.SetValue(output, ourSheet);
            outputs.SetValue(output, 0);
            fOutputs.SetValue(table, outputs);
            fOwner.SetValue(table, "haf-yield-clusters");
            return true;
        }

        // Our layer's material is a copy the game makes of its own asset material: it holds the game's small
        // stand-in sheet, the game's icon size and the game's shader. Ours go on it, again every walk (a reload
        // makes a new copy). True when HAF's shader is on every material our layer draws with: only then may a
        // tile be recoded for it.
        static bool AssertMaterials(UnityEngine.Object gameLayer, C.Settings s)
        {
            if (!idsLooked)
            {
                idsLooked = true;
                sheetId = Shader.PropertyToID(R.SheetProperty);
                iconSizeId = Shader.PropertyToID("_IconSize");
                iconAltitudeId = Shader.PropertyToID("_IconAltitude");
                standId = Shader.PropertyToID("_HafStand");
                numberId = Shader.PropertyToID("_HafNumber");
                digitBoxId = Shader.PropertyToID("_HafDigitBox");
                digitsId = Shader.PropertyToID("_HafDigits");
                markId = Shader.PropertyToID("_HafMark");
            }
            Shader own = null;
            if (!s.Shader) shaderLine = "off: the game's shader draws these icons, flat on the ground";
            else if (YieldIconShader.Ready(out string why)) own = YieldIconShader.Shader;
            else shaderLine = "not in use: " + why + ". The game's shader draws these icons.";
            if (digitPlaces == null)
            {
                var places = new Vector4[10];
                for (int d = 0; d < 10; d++) { C.DigitUv(d, out float u0, out float v0, out float u1, out float v1); places[d] = new Vector4(u0, v0, u1, v1); }
                digitPlaces = places;
            }

            // the picture's shift along the map follows the game's layer, the restyle's own value included
            float shift = float.NaN;
            if (GetMember(gameLayer, "RenderOutputs") is Array gamePasses)
                foreach (var p in gamePasses)
                    if (float.IsNaN(shift) && GetMember(p, "currentRenderMaterial") is Material gm && gm != null && gm.HasProperty(iconAltitudeId)) shift = gm.GetFloat(iconAltitudeId);
            if (!(GetMember(clone, "RenderOutputs") is Array passes)) return false;
            int materials = 0, ours = 0;
            foreach (var p in passes)
                foreach (var field in MatFields)
                {
                    if (!(GetMember(p, field) is Material m) || m == null) continue;
                    materials++;
                    if (YieldIconShader.Swap(m, own)) ours++;
                    if (m.HasProperty(sheetId) && !ReferenceEquals(m.GetTexture(sheetId), sheet)) m.SetTexture(sheetId, sheet);
                    if (m.HasProperty(iconSizeId) && m.GetFloat(iconSizeId) != C.IconSizeLook) m.SetFloat(iconSizeId, C.IconSizeLook);
                    if (!float.IsNaN(shift) && m.HasProperty(iconAltitudeId) && m.GetFloat(iconAltitudeId) != shift) m.SetFloat(iconAltitudeId, shift);
                    if (own == null || !ReferenceEquals(m.shader, own)) continue;
                    C.NumberPlace(s, out float nx, out float ny, out float nh, out float advance);
                    m.SetFloat(standId, s.Stand < 0f ? 0f : s.Stand > 1f ? 1f : s.Stand);
                    m.SetVector(numberId, new Vector4(nx, ny, nh, advance));
                    m.SetFloat(digitBoxId, C.DigitBoxAspect);
                    m.SetFloat(markId, C.Mark);
                    m.SetVectorArray(digitsId, digitPlaces);
                }
            bool all = own != null && materials > 0 && ours == materials;
            if (own != null)
                shaderLine = all
                    ? $"on: HAF's shader draws these icons, {(s.Stand <= 0f ? "flat on the ground" : s.Stand >= 1f ? "standing, facing the camera" : "leaning back")}; a larger amount is one icon with its number."
                    : "not in use: the game's material did not take HAF's shader. The game's shader draws these icons.";
            return all;
        }

        // ---- 5. the recode ----

        // Sends what the controller holds now through the game's own method: the hook below recodes it when Active.
        // False when there was nothing to send to (the renderer's buffers are gone, or the controller has not started).
        static bool Push()
        {
            lastChanged = 0; lastTiles = 0;
            if (fims == null || controller == null) return false;
            var packed = GetMember(controller, "encodedRenderFims") as Array;
            if (packed == null || contentField.GetValue(fims) == null) return false;
            oneArg[0] = packed;
            setContent.Invoke(fims, oneArg);
            return true;
        }

        /// <summary>
        /// The hook's body. True = the game's own call goes on unchanged. False = a recoded copy was sent in its
        /// place. Never throws: on any doubt the game's call goes on.
        /// </summary>
        internal static bool OnContent(object instance, Array packed)
        {
            // by reference, not by Unity's "is it alive": the object the game is calling on is the question here
            bool ours = !ReferenceEquals(fims, null) && ReferenceEquals(instance, fims);
            if (ours) recodedOnGpu = false;   // whatever follows, the game's own call or ours, replaces what the renderer held
            if (!Active || !ours) return true;
            try
            {
                if (packed == null) return true;
                // The game made its table anew (the renderer was reloaded): our types have no rows in it. The
                // next walk puts ours back and sends the tiles again.
                if (!ReferenceEquals(tableField.GetValue(instance), ourBuffer)) { Active = false; return true; }
                int tiles = packed.Length, n = tiles * C.WordsPerTile;
                if (words == null || words.Length != n) words = new int[n];
                if (recoded == null || recoded.Length != tiles || recoded.GetType() != packed.GetType()) recoded = Array.CreateInstance(packed.GetType().GetElementType(), tiles);
                Copy(packed, words, n, true);
                int changed = C.Recode(words, tiles, baseTypes, pushedMax, pushedNumbers);
                Copy(recoded, words, n, false);
                oneArg[0] = recoded;
                contentSetData.Invoke(contentField.GetValue(instance), oneArg);
                lastChanged = changed; lastTiles = tiles;
                recodedOnGpu = true;
                return false;
            }
            catch (Exception ex)
            {
                Active = false;
                failed = "stopped by an error while recoding, see the BepInEx log: " + (ex.InnerException ?? ex).Message + ". Every amount keeps its number; untick and tick the box to try again.";
                Plugin.LogOnceWarning("yieldclusters:hook:" + ex.GetType().Name, "[YieldIcons] clusters: the recode failed, the game's own yields are sent: " + ex);
                return true;
            }
        }

        // The game's tiles are structs of four words: copied whole, to or from plain words, with the array pinned.
        static void Copy(Array tiles, int[] plain, int count, bool toPlain)
        {
            var pin = GCHandle.Alloc(tiles, GCHandleType.Pinned);
            try
            {
                if (toPlain) Marshal.Copy(pin.AddrOfPinnedObject(), plain, 0, count);
                else Marshal.Copy(plain, 0, pin.AddrOfPinnedObject(), count);
            }
            finally { pin.Free(); }
        }
    }

    // The one place the game hands its packed tile yields to the GPU. See YieldIconClusters.OnContent.
    [HarmonyPatch]
    internal static class Hk_YieldClusterRecode
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.FxComponentFIMS;
            return t != null ? AccessTools.Method(t, "SetTileEncodedContent") : null;
        }

        static bool Prefix(object __instance, object[] __args)
            => YieldIconClusters.OnContent(__instance, __args != null && __args.Length == 1 ? __args[0] as Array : null);
    }
}
