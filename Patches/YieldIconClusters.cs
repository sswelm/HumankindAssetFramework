// YieldIconClusters.cs — the game side of "small amounts as icons" (2026-12-10, docs/Yield-Icons.md).
//
// The rules (which slot becomes which type, where the icons sit in a cell, the pixel work) are in
// YieldClusterRules.cs and are tested there. This file carries them into the running game, and every step of it has
// to be SEEN in the game: none of it can be executed outside one.
//
//   1. Our sheet: one cell per yield and amount (7 x 5), each painted with that many copies of the yield's icon as
//      the map shows it now (the author's picture when the restyle placed one, else the game's own).
//   2. Our layer: a copy of the game's "FeedbacksMeshOutput" with only its icon pass, so what it draws has no disc
//      and no number, and with a cell table of its own. Registered with the renderer the way the game adds a layer
//      (GetLayerIndexAddItIFN), which also gives its cells their places in the game's shared table of cells.
//   3. The type table: FxComponentFIMS holds one row per icon type (which layer, which cell). Ours is the game's
//      rows followed by 35 more that point at our layer and our cells. It replaces the game's buffer; the game's own
//      rows are the same in it, so nothing changes for a type the game sends.
//   4. The recode: a prefix on FxComponentFIMS.SetTileEncodedContent sends a recoded COPY of what the game
//      packed. The game's own array is never written, so switching this off is sending that array as it is.
//
// Main thread only: YieldIconStyle.Tick (Plugin.Update's poll) and the hook, which the game calls from its
// presentation code on the main thread (it ends in ComputeBuffer.SetData).

using System;
using System.Collections.Generic;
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

        const string LayerName = R.LayerName + "_HAFClusters";
        const string IconPassKeyword = "ICON";

        // ---- this session's objects ----
        static UnityEngine.Object fims;        // the game's FxComponentFIMS
        static object controller;              // the game's PresentationFimsController
        static UnityEngine.Object clone;       // our layer
        static UnityEngine.Object atlas;       // its cell table
        static int cloneIndex = -1;
        static object ourBuffer;               // the type table in the game's field
        static Array ourRows;
        static int baseTypes;                  // the game's own rows
        static int atlasLoadIndex = -1;
        static string failed;                  // not tried again until the box is ticked anew or a new game is loaded
        static int pushedMax;
        static int lastChanged, lastTiles;

        // ---- our sheet: kept across sessions, the pictures are the same ----
        static Texture2D sheet;
        static string sheetKey = "";
        static string sheetLine = "";
        [ProcessLived("the seven yields' pictures the sheet is painted from: read whole from the icon sheet, replaced whole when that sheet is made again")]
        static byte[][] icons;
        [ProcessLived("widths of the pictures above, replaced with them")]
        static int[] iconWidths;
        [ProcessLived("heights of the pictures above, replaced with them")]
        static int[] iconHeights;
        static bool iconsLinear;
        static int iconsGeneration = -1;

        [SessionScoped(Manual = "YieldIconClusters.Retire: a layer or table of a session that ended, destroyed once the game has unloaded it")]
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

        static int sheetId, iconSizeId, iconAltitudeId;
        static bool idsLooked;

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
            Sweep();
            if (!want)
            {
                if (Active) Stop();
                failed = null;
                Status = !s.Enabled ? "off: every amount keeps its number" : "off with the restyle";
                return;
            }
            if (failed != null) { Status = failed; return; }
            try
            {
                if (!Bind()) { Fail("the game's yield renderer could not be read (a game update?)"); return; }
                if (!FindSession()) return;
                if (!EnsureSheet(s)) return;
                if (!EnsureLayer(gameLayer)) return;
                AssertMaterials(gameLayer);
                int max = s.Max < 1 ? 1 : s.Max > C.MaxCount ? C.MaxCount : s.Max;
                if (!Active || pushedMax != max)
                {
                    pushedMax = max;
                    Active = true;
                    Push();
                    Plugin.Log.LogInfo($"[YieldIcons] clusters on: amounts 1 to {max} as icons, {lastChanged} yield(s) on {lastTiles} tile(s) recoded; layer {cloneIndex}, types {baseTypes} to {baseTypes + C.TypeCount - 1}");
                }
                Status = $"on: amounts 1 to {max} as icons ({lastChanged} on the map now). {sheetLine}";
            }
            catch (Exception ex)
            {
                Fail("stopped by an error, see the BepInEx log: " + (ex.InnerException ?? ex).Message);
                Plugin.Log.LogError("[YieldIcons] clusters: " + ex);
            }
        }

        static void Fail(string why)
        {
            if (Active) { try { Stop(); } catch (Exception ex) { Active = false; Plugin.Log.LogError("[YieldIcons] clusters could not be taken off cleanly: " + ex); } }
            failed = why + ". Every amount keeps its number; untick and tick the box to try again.";
            Status = failed;
            Plugin.LogOnceWarning("yieldclusters:" + why, "[YieldIcons] clusters: " + why);
        }

        // Recode off, and the game's own array sent as it is.
        static void Stop()
        {
            Active = false;
            if (fims != null && controller != null) Push();
            Plugin.Log.LogInfo("[YieldIcons] clusters off: the game's own types again");
        }

        /// <summary>The game's layer is gone (YieldIconStyle.Forget): whatever was bound to that session is stale.</summary>
        internal static void SessionLost()
        {
            // Our layer may be gone while the renderer still holds tiles recoded for it: the game's own go back
            // first, when there still is a renderer to take them.
            if (Active && fims != null && controller != null)
            {
                try { Stop(); }
                catch (Exception ex) { Plugin.LogOnceWarning("yieldclusters:lost", "[YieldIcons] clusters: the game's own yields could not be sent back as the session ended: " + (ex.InnerException ?? ex).Message); }
            }
            Active = false;
            Retire(clone); Retire(atlas);
            clone = null; atlas = null; cloneIndex = -1;
            fims = null; controller = null; ourBuffer = null; ourRows = null; baseTypes = 0; atlasLoadIndex = -1;
            failed = null; pushedMax = 0;
        }

        static void Retire(UnityEngine.Object o) { if (o != null) retired.Add(o); }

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
                if (fims != null || clone != null) SessionLost();
                Status = "no game loaded";
                return false;
            }
            if (!ReferenceEquals(f, fims))
            {
                if (fims != null || clone != null) SessionLost();
                fims = f;
            }
            controller = ctrl;
            return true;
        }

        // ---- 1. our sheet ----

        static bool EnsureSheet(C.Settings s)
        {
            var src = YieldIconStyle.IconSource(out bool full, out int generation);
            // The seven icons are kept: the game drops its full sheet when its own layer has drawn nothing for a
            // while (every amount on screen a cluster), and the sliders must still repaint ours then.
            if (icons == null || iconsGeneration != generation)
            {
                if (src != null && full) { if (!ReadIcons(src, generation)) return false; }
                else if (icons == null)
                {
                    Status = "waiting for the game's full icon sheet: show the yields on the map";
                    return false;
                }
                // else: the pictures changed but only the game's small stand-in is loaded. The icons read before
                // stay in use until the full sheet is back.
            }
            string key = C.SheetKey(s, 0, iconsGeneration);
            if (sheet != null && key == sheetKey) return true;

            var started = System.Diagnostics.Stopwatch.StartNew();
            C.StampSizes(s, C.CellPx, out int iconPx, out int rimPx);
            var buf = new byte[C.SheetPx * C.SheetPx * 4];
            for (int t = 0; t < C.Yields; t++)
            {
                var stamp = C.Stamp(icons[t], iconWidths[t], iconHeights[t], iconPx, rimPx, out int size);
                if (stamp == null) { Fail($"the icon of {C.TypeNames[t]} could not be scaled"); return false; }
                for (int n = 1; n <= C.MaxCount; n++) C.PaintCell(buf, C.Cell(t, n), stamp, size, iconPx, n, s);
            }
            var made = new Texture2D(C.SheetPx, C.SheetPx, TextureFormat.RGBA32, false, iconsLinear) { name = "HAF_YieldClusterSheet" };
            made.filterMode = FilterMode.Bilinear; made.wrapMode = TextureWrapMode.Clamp;
            made.LoadRawTextureData(buf);
            made.Apply(false, true);
            if (sheet != null) UnityEngine.Object.Destroy(sheet);   // AssertMaterials binds the new one before the frame is drawn
            sheet = made; sheetKey = key;
            sheetLine = $"Icons {iconPx} px, rim {rimPx} px, in {C.CellPx} px cells.";
            Plugin.Log.LogInfo($"[YieldIcons] cluster sheet {C.SheetPx}x{C.SheetPx} painted in {started.ElapsedMilliseconds} ms (icon {iconPx} px, rim {rimPx} px)");
            return true;
        }

        // The seven yields' pictures as the map shows them now, cut from the sheet the icons are drawn from.
        static bool ReadIcons(Texture src, int generation)
        {
            var entries = YieldIconStyle.ReadEntries();
            bool linear = YieldIconStyle.IsLinear(src);
            int w = src.width, h = src.height;
            var px = YieldIconStyle.ReadPixels(src, w, h, linear);
            if (px == null || entries.Count == 0) { Fail("the icon sheet could not be read"); return false; }
            var read = new byte[C.Yields][];
            var widths = new int[C.Yields]; var heights = new int[C.Yields];
            for (int t = 0; t < C.Yields; t++)
            {
                string sheetName = null;
                foreach (var c in R.Cells) if (c.File == C.TypeNames[t]) sheetName = c.SheetName;
                int e = sheetName != null ? R.FindEntry(entries, sheetName) : -1;
                if (e >= 0 && R.PixelRect(entries[e], w, h, out int x, out int y, out widths[t], out heights[t])) read[t] = R.Crop(px, w, h, x, y, widths[t], heights[t]);
                if (read[t] == null) { Fail($"the game's sheet has no icon for {C.TypeNames[t]} (a game update?)"); return false; }
            }
            icons = read; iconWidths = widths; iconHeights = heights; iconsLinear = linear; iconsGeneration = generation;
            Plugin.Log.LogInfo($"[YieldIcons] cluster icons read from '{src.name}' {w}x{h}");
            return true;
        }

        // ---- 2 and 3. our layer and the type table ----

        static bool EnsureLayer(UnityEngine.Object gameLayer)
        {
            var manager = GetMember(fims, "textureAtlasManager");
            var renderer = GetMember(fims, "fxComponentRenderer");
            if (manager == null || renderer == null) { Status = "the game's yield renderer is not loaded yet"; return false; }

            bool current = clone != null && MemberBool(clone, "Loaded", false) && MemberInt(clone, "LayerIndex", -1) == cloneIndex
                           && ourBuffer != null && ReferenceEquals(tableField.GetValue(fims), ourBuffer)
                           && MemberInt(manager, "LoadIndex", -2) == atlasLoadIndex;
            if (current) return true;
            // What was bound is stale. The new binding follows in this same call and the tiles are sent again after
            // it; should it fail, the game's own tiles go back.
            bool wasActive = Active;
            Active = false;
            bool ok = Rebind(gameLayer, manager, renderer);
            if (!ok && wasActive) Stop();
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

            if (clone == null && !MakeLayer(gameLayer)) return false;
            oneArg[0] = clone;
            int index = (int)addLayer.Invoke(renderer, oneArg);
            if (index < 0 || !MemberBool(clone, "Loaded", false)) { Fail("the renderer did not take our layer"); return false; }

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

            tableField.SetValue(fims, buffer);
            rowsField.SetValue(fims, table);
            // The buffer that was in the field is nobody's now: the game releases what its field holds when it
            // unloads, and that is ours from here on.
            if (old != null && !ReferenceEquals(old, buffer)) release.Invoke(old, null);

            ourBuffer = buffer; ourRows = table; baseTypes = own; cloneIndex = index;
            atlasLoadIndex = MemberInt(manager, "LoadIndex", -2);
            Plugin.Log.LogInfo($"[YieldIcons] cluster layer '{LayerName}' is layer {index}; the type table has {table.Length} rows ({own} of the game's)");
            return true;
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
                string sheetName = null;
                foreach (var c in R.Cells) if (c.File == C.TypeNames[t]) sheetName = c.SheetName;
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

            var table = ScriptableObject.CreateInstance(atlasType);
            table.name = LayerName + "_Atlas";
            if (!FillAtlas(table, sheet)) { UnityEngine.Object.Destroy(layer); UnityEngine.Object.Destroy(table); Fail("the game's cell record could not be read (a game update?)"); return false; }
            AccessTools.Field(layer.GetType(), "atlas").SetValue(layer, table);

            clone = layer; atlas = table;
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
        // stand-in sheet and the game's icon size. Ours go on it, again every walk (a reload makes a new copy).
        static void AssertMaterials(UnityEngine.Object gameLayer)
        {
            if (!idsLooked)
            {
                idsLooked = true;
                sheetId = Shader.PropertyToID(R.SheetProperty);
                iconSizeId = Shader.PropertyToID("_IconSize");
                iconAltitudeId = Shader.PropertyToID("_IconAltitude");
            }
            // the picture's shift along the map follows the game's layer, the restyle's own value included
            float shift = float.NaN;
            if (GetMember(gameLayer, "RenderOutputs") is Array gamePasses)
                foreach (var p in gamePasses)
                    if (float.IsNaN(shift) && GetMember(p, "currentRenderMaterial") is Material gm && gm != null && gm.HasProperty(iconAltitudeId)) shift = gm.GetFloat(iconAltitudeId);
            if (!(GetMember(clone, "RenderOutputs") is Array passes)) return;
            foreach (var p in passes)
                foreach (var field in MatFields)
                {
                    if (!(GetMember(p, field) is Material m) || m == null) continue;
                    if (m.HasProperty(sheetId) && !ReferenceEquals(m.GetTexture(sheetId), sheet)) m.SetTexture(sheetId, sheet);
                    if (m.HasProperty(iconSizeId) && m.GetFloat(iconSizeId) != C.IconSizeLook) m.SetFloat(iconSizeId, C.IconSizeLook);
                    if (!float.IsNaN(shift) && m.HasProperty(iconAltitudeId) && m.GetFloat(iconAltitudeId) != shift) m.SetFloat(iconAltitudeId, shift);
                }
        }

        // ---- 4. the recode ----

        // Sends what the controller holds now through the game's own method: the hook below recodes it when Active.
        static void Push()
        {
            var packed = GetMember(controller, "encodedRenderFims") as Array;
            // the renderer unloaded (its buffers are gone) or the controller not started: nothing to send to
            if (packed == null || contentField.GetValue(fims) == null) return;
            lastChanged = 0; lastTiles = packed.Length;
            oneArg[0] = packed;
            setContent.Invoke(fims, oneArg);
        }

        /// <summary>
        /// The hook's body. True = the game's own call goes on unchanged. False = a recoded copy was sent in its
        /// place. Never throws: on any doubt the game's call goes on.
        /// </summary>
        internal static bool OnContent(object instance, Array packed)
        {
            if (!Active) return true;
            try
            {
                if (packed == null || !ReferenceEquals(instance, fims)) return true;
                // The game made its table anew (the renderer was reloaded): our types have no rows in it. The
                // next walk puts ours back and sends the tiles again.
                if (!ReferenceEquals(tableField.GetValue(instance), ourBuffer)) { Active = false; return true; }
                int tiles = packed.Length, n = tiles * C.WordsPerTile;
                if (words == null || words.Length != n) words = new int[n];
                if (recoded == null || recoded.Length != tiles || recoded.GetType() != packed.GetType()) recoded = Array.CreateInstance(packed.GetType().GetElementType(), tiles);
                Copy(packed, words, n, true);
                lastChanged = C.Recode(words, tiles, baseTypes, pushedMax);
                lastTiles = tiles;
                Copy(recoded, words, n, false);
                oneArg[0] = recoded;
                contentSetData.Invoke(contentField.GetValue(instance), oneArg);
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
