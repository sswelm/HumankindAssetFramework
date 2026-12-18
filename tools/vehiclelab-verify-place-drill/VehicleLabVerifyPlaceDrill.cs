using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

// Where the Vehicle Lab's Verify report opens, on the real windows of a temporary Unity editor (run by
// vehiclelab_verify_place_unity_drill.sh). The Lab is an unshown window with a place of its own and, in the last rows, a
// shown one in a dock area. The report is the real utility window, opened by the real VerifySelection, and its place is
// read from the native window (the container), not from the EditorWindow's own `position`. Unity keeps the last rect of
// both windows in the editor's preferences, which every Unity project on this machine shares: the drill puts the values
// it found back before it leaves. The rows with another screen need two screens; on one screen they do not run and the
// total says so.
public static class VehicleLabVerifyPlaceDrill
{
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly System.Text.StringBuilder log = new System.Text.StringBuilder();
    static readonly List<string> errors = new List<string>();
    static readonly List<Action> script = new List<Action>();
    static string output;
    static int failed, checks, step, settle, moves, ownDraws;
    static double deadline;
    static VehicleLabWindow lab;
    static Type reportType;
    static List<Rect> screens;
    static Rect here, there, parked, beforeDraw, beforeMove;   // the Lab's screen, the other one, where the report was parked, the report before the drill's draw, the report before Verify moved it
    static bool two;
    static Rect? putAt;   // where the drill itself is putting the report: set again while the editor settles, as a hand would leave it
    static bool labShown;   // the last rows show the Lab for real, as a window of its own
    // ContainerWindow keeps each floating window's rect under its type name (GetWindowID) + x, y, w, h (floats) and z (bool)
    static string[] prefIds;
    static readonly string[] prefRect = { "x", "y", "w", "h" };
    static readonly Dictionary<string, float> prefWas = new Dictionary<string, float>();
    static readonly Dictionary<string, bool> prefZoomWas = new Dictionary<string, bool>();

    static void Check(string name, bool ok, string detail = "")
    {
        checks++;
        log.AppendLine((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : "   [" + detail + "]"));
        if (!ok) failed++;
    }

    static string Show(Rect r) => "(" + r.x.ToString("0") + "," + r.y.ToString("0") + " " + r.width.ToString("0") + "x" + r.height.ToString("0") + ")";
    static bool On(Rect screen, Rect window) => screen.Contains(window.center);
    // the native window is the view plus its frame: a few points of slack
    static bool Over(Rect labRect, Rect window) => Mathf.Abs(window.center.x - labRect.center.x) <= 24f && Mathf.Abs(window.center.y - labRect.center.y) <= 24f;
    // against a docked window: its tab bar and frame shift the centre further
    static bool Near(Rect labWindow, Rect window) => Mathf.Abs(window.center.x - labWindow.center.x) <= 40f && Mathf.Abs(window.center.y - labWindow.center.y) <= 40f;
    static bool Inside(Rect screen, Rect window) => window.xMin >= screen.xMin - 16f && window.yMin >= screen.yMin - 16f && window.xMax <= screen.xMax + 16f && window.yMax <= screen.yMax + 16f;
    static bool SameSize(Rect a, Rect b) => Mathf.Abs(a.width - b.width) <= 1f && Mathf.Abs(a.height - b.height) <= 1f;
    static bool Same(Rect a, Rect b) => Mathf.Abs(a.x - b.x) <= 1f && Mathf.Abs(a.y - b.y) <= 1f && Mathf.Abs(a.width - b.width) <= 1f && Mathf.Abs(a.height - b.height) <= 1f;
    static Rect At(float cx, float cy, float w, float h) => new Rect(Mathf.Round(cx - w / 2f), Mathf.Round(cy - h / 2f), w, h);

    static EditorWindow Report() => Resources.FindObjectsOfTypeAll(reportType).Cast<EditorWindow>().FirstOrDefault();
    static Rect Native(EditorWindow w)
    {
        object host = typeof(EditorWindow).GetField("m_Parent", Any).GetValue(w);
        object container = host.GetType().GetProperty("window", Any).GetValue(host);
        return (Rect)container.GetType().GetProperty("position", Any).GetValue(container);
    }
    // The drill's own move of the report. One set is not enough across screens with different display scales (the window
    // keeps its pixels and arrives with another size in points), so Step sets the rect again until the next entry runs.
    static void Put(Rect rect) { putAt = rect; Report().position = rect; }
    static void MoveNative(EditorWindow w, Rect rect)
    {
        object host = typeof(EditorWindow).GetField("m_Parent", Any).GetValue(w);
        object container = host.GetType().GetProperty("window", Any).GetValue(host);
        container.GetType().GetProperty("position", Any).SetValue(container, rect);
    }
    static void Verify() => typeof(VehicleLabWindow).GetMethod("VerifySelection", Any).Invoke(lab, null);

    // every screen the editor names: probe a grid and keep each rect that holds its own probe
    static List<Rect> Screens()
    {
        var found = new List<Rect>();
        for (int y = -6000; y <= 6000; y += 300)
            for (int x = -12000; x <= 12000; x += 300)
            {
                var p = new Vector2(x, y);
                Rect r = InternalEditorUtility.GetBoundsOfDesktopAtPoint(p);
                if (r.width > 0f && r.height > 0f && r.Contains(p) && !found.Contains(r)) found.Add(r);
            }
        return found;
    }

    public static void Run()
    {
        var args = Environment.GetCommandLineArgs();
        output = args[Array.IndexOf(args, "-hafVerifyPlaceOutput") + 1];
        try
        {
            reportType = typeof(VehicleLabWindow).GetNestedType("VerifyReportWindow", BindingFlags.NonPublic | BindingFlags.Public);
            if (reportType == null) throw new InvalidOperationException("VehicleLabWindow has no VerifyReportWindow");
            prefIds = new[] { reportType.ToString(), typeof(VehicleLabWindow).ToString() };
            foreach (string id in prefIds)
            {
                foreach (string k in prefRect) if (EditorPrefs.HasKey(id + k)) prefWas[id + k] = EditorPrefs.GetFloat(id + k);
                if (EditorPrefs.HasKey(id + "z")) prefZoomWas[id] = EditorPrefs.GetBool(id + "z");
            }
            Application.logMessageReceived += (msg, stack, type) =>
            {
                if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert) errors.Add(type + ": " + msg);
            };
            screens = Screens();
            if (screens.Count == 0) throw new InvalidOperationException("the editor names no screen (GetBoundsOfDesktopAtPoint is empty everywhere)");
            here = screens.FirstOrDefault(s => s.Contains(new Vector2(60f, 60f)));
            if (here.width <= 0f) here = screens[0];
            two = screens.Count > 1;
            if (two) there = screens.First(s => s != here);
            log.AppendLine("      screens: " + string.Join(" ", screens.Select(Show)) + "; the Lab's " + Show(here) + (two ? ", the other " + Show(there) : ""));
            string rid = prefIds[0];
            log.AppendLine("      the report's place in the editor's preferences before the drill: " + (prefRect.All(k => prefWas.ContainsKey(rid + k))
                ? "(" + prefWas[rid + "x"].ToString("0") + "," + prefWas[rid + "y"].ToString("0") + " " + prefWas[rid + "w"].ToString("0") + "x" + prefWas[rid + "h"].ToString("0") + ")" : "none"));

            string path = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "verify_place_recipe.json");
            var size = new { x = 1f, y = 1f, z = 1f };
            var rows = new[] {
                new { name = "Hull", verts = 200, center = new { x = 0f, y = 0f, z = 0f }, size, role = 0, vis = -1 },
                new { name = "Mast", verts = 60, center = new { x = 0f, y = 0f, z = 2f }, size, role = 0, vis = -1 }
            };
            File.WriteAllText(path, JsonConvert.SerializeObject(new { srcFile = "unused.glb", outGlb = "unused_Spin.glb", minVerts = 1, parts = rows, boneParts = new object[0], useSourceRig = false }));
            lab = ScriptableObject.CreateInstance<VehicleLabWindow>();
            typeof(VehicleLabWindow).GetMethod("LoadRecipeFromPath", Any).Invoke(lab, new object[] { path });
            lab.position = At(here.center.x, here.center.y, 900f, 700f);
            foreach (var stray in Resources.FindObjectsOfTypeAll(reportType).Cast<EditorWindow>().ToArray()) stray.Close();

            Plan();
            deadline = EditorApplication.timeSinceStartup + 120;
            EditorApplication.update += Step;
        }
        catch (Exception ex) { Finish(ex); }
    }

    // Each entry checks what the entry before it did, then acts. Between two entries the editor runs a few updates, and
    // the report is drawn once by the drill (a hidden batch editor does not always draw a window on its own).
    static void Plan()
    {
        script.Add(() => Verify());
        script.Add(() =>
        {
            var r = Report();
            Check("Verify opens the report window", r != null);
            if (r == null) throw new InvalidOperationException("no report window: nothing further can be checked");
            Check("first open: the report is on the Lab's screen", On(here, Native(r)), "report " + Show(Native(r)) + ", Lab " + Show(lab.position));
            Rect n = Native(r);
            Put(new Rect(here.x + 60f, here.y + 90f, n.width, n.height));
        });
        script.Add(() =>
        {
            parked = Native(Report());
            Check("precondition: the report can be parked elsewhere on the Lab's screen, away from the Lab", On(here, parked) && !Over(lab.position, parked), "report " + Show(parked));
            Verify();
        });
        script.Add(() =>
        {
            Check("parked on the Lab's screen: a second Verify leaves the report where it was put", Same(Native(Report()), parked), "report " + Show(Native(Report())) + ", parked " + Show(parked));
            if (two) Put(At(there.center.x, there.center.y, 700f, 400f));
        });
        if (!two) return;
        script.Add(() =>
        {
            beforeMove = Native(Report());
            Check("precondition: the report can be put on the other screen", On(there, beforeMove), "report " + Show(beforeMove));
            Verify();
        });
        script.Add(() =>
        {
            Rect n = Native(Report()); Moved();
            Check("open on the other screen: Verify brings the report to the Lab's screen", On(here, n), "report " + Show(n));
            Check("open on the other screen: the report lands over the Lab", Over(lab.position, n), "report " + Show(n) + ", Lab " + Show(lab.position));
            Check("open on the other screen: the report keeps its size on the Lab's screen", SameSize(n, beforeMove), "report " + Show(n) + ", before " + Show(beforeMove));
            Put(At(there.center.x, there.center.y, 700f, 400f));
        });
        script.Add(() =>
        {
            Check("precondition: the report is on the other screen again", On(there, Native(Report())), "report " + Show(Native(Report())));
            Report().Close();
        });
        script.Add(() =>
        {
            Check("precondition: the report is closed", Report() == null);
            Verify();
            // straight after the press, before any draw: where Unity itself put the new window
            var r = Report();
            Check("precondition: Unity reopens the report where it was closed, on the other screen (the case the user reported)",
                r != null && On(there, Native(r)), r == null ? "no report" : "report " + Show(Native(r)));
        });
        script.Add(() =>
        {
            Rect n = Native(Report()); Moved();
            Check("closed on the other screen: Verify opens the report on the Lab's screen", On(here, n), "report " + Show(n));
            Check("closed on the other screen: the report lands over the Lab", Over(lab.position, n), "report " + Show(n) + ", Lab " + Show(lab.position));
            beforeMove = n;
            lab.position = At(there.center.x, there.center.y, 900f, 700f);
            Verify();
        });
        script.Add(() =>
        {
            Rect n = Native(Report()); Moved();
            Check("the Lab on the other screen: the report follows it there", On(there, n), "report " + Show(n));
            Check("the Lab on the other screen: the report lands over the Lab", Over(lab.position, n), "report " + Show(n) + ", Lab " + Show(lab.position));
            Check("the Lab on the other screen: the report keeps its size there", SameSize(n, beforeMove), "report " + Show(n) + ", before " + Show(beforeMove));
            // the Lab in the bottom right corner of the first screen, a part of it off the screen
            lab.position = At(here.xMax - 80f, here.yMax - 60f, 900f, 700f);
            Verify();
        });
        script.Add(() =>
        {
            Rect n = Native(Report()); Moved();
            Check("the Lab at the edge of its screen: the report comes to that screen", On(here, n), "report " + Show(n));
            Check("the Lab at the edge of its screen: the whole report is inside the screen", Inside(here, n), "report " + Show(n) + ", screen " + Show(here));
            // THE LAB AS A REAL WINDOW. Until here its place was a rect set on an unshown window. Shown, it sits in a dock
            // area of a window of its own, as in the user's editor, and Unity writes its `position` while it draws. The
            // drill moves the NATIVE window, as a drag would: the Lab's `position` still names the first screen until then.
            lab.Show(); labShown = true;
            MoveNative(lab, At(there.center.x, there.center.y, 900f, 700f));
            Put(At(here.center.x, here.center.y, 700f, 400f));   // the report on the first screen, whatever the rows above left
        });
        script.Add(() =>
        {
            Rect window = Native(lab);
            Check("precondition: a shown Lab can be put on the other screen, the report on the first", On(there, window) && On(here, Native(Report())), "Lab window " + Show(window) + ", report " + Show(Native(Report())));
            Check("a shown Lab's own position follows its window to the other screen", On(there, lab.position) && Near(window, lab.position), "position " + Show(lab.position) + ", Lab window " + Show(window));
            Verify();
        });
        script.Add(() =>
        {
            Rect n = Native(Report()), window = Native(lab); Moved();
            Check("a shown Lab on the other screen: the report comes to it", On(there, n), "report " + Show(n));
            Check("a shown Lab on the other screen: the report lands over the Lab", Near(window, n), "report " + Show(n) + ", Lab window " + Show(window));
        });
    }

    // a move the editor's own draw had already made before the drill drew the window
    static void Moved() { moves++; if (Same(beforeDraw, Native(Report()))) ownDraws++; }

    static void Step()
    {
        try
        {
            if (EditorApplication.timeSinceStartup > deadline) throw new TimeoutException("the drill did not finish (step " + step + ")");
            if (settle > 0)
            {
                settle--;
                if (putAt is Rect put && Report() != null && !Same(Native(Report()), put)) Report().position = put;
                if (settle == 5)
                {
                    if (labShown)
                    {
                        lab.SendEvent(new Event { type = EventType.Layout });
                        lab.SendEvent(new Event { type = EventType.Repaint });
                    }
                    var r = Report();
                    if (r != null)
                    {
                        beforeDraw = Native(r);
                        r.SendEvent(new Event { type = EventType.Layout });
                        r.SendEvent(new Event { type = EventType.Repaint });
                    }
                }
                return;
            }
            putAt = null;
            if (step < script.Count) { script[step++](); settle = 12; return; }
            EditorApplication.update -= Step;
            Check("no error or exception was logged", errors.Count == 0, string.Join(" | ", errors));
            Finish(null);
        }
        catch (Exception ex) { EditorApplication.update -= Step; Finish(ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex); }
    }

    static void Finish(Exception ex)
    {
        if (ex != null) { failed++; log.AppendLine("FAIL " + ex); }
        try
        {
            if (reportType != null) foreach (var open in Resources.FindObjectsOfTypeAll(reportType).Cast<EditorWindow>().ToArray()) open.Close();
            if (lab != null) { if (labShown) lab.Close(); else UnityEngine.Object.DestroyImmediate(lab); }
            if (prefIds != null)
                foreach (string id in prefIds)
                {
                    // closing saved the drill's last rects: the values found at the start go back
                    foreach (string k in prefRect) { if (prefWas.ContainsKey(id + k)) EditorPrefs.SetFloat(id + k, prefWas[id + k]); else EditorPrefs.DeleteKey(id + k); }
                    if (prefZoomWas.ContainsKey(id)) EditorPrefs.SetBool(id + "z", prefZoomWas[id]); else EditorPrefs.DeleteKey(id + "z");
                }
        }
        catch (Exception tidy) { failed++; log.AppendLine("FAIL tidying up: " + tidy); }
        if (moves > 0) log.AppendLine("      " + ownDraws + " of " + moves + " moves were made by the editor's own draw of the report, before the drill drew it");
        log.AppendLine("TOTAL checks " + checks + " failed " + failed + " screens " + (screens == null ? 0 : screens.Count));
        File.WriteAllText(output, log.ToString()); Debug.Log(log.ToString());
        EditorApplication.Exit(failed == 0 ? 0 : 1);
    }
}
