// YieldIconWindow.cs — the dialog of the yield icon restyle (2026-12-09, docs/Yield-Icons.md).
//
// Opened by the "Yield icons" button of the F8 window. It edits YieldIconStyle.Live in place: every change shows on
// the map at once, and nothing reaches haf_yield_icons.json until Save. The values it starts from are the game's
// own, read from the live materials; until they are read (no game loaded) the sliders are off.

using System.Collections.Generic;
using UnityEngine;
using K = HumankindAssetFramework.YieldClusterRules;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework
{
    internal static class YieldIconWindow
    {
        internal static bool Open;

        const float Width = 560f, Height = 680f;
        static Rect rect = new Rect(600, 60, Width, Height);
        static Vector2 scroll;
        static GUIStyle wrap;
        // The tooltip of the control under the mouse, as the LAST repaint saw it. GUI.tooltip is empty during the
        // layout pass and filled during the repaint, so a label drawn only "when there is a tooltip" exists in one
        // pass and not in the other, and IMGUI throws on every repaint. The label below is drawn in both.
        static string tip = "";

        internal static bool Contains(Vector2 mouse) => Open && rect.Contains(mouse);

        internal static void Draw(int windowId)
        {
            // Width and height are fixed: GUILayout.Window otherwise sizes the window to its content on every
            // repaint (the F8 window's own note). Only the position comes back, so the title bar still drags.
            var drawn = GUILayout.Window(windowId, rect, Body, "HAF yield icons", GUILayout.Width(Width), GUILayout.Height(Height));
            rect.x = drawn.x; rect.y = drawn.y;
        }

        static void Body(int id)
        {
            if (wrap == null) wrap = new GUIStyle(GUI.skin.label) { wordWrap = true };
            var live = YieldIconStyle.Live;
            var normal = GUI.color;

            GUILayout.Label("Game: " + YieldIconStyle.LayerStatus, wrap);
            if (YieldIconStyle.FileStatus.Length > 0) GUILayout.Label("File: " + YieldIconStyle.FileStatus, wrap);

            using (new GUILayout.HorizontalScope())
            {
                bool on = GUILayout.Toggle(live.Enabled, new GUIContent(" Restyle the tile yield icons", "Off = the game's own look. Nothing of HAF stays on the game's materials."));
                if (on != live.Enabled) { live.Enabled = on; YieldIconStyle.Changed(); }
                GUILayout.FlexibleSpace();
                if (YieldIconStyle.Unsaved) { GUI.color = new Color(1f, 0.85f, 0.5f); GUILayout.Label("not saved"); GUI.color = normal; }
            }

            scroll = GUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));

            // ---- the pictures ----
            GUILayout.Space(4);
            GUILayout.Label("Icon pictures", GUI.skin.box, GUILayout.ExpandWidth(true));
            GUILayout.Label("Folder: " + YieldIconStyle.IconFolderPath(), wrap);
            GUILayout.Label("One PNG per yield, square, 128 px or larger, transparent round the picture: " + FileList() + ". A yield without a file keeps the game's icon.", wrap);
            if (YieldIconStyle.SheetStatus.Length > 0) GUILayout.Label("Sheet: " + YieldIconStyle.SheetStatus, wrap);
            if (live.Enabled)   // while off, the lines of the last sheet would read as if it were on the map
            {
                foreach (var l in YieldIconStyle.IconLines) GUILayout.Label("  " + l, wrap);
                if (YieldIconStyle.LeftLines.Count > 0)
                {
                    GUI.color = new Color(1f, 0.85f, 0.5f);
                    foreach (var l in YieldIconStyle.LeftLines) GUILayout.Label("  not used - " + l, wrap);
                    GUI.color = normal;
                }
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Read the files again", "After you changed or added a PNG. Shows on the map when the box above is ticked."), GUILayout.Width(150))) YieldIconStyle.ReadIconsAgain();
                if (GUILayout.Button(new GUIContent("Export the game's icons", "Writes every icon of the game's sheet to the folder's 'game' subfolder, to paint over. The yields must be showing on the map."), GUILayout.Width(170)))
                    YieldIconStyle.ExportGameIcons();
                GUILayout.FlexibleSpace();
                GUILayout.Label(new GUIContent("Detail:", "2x = 256 px a cell. It shows only with the camera close to the ground; from higher up it is no sharper than 1x."));
                int scale = GUILayout.Toolbar(live.SheetScale == 2 ? 1 : 0, ScaleNames, GUILayout.Width(80)) == 1 ? 2 : 1;
                if (scale != live.SheetScale) { live.SheetScale = scale; YieldIconStyle.Changed(); }
            }
            if (YieldIconStyle.ExportStatus.Length > 0) GUILayout.Label(YieldIconStyle.ExportStatus, wrap);

            // ---- small amounts as icons ----
            GUILayout.Space(6);
            GUILayout.Label("Small amounts as icons", GUI.skin.box, GUILayout.ExpandWidth(true));
            ClusterRows(live);

            // ---- the look ----
            GUILayout.Space(6);
            GUILayout.Label("Disc and number", GUI.skin.box, GUILayout.ExpandWidth(true));
            string remove = null;
            for (int i = 0; i < R.Looks.Length; i++) LookRow(i, live, normal, ref remove);
            // taken out after the rows are drawn: every row draws the same controls in every pass
            if (remove != null) { live.Look.Remove(remove); YieldIconStyle.Changed(); }

            GUILayout.EndScrollView();

            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Save", "Writes " + R.FileName + " in BepInEx/config. It is read at every launch."), GUILayout.Width(80))) YieldIconStyle.SaveFile();
                if (GUILayout.Button(new GUIContent("Back to saved", "Drops what was changed since the last Save."), GUILayout.Width(110))) YieldIconStyle.ReadFile();
                if (GUILayout.Button(new GUIContent("Game's look", "Takes out every value above. The pictures and the on/off box stay."), GUILayout.Width(100)))
                { live.Look.Clear(); YieldIconStyle.Changed(); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Close", GUILayout.Width(70))) Open = false;
            }
            GUILayout.Label(tip, wrap, GUILayout.Height(36));
            if (Event.current.type == EventType.Repaint) tip = GUI.tooltip ?? "";
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

        // An amount of 1 to "up to" is drawn as that many small icons with no disc and no number; a larger amount
        // keeps the game's one icon and its number. The three sliders repaint our own sheet once they rest.
        static void ClusterRows(R.Settings live)
        {
            var c = live.Clusters;
            bool wasEnabled = GUI.enabled;
            bool on = GUILayout.Toggle(c.Enabled, new GUIContent(" Show an amount of 1 to " + c.Max + " as that many icons, without a number",
                "Three food = three food icons. A larger amount keeps the one icon with its number. Works while the restyle box at the top is ticked."));
            if (on != c.Enabled) { c.Enabled = on; YieldIconStyle.Changed(); }
            if (YieldIconClusters.Status.Length > 0) GUILayout.Label("Icons: " + YieldIconClusters.Status, wrap);
            GUI.enabled = wasEnabled && c.Enabled;
            float max = ClusterSlider("Up to", "The largest amount drawn as icons. 5 is the most: six icons in one place are too small to count.", c.Max, 1f, K.MaxCount, c.Max.ToString());
            int whole = Mathf.Clamp(Mathf.RoundToInt(max), 1, K.MaxCount);
            if (whole != c.Max) { c.Max = whole; YieldIconStyle.Changed(); }
            float size = ClusterSlider("Icon size", "Width of one icon, as a share of the cluster's own square. The square is about 1.6 times as wide as the game's largest yield icon; the game's icon for an amount of 1 is 0.31 of it. The file may hold up to 1.", c.IconSize, K.MinIconSize, K.SliderMaxIconSize, R.Text(c.IconSize));
            if (Moved(size, c.IconSize, K.MinIconSize, K.SliderMaxIconSize)) { c.IconSize = size; YieldIconStyle.Changed(); }
            float spread = ClusterSlider("Spacing", "Distance between two neighbours, in icon widths. Under 1 they overlap. Icons that would leave the square are drawn closer together.", c.Spread, K.MinSpread, K.MaxSpread, R.Text(c.Spread));
            if (Moved(spread, c.Spread, K.MinSpread, K.MaxSpread)) { c.Spread = spread; YieldIconStyle.Changed(); }
            float rim = ClusterSlider("Dark rim", "A dark line round each icon, so it reads on bright ground without the disc. 0 = none.", c.Outline, 0f, K.MaxOutline, R.Text(c.Outline));
            if (Moved(rim, c.Outline, 0f, K.MaxOutline)) { c.Outline = rim; YieldIconStyle.Changed(); }

            // level 3: HAF's own shader on these icons
            GUILayout.Space(4);
            bool shader = GUILayout.Toggle(c.Shader, new GUIContent(" Draw them with HAF's own shader: standing icons, and a larger amount as one icon with its number",
                "HAF's shader takes the place of the game's on these icons. They can stand up and face the camera, their edges are not darkened, and an amount above \"Up to\" is drawn the same way: one large icon with the number written over it. Losses and the district placement preview stay the game's."));
            if (shader != c.Shader) { c.Shader = shader; YieldIconStyle.Changed(); }
            if (YieldIconClusters.ShaderStatus.Length > 0) GUILayout.Label("Shader: " + YieldIconClusters.ShaderStatus, wrap);
            GUI.enabled = wasEnabled && c.Enabled && c.Shader;
            float stand = ClusterSlider("Stand up", "0 = the icons lie on the ground as the game lays them, fixed to the map. Above 0 they turn to the camera, however the map is turned: leaning back at first, standing and facing you at 1.", c.Stand, 0f, 1f, R.Text(c.Stand));
            if (Moved(stand, c.Stand, 0f, 1f)) { c.Stand = stand; YieldIconStyle.Changed(); }
            float big = ClusterSlider("Single icon size", "Width of the one icon of a larger amount, as a share of its square. Like the game's own icon, that square grows with the amount.", c.BigSize, K.MinBigSize, K.MaxBigSize, R.Text(c.BigSize));
            if (Moved(big, c.BigSize, K.MinBigSize, K.MaxBigSize)) { c.BigSize = big; YieldIconStyle.Changed(); }
            float number = ClusterSlider("Number size", "Height of the digits written over that icon, as a share of the square.", c.NumberSize, K.MinNumberSize, K.MaxNumberSize, R.Text(c.NumberSize));
            if (Moved(number, c.NumberSize, K.MinNumberSize, K.MaxNumberSize)) { c.NumberSize = number; YieldIconStyle.Changed(); }
            // The game draws no clusters, so it has no values for these sliders to go back to: HAF's own starting
            // values. The button is drawn in every pass (greyed when there is nothing to put back).
            GUI.enabled = wasEnabled && !K.SlidersAtDefault(c);
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Defaults", "Puts the seven sliders of this part back to HAF's starting values: " + K.SliderDefaultsText() + ". The two boxes stay. The game has no values for them: it draws no clusters."), GUILayout.Width(80)))
                { K.ResetSliders(c); YieldIconStyle.Changed(); }
            }
            GUI.enabled = wasEnabled;
        }

        static float ClusterSlider(string label, string hint, float value, float min, float max, string shown)
        {
            using (new GUILayout.HorizontalScope())
            {
                GUILayout.Label(new GUIContent(label, hint), GUILayout.Width(190));
                float v = GUILayout.HorizontalSlider(Mathf.Clamp(value, min, max), min, max, GUILayout.Width(170));
                GUILayout.Label(shown, GUILayout.Width(50));
                return v;
            }
        }

        // A value from the file may lie outside the slider: it stays as it is until the slider is moved.
        static bool Moved(float slider, float value, float min, float max)
            => Mathf.Abs(slider - Mathf.Clamp(value, min, max)) > (max - min) * 0.0005f;

        [ProcessLived("literal toolbar captions")] static readonly string[] ScaleNames = { "1x", "2x" };
        [ProcessLived("literal slider captions of a colour")] static readonly string[] Channel = { "R", "G", "B", "A" };
        [ProcessLived("literal slider captions of a position")] static readonly string[] Axis = { "X", "Y" };

        static string fileList;
        static string FileList()
        {
            if (fileList != null) return fileList;
            var names = new List<string>();
            foreach (var c in R.Cells) names.Add(c.File + ".png");
            return fileList = string.Join(", ", names);
        }

        // One look: its name, a slider per number, and "game" to take the value out again. A value that is not set
        // shows the game's own, in grey. The sliders work once the game's own values are read (a game is loaded):
        // a colour or a position is stored whole, and its other numbers must be the game's, not a table's.
        static void LookRow(int i, R.Settings live, Color normal, ref string remove)
        {
            var def = R.Looks[i];
            bool set = live.Look.TryGetValue(def.Key, out var mine) && mine != null && mine.Length == def.Size;
            var own = YieldIconStyle.OwnValue(i, out bool fromGame);
            bool missing = YieldIconStyle.Missing(i);
            var cur = new float[def.Size];
            for (int k = 0; k < cur.Length; k++) cur[k] = set ? mine[k] : own[k];
            bool changed = false;
            bool wasEnabled = GUI.enabled;
            var grey = new Color(0.75f, 0.75f, 0.75f);
            string hint = missing ? "The game's shader has no " + def.Property + " (a game update?): this row does nothing."
                        : !fromGame ? def.Hint + " Load a game to move it: the game's own value is read then. (" + def.Property + ")"
                        : def.Hint + " (" + def.Property + ")";

            using (new GUILayout.HorizontalScope())
            {
                GUI.color = set && !missing ? normal : grey;
                GUILayout.Label(new GUIContent(def.Label, hint), GUILayout.Width(190));
                GUI.enabled = wasEnabled && fromGame && !missing;
                if (def.Kind == R.Kind.Colour)
                {
                    var box = GUILayoutUtility.GetRect(34, 18, GUILayout.Width(34));
                    GUI.color = new Color(cur[0], cur[1], cur[2], 1f);
                    GUI.DrawTexture(box, Texture2D.whiteTexture);
                    GUI.color = set && !missing ? normal : grey;
                    GUILayout.Label(Summary(cur), GUILayout.Width(170));
                }
                else if (def.Kind == R.Kind.Number)
                {
                    changed |= Slide(ref cur[0], def, 170);
                    GUILayout.Label(R.Text(cur[0]), GUILayout.Width(50));
                }
                else GUILayout.Label(Summary(cur), GUILayout.Width(224));
                GUI.color = normal;
                GUILayout.FlexibleSpace();
                GUI.enabled = wasEnabled && set;
                if (GUILayout.Button(new GUIContent("game", "Back to the game's own value."), GUILayout.Width(50))) remove = def.Key;
                GUI.enabled = wasEnabled;
            }
            if (def.Kind != R.Kind.Number)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    GUI.enabled = wasEnabled && fromGame && !missing;
                    var names = def.Kind == R.Kind.Colour ? Channel : Axis;
                    for (int k = 0; k < cur.Length; k++)
                    {
                        GUILayout.Label(names[k], GUILayout.Width(14));
                        changed |= Slide(ref cur[k], def, def.Kind == R.Kind.Colour ? 88 : 170);
                    }
                    GUI.enabled = wasEnabled;
                }
            if (changed) { live.Look[def.Key] = cur; YieldIconStyle.Changed(); }
        }

        static bool Slide(ref float value, R.Look def, float width)
        {
            float v = GUILayout.HorizontalSlider(Mathf.Clamp(value, def.Min, def.Max), def.Min, def.Max, GUILayout.Width(width));
            // A value from the file may lie outside the slider: it stays as it is until the slider is moved.
            if (Mathf.Abs(v - Mathf.Clamp(value, def.Min, def.Max)) <= (def.Max - def.Min) * 0.0005f) return false;
            value = R.Clamp(def, v);
            return true;
        }

        static string Summary(float[] v)
        {
            var parts = new string[v.Length];
            for (int k = 0; k < v.Length; k++) parts[k] = R.Text(v[k]);
            return string.Join("  ", parts);
        }
    }
}
