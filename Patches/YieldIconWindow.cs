// YieldIconWindow.cs — the dialog of the yield icon restyle (2026-12-09, docs/Yield-Icons.md).
//
// Opened by the "Yield icons" button of the F8 window. It edits YieldIconStyle.Live in place: every change shows on
// the map at once, and nothing reaches haf_yield_icons.json until Save. The values it starts from are the game's
// own, read from the live materials.

using System.Collections.Generic;
using UnityEngine;
using R = HumankindAssetFramework.YieldIconRules;

namespace HumankindAssetFramework
{
    internal static class YieldIconWindow
    {
        internal static bool Open;

        const float Width = 500f, Height = 660f;
        static Rect rect = new Rect(600, 60, Width, Height);
        static Vector2 scroll;
        static GUIStyle wrap;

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
            foreach (var l in YieldIconStyle.IconLines) GUILayout.Label("  " + l, wrap);
            if (YieldIconStyle.LeftLines.Count > 0)
            {
                GUI.color = new Color(1f, 0.85f, 0.5f);
                foreach (var l in YieldIconStyle.LeftLines) GUILayout.Label("  not used - " + l, wrap);
                GUI.color = normal;
            }
            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Read the files again", "After you changed or added a PNG."), GUILayout.Width(150))) YieldIconStyle.ReadIconsAgain();
                if (GUILayout.Button(new GUIContent("Export the game's icons", "Writes every icon of the game's sheet to the folder's 'game' subfolder, to paint over."), GUILayout.Width(170)))
                    YieldIconStyle.ExportGameIcons();
                GUILayout.FlexibleSpace();
                GUILayout.Label("Detail:");
                int scale = GUILayout.Toolbar(live.SheetScale == 2 ? 1 : 0, ScaleNames, GUILayout.Width(90)) == 1 ? 2 : 1;
                if (scale != live.SheetScale) { live.SheetScale = scale; YieldIconStyle.Changed(); }
            }
            if (YieldIconStyle.ExportStatus.Length > 0) GUILayout.Label(YieldIconStyle.ExportStatus, wrap);

            // ---- the look ----
            GUILayout.Space(6);
            GUILayout.Label("Disc and number", GUI.skin.box, GUILayout.ExpandWidth(true));
            for (int i = 0; i < R.Looks.Length; i++) LookRow(i, live, normal);

            GUILayout.EndScrollView();

            using (new GUILayout.HorizontalScope())
            {
                if (GUILayout.Button(new GUIContent("Save", "Writes " + R.FileName + " in BepInEx/config. It is read at every launch."), GUILayout.Width(80))) YieldIconStyle.SaveFile();
                if (GUILayout.Button(new GUIContent("Back to saved", "Drops what was changed since the last Save."), GUILayout.Width(110))) YieldIconStyle.ReadFile();
                if (GUILayout.Button(new GUIContent("Game's look", "Takes out every value below. The pictures and the on/off box stay."), GUILayout.Width(100)))
                { live.Look.Clear(); YieldIconStyle.Changed(); }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Close", GUILayout.Width(70))) Open = false;
            }
            if (!string.IsNullOrEmpty(GUI.tooltip)) GUILayout.Label(GUI.tooltip, wrap);
            GUI.DragWindow(new Rect(0, 0, 10000, 24));
        }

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
        // shows the game's own, in grey.
        static void LookRow(int i, R.Settings live, Color normal)
        {
            var def = R.Looks[i];
            bool set = live.Look.TryGetValue(def.Key, out var mine) && mine != null && mine.Length == def.Size;
            var own = YieldIconStyle.OwnValue(i, out bool fromGame);
            var cur = new float[def.Size];
            for (int k = 0; k < cur.Length; k++) cur[k] = set ? mine[k] : own[k];
            bool changed = false;

            using (new GUILayout.HorizontalScope())
            {
                GUI.color = set ? normal : new Color(0.75f, 0.75f, 0.75f);
                GUILayout.Label(new GUIContent(def.Label, def.Property + (fromGame ? "" : " (the game's value is not read yet: load a game)")), GUILayout.Width(170));
                if (def.Kind == R.Kind.Colour)
                {
                    var box = GUILayoutUtility.GetRect(34, 18, GUILayout.Width(34));
                    GUI.color = new Color(cur[0], cur[1], cur[2], 1f);
                    GUI.DrawTexture(box, Texture2D.whiteTexture);
                    GUI.color = set ? normal : new Color(0.75f, 0.75f, 0.75f);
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
                if (set && GUILayout.Button(new GUIContent("game", "Back to the game's own value."), GUILayout.Width(50)))
                { live.Look.Remove(def.Key); YieldIconStyle.Changed(); return; }
            }
            if (def.Kind != R.Kind.Number)
                using (new GUILayout.HorizontalScope())
                {
                    GUILayout.Space(24);
                    var names = def.Kind == R.Kind.Colour ? Channel : Axis;
                    for (int k = 0; k < cur.Length; k++)
                    {
                        GUILayout.Label(names[k], GUILayout.Width(14));
                        changed |= Slide(ref cur[k], def, def.Kind == R.Kind.Colour ? 92 : 170);
                    }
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
