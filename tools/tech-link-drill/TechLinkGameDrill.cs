using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using HumankindAssetFramework;

// Drive the tech screen's link hook (Patches/TechLinkPatch.cs) on the installed game's own code without launching
// the game: TechnologyScreen_Links.Link.RebuildCurve, on links and cards built without their constructors.
//
// ONLY ON MONO. RebuildCurve reads Start.gameObject.name for its log line, an engine call: .NET Framework refuses
// to compile a method that names one outside a system module, so there the game's method can be neither run nor
// hooked. Mono, the game's own runtime, compiles it and resolves the engine call only when it is reached.
//
// NOT the game's code here:
//   - a card's rectangle comes from a table (TechnologyItem.GetLinkableRect reads the live widget);
//   - the three engine reads of the game's "Right-to-left links are not handled" log line (gameObject, name, the
//     log call) are replaced, so the branch behind it can run: its line from centre to centre is the control;
//   - the path's End() can be made to fail once, to plant a failure after the hook has written its pieces.
//
//   <exe> <Humankind_Data/Managed> <a scratch folder>      HAF_DRILL_STAGE=unknown: the link class of another shape
static class TechLinkGameDrill
{
    const BindingFlags ALL = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static string Managed;
    static int checks, fails;
    static void Check(string what, bool ok, string detail = "")
    {
        checks++;
        Console.WriteLine((ok ? "PASS  " : "FAIL  ") + what + (detail != "" ? "   [" + detail + "]" : ""));
        if (!ok) fails++;
    }

    sealed class ByReference : IEqualityComparer<object>   // a widget built without Unity has no identity of its own
    {
        public new bool Equals(object a, object b) => ReferenceEquals(a, b);
        public int GetHashCode(object o) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(o);
    }
    // In a class of its own: a field of a Unity type on the drill's class would have its type initializer load
    // UnityEngine before Main has installed the resolver that finds it in the game's folder.
    static class Cards { public static readonly Dictionary<object, UnityEngine.Rect> Rect = new Dictionary<object, UnityEngine.Rect>(new ByReference()); }
    static object rectThrowsOnceFor;   // a card whose rectangle read fails ONCE: the hook's read, not the game's after it
    static bool pathEndThrowsOnce;     // the path's End() fails ONCE: the hook's call, after it has written its pieces
    static int gaveUp;                 // how often the game's own "not handled" branch ran
    static readonly List<string> log = new List<string>();
    static string Log() => string.Join(" || ", log.ConvertAll(l => l.Split('\n')[0].Trim()));   // each entry's first line: an exception's stack is long

    static bool LinkableRectStub(object __instance, ref UnityEngine.Rect __result)
    {
        if (ReferenceEquals(__instance, rectThrowsOnceFor)) { rectThrowsOnceFor = null; throw new InvalidOperationException("planted: this card has no rectangle"); }
        __result = Cards.Rect[__instance];
        return false;
    }
    static bool PathEndStub()
    {
        if (!pathEndThrowsOnce) return true;
        pathEndThrowsOnce = false;
        throw new InvalidOperationException("planted: the path could not be closed");
    }
    static object NoGameObject(object component) => null;
    static string NoName(object unityObject) => "card";
    static void NotHandled(string message) { gaveUp++; }
    static IEnumerable<CodeInstruction> StubLogLine(IEnumerable<CodeInstruction> instructions)
    {
        var me = typeof(TechLinkGameDrill);
        int swapped = 0;
        foreach (var i in instructions)
        {
            if (i.operand is MethodInfo m)
            {
                string stub = m.Name == "get_gameObject" ? nameof(NoGameObject) : m.Name == "get_name" ? nameof(NoName)
                            : m.Name == "LogWarning" && m.GetParameters().Length == 1 ? nameof(NotHandled) : null;
                if (stub != null) { i.opcode = OpCodes.Call; i.operand = me.GetMethod(stub, ALL); swapped++; }
            }
            yield return i;
        }
        if (swapped != 5) throw new InvalidOperationException("RebuildCurve's log line: expected two gameObject reads, two name reads and one LogWarning, found " + swapped);
    }

    static Type tItem, tLink;
    // The game's card is 310 x 116 and its link curviness 40 (its prefabs); Y grows downwards on the tech screen.
    static UnityEngine.Rect Card(float x, float y) => new UnityEngine.Rect(x, y, 310f, 116f);
    static object Link(UnityEngine.Rect start, UnityEngine.Rect end, float curviness = 40f)
    {
        var link = FormatterServices.GetUninitializedObject(tLink);
        object a = FormatterServices.GetUninitializedObject(tItem), b = FormatterServices.GetUninitializedObject(tItem);
        // A Unity object without its native half is "== null" to Unity, and the game's SetCurviness tests its cards
        // that way before it rebuilds: give them a non-zero native pointer (never followed here).
        var native = typeof(UnityEngine.Object).GetField("m_CachedPtr", ALL) ?? throw new InvalidOperationException("UnityEngine.Object.m_CachedPtr not found");
        native.SetValue(a, new IntPtr(1)); native.SetValue(b, new IntPtr(1));
        Cards.Rect[a] = start; Cards.Rect[b] = end;
        SetUiRect(a, start); SetUiRect(b, end);
        tLink.GetField("Start", ALL).SetValue(link, a);
        tLink.GetField("End", ALL).SetValue(link, b);
        tLink.GetField("curviness", ALL).SetValue(link, curviness);
        return link;
    }
    static void SetUiRect(object item, UnityEngine.Rect rect)
    {
        // RefreshViewport reads only these managed fields through UITransform.X/Width. No engine call or stub:
        // position is the card's centre, as in the game's culling formula.
        var field = AccessTools.Field(tItem, "UITransform");
        var transform = FormatterServices.GetUninitializedObject(field.FieldType);
        AccessTools.Field(field.FieldType, "position").SetValue(transform, new UnityEngine.Vector3(rect.center.x, rect.center.y, 0));
        AccessTools.Field(field.FieldType, "widthHeight").SetValue(transform, new UnityEngine.Vector2(rect.width, rect.height));
        field.SetValue(item, transform);
    }
    static void MoveEnd(object link, UnityEngine.Rect end)
    {
        var item = tLink.GetField("End", ALL).GetValue(link);
        Cards.Rect[item] = end;
        SetUiRect(item, end);
    }
    static bool Viewport(object link, float minX, float maxX)
    {
        var screen = FormatterServices.GetUninitializedObject(tLink.DeclaringType);
        var field = AccessTools.Field(tLink.DeclaringType, "activeLinks");
        var links = (IList)Activator.CreateInstance(field.FieldType);
        links.Add(link); field.SetValue(screen, links);
        AccessTools.Method(tLink.DeclaringType, "RefreshViewport").Invoke(screen, new object[] { minX, maxX });
        return (bool)AccessTools.Field(tLink, "IsVisible").GetValue(link);
    }
    // The link's path after the game's RebuildCurve (with whatever hooks are applied): every piece, then where each
    // piece ends along the whole path (the game's End() sets that; the link's gradient runs along it).
    static string Rebuild(object link)
    {
        try { AccessTools.Method(tLink, "RebuildCurve").Invoke(link, null); }
        catch (TargetInvocationException ex) { var inner = ex.InnerException ?? ex; return "THREW " + inner.GetType().Name + ": " + inner.Message; }
        return PathOf(link);
    }
    static string PathOf(object link)
    {
        object path = tLink.GetField("PathBuilder", ALL).GetValue(link);
        var curves = path.GetType().GetProperty("Curves").GetValue(path, null) as IEnumerable;
        if (curves == null) return "(no path)";
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var pieces = new List<string>(); var ends = new List<string>();
        foreach (var c in curves)
        {
            Func<string, string> at = n => { var v = (UnityEngine.Vector2)c.GetType().GetField(n).GetValue(c); return "(" + v.x.ToString("R", inv) + "," + v.y.ToString("R", inv) + ")"; };
            string type = c.GetType().GetField("Type").GetValue(c).ToString();
            pieces.Add(type == "Linear" ? "L" + at("Start") + at("End")
                     : type == "Cubic" ? "C" + at("Start") + at("Control0") + at("Control1") + at("End") : type + "?");
            ends.Add(((float)c.GetType().GetField("EndAbscissa").GetValue(c)).ToString("0.###", inv));
        }
        return string.Join(" ", pieces) + " | " + string.Join(" ", ends);
    }
    // Expected paths, worked out by hand from the game's code (decompiled) and editor/TechLinkRules.cs for the cards
    // used below. After the bar: where each piece ends along the path, from the game's UpperBoundLength (a line its
    // length, the corner 40 + 0 + 40).
    const string FarElbow = "L(155,300)(155,98) C(155,98)(155,58)(155,58)(195,58) L(195,58)(400,58) | 0.415 0.579 1";      // 202 + 80 + 205 = 487
    const string CloseSlant = "L(155,358)(451,58) | 1";                                                                 // the game: centre to centre
    const string CloseElbow = "L(155,300)(155,98) C(155,98)(155,58)(155,58)(195,58) L(195,58)(296,58) | 0.527 0.736 1";   // 202 + 80 + 101 = 383

    static int Main(string[] args)
    {
        if (args.Length < 2 || !Directory.Exists(args[0]) || !Directory.Exists(args[1])) { Console.WriteLine("usage: <Humankind_Data/Managed> <scratch folder>"); return 2; }
        Managed = args[0];
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var f = Path.Combine(Managed, new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(f) ? Assembly.LoadFrom(f) : null;
        };
        return Run(args[1]);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string scratch)
    {
        bool mono = Type.GetType("Mono.Runtime") != null;
        Console.WriteLine("runtime: " + (mono ? "Mono" : ".NET Framework") + (IntPtr.Size == 8 ? " 64-bit" : " 32-bit"));
        if (!mono) { Console.WriteLine("DRILL FAIL (this drill runs on Mono only: .NET Framework cannot compile the game's RebuildCurve)"); return 1; }
        var cs = Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));
        tItem = cs.GetType("Amplitude.Mercury.UI.TechnologyItem", true);
        tLink = cs.GetType("Amplitude.Mercury.UI.TechnologyScreen_Links", true).GetNestedType("Link", ALL)
                ?? throw new InvalidOperationException("TechnologyScreen_Links.Link not found");

        var logSource = new BepInEx.Logging.ManualLogSource("drill");
        logSource.LogEvent += (s, e) => { log.Add(e.Level + ": " + e.Data); Console.WriteLine("      log " + e.Level + ": " + e.Data); };
        Plugin.Log = logSource;

        var me = typeof(TechLinkGameDrill);
        var h = new Harmony("drill");
        h.Patch(AccessTools.Method(tItem, "GetLinkableRect"), prefix: new HarmonyMethod(me.GetMethod(nameof(LinkableRectStub), ALL)));
        h.Patch(AccessTools.Method(tLink, "RebuildCurve"), transpiler: new HarmonyMethod(me.GetMethod(nameof(StubLogLine), ALL)));
        h.Patch(AccessTools.Method(tLink.GetField("PathBuilder", ALL).FieldType, "End"), prefix: new HarmonyMethod(me.GetMethod(nameof(PathEndStub), ALL)));

        Console.WriteLine("--- CONTROL: the game's own code, HAF's hook not applied ---");
        var far = Link(Card(0, 300), Card(400, 0));
        string vanillaFar = Rebuild(far);
        Check("vanilla, 400 right and higher (the cards do not overlap): up out of the top edge, one elbow, into the left edge",
              vanillaFar == FarElbow && gaveUp == 0, vanillaFar + " | gave up " + gaveUp);
        string vanillaLevel = Rebuild(Link(Card(0, 300), Card(400, 350)));
        Check("vanilla, shared height: one level line", vanillaLevel == "L(310,383)(400,383) | 1" && gaveUp == 0, vanillaLevel);
        var close = Link(Card(0, 300), Card(296, 0));
        string vanillaClose = Rebuild(close);
        Check("vanilla, FOUR COLUMNS right (296) and higher: 'not handled', one slanted line from centre to centre",
              vanillaClose == CloseSlant && gaveUp == 1, vanillaClose + " | gave up " + gaveUp);
        string vanillaAbove = Rebuild(Link(Card(0, 300), Card(148, 0)));
        Check("vanilla, two columns right and higher: slanted too", vanillaAbove == "L(155,358)(303,58) | 1" && gaveUp == 2, vanillaAbove + " | gave up " + gaveUp);

        if (Environment.GetEnvironmentVariable("HAF_DRILL_STAGE") == "viewport") return RunViewport(h, scratch);
        if (Environment.GetEnvironmentVariable("HAF_DRILL_STAGE") == "unknown")
        {
            // A process of its own: the hook resolves the link's members once, on the first link it meets.
            Console.WriteLine("--- the game's link class is not the one the hook knows (a game update) ---");
            log.Clear(); gaveUp = 0;
            Check("a link of an unknown shape is not taken over", !TechLinks.TryRoute(new object()));
            Check("    said once, as a warning that names the missing member",
                  log.Count == 1 && log[0].StartsWith("Warning: [TechLink] the tech screen's links stay the game's own") && log[0].Contains("Object.Start not found"), Log());
            var applied = h.CreateClassProcessor(typeof(Hk_TechLinkRoute)).Patch();
            Check("Hk_TechLinkRoute patched a method", applied != null && applied.Count > 0);
            log.Clear();
            string degradedClose = Rebuild(Link(Card(0, 300), Card(296, 0)));
            Check("    after that a link four columns apart is the game's own slanted line, drawn by the game's code, without another word",
                  degradedClose == CloseSlant && gaveUp == 1 && log.Count == 0, degradedClose + " | gave up " + gaveUp + " | log " + Log());
            string degradedFar = Rebuild(Link(Card(0, 300), Card(400, 0)));
            Check("    and a link the game routes itself is unchanged", degradedFar == FarElbow, degradedFar);
            return Verdict();
        }

        Console.WriteLine("--- HAF's hook, applied as the plugin applies it ---");
        { var applied = h.CreateClassProcessor(typeof(Hk_TechLinkRoute)).Patch(); Check("Hk_TechLinkRoute patched a method", applied != null && applied.Count > 0); }
        Check("    and said so", log.Count == 1 && log[0].StartsWith("Info: [TechLink] hooked TechnologyScreen_Links.Link.RebuildCurve"), Log());
        log.Clear(); gaveUp = 0;
        string hookedFar = Rebuild(far);
        Check("a link the game routes itself (400 right): the game's own path, piece for piece, and no word in the log",
              hookedFar == vanillaFar && log.Count == 0, hookedFar + " | log " + Log());
        string hookedLevel = Rebuild(Link(Card(0, 300), Card(400, 350)));
        Check("a level link the game routes itself: unchanged", hookedLevel == vanillaLevel, hookedLevel);
        string hookedClose = Rebuild(close);
        Check("FOUR COLUMNS right and higher: the game's elbow, into the left edge at 296 - on the link that held the slanted line",
              hookedClose == CloseElbow, hookedClose);
        Check("    the game's 'not handled' branch did not run", gaveUp == 0, "gave up " + gaveUp);
        Check("    the first routed link is in the log, once",
              log.Count == 1 && log[0].StartsWith("Info: [TechLink] links between cards that are close together"), Log());
        string again = Rebuild(close);
        Check("    rebuilt a second time: the same three pieces, nothing appended, nothing logged", again == CloseElbow && log.Count == 1, again);
        string lower = Rebuild(Link(Card(0, 0), Card(296, 300)));
        Check("four columns right and LOWER: down out of the bottom edge, the elbow, into the left edge",
              lower == "L(155,116)(155,318) C(155,318)(155,358)(155,358)(195,358) L(195,358)(296,358) | 0.527 0.736 1", lower);
        string above = Rebuild(Link(Card(0, 300), Card(148, 0)));
        Check("two columns right and higher (no room for an elbow): one vertical line at the middle of the shared width, edge to edge",
              above == "L(229,300)(229,116) | 1", above);
        string below = Rebuild(Link(Card(0, 0), Card(0, 300)));
        Check("the same column, lower: one vertical line down the middle", below == "L(155,116)(155,300) | 1", below);
        string edge = Rebuild(Link(Card(0, 0), Card(195, 300)));
        Check("the left edge exactly one elbow right of the middle (195): the curve ends on the card's edge, two pieces",
              edge == "L(155,116)(155,318) C(155,318)(155,358)(155,358)(195,358) | 0.716 1", edge);
        string oneShort = Rebuild(Link(Card(0, 0), Card(194, 300)));
        Check("one unit closer (194): vertical, at the middle of 194..310", oneShort == "L(252,116)(252,300) | 1", oneShort);
        string mirrored = Rebuild(Link(Card(0, 300), Card(-400, 0)));
        Check("a technology LEFT of its prerequisite and higher: the elbow mirrored, into its right edge",
              mirrored == "L(155,300)(155,98) C(155,98)(155,58)(155,58)(115,58) L(115,58)(-90,58) | 0.415 0.579 1", mirrored);
        string levelLeft = Rebuild(Link(Card(0, 300), Card(-500, 350)));
        Check("a technology left of its prerequisite at a shared height: one level line from left edge to right edge",
              levelLeft == "L(0,383)(-190,383) | 1", levelLeft);
        Check("    none of these ran the game's 'not handled' branch", gaveUp == 0, "gave up " + gaveUp);
        string overlapping = Rebuild(Link(Card(0, 300), Card(100, 350)));
        Check("overlapping cards: left to the game (centre to centre, through its 'not handled' branch)",
              overlapping == "L(155,358)(255,408) | 1" && gaveUp == 1, overlapping + " | gave up " + gaveUp);

        // one link through its life: the game's own route, ours, the game's again - the path is rebuilt, never added to
        var moving = Link(Card(0, 300), Card(400, 0));
        string m1 = Rebuild(moving); MoveEnd(moving, Card(296, 0));
        string m2 = Rebuild(moving); MoveEnd(moving, Card(148, 0));
        string m3 = Rebuild(moving); MoveEnd(moving, Card(400, 0));
        string m4 = Rebuild(moving);
        Check("a card moved 400 -> 296 -> 148 -> 400: the game's elbow, our elbow, the vertical line, the game's elbow again",
              m1 == FarElbow && m2 == CloseElbow && m3 == "L(229,300)(229,116) | 1" && m4 == FarElbow, m1 + " // " + m2 + " // " + m3 + " // " + m4);

        // the game's own caller: a link is bound with curviness 4 and the screen then sets its own (40), which
        // rebuilds from inside the game's code
        var bound = Link(Card(0, 300), Card(296, 0), 4f);
        string small = Rebuild(bound);
        Check("curviness 4 (a link before the screen sets its own): the same route with a corner of 4",
              small == "L(155,300)(155,62) C(155,62)(155,58)(155,58)(159,58) L(159,58)(296,58) | 0.621 0.642 1", small);   // 238 + 8 + 137 = 383
        AccessTools.Method(tLink, "SetCurviness").Invoke(bound, new object[] { 40f });
        Check("    the game's SetCurviness(40) rebuilds it through the hook", PathOf(bound) == CloseElbow, PathOf(bound));

        // a failure hands the link back to the game, whose code starts by clearing the path
        log.Clear(); gaveUp = 0;
        var failing = Link(Card(0, 300), Card(296, 0));
        rectThrowsOnceFor = tLink.GetField("Start", ALL).GetValue(failing);
        string afterThrow = Rebuild(failing);
        Check("a card whose rectangle cannot be read (planted, once): the game's own line is drawn",
              afterThrow == CloseSlant && gaveUp == 1 && rectThrowsOnceFor == null, afterThrow + " | gave up " + gaveUp);
        Check("    and the failure is in the log, as a warning",
              log.Count == 1 && log[0].StartsWith("Warning: [TechLink] routing a link failed") && log[0].Contains("planted: this card has no rectangle"), Log());
        string recovered = Rebuild(failing);
        Check("    the next rebuild of that link routes it again", recovered == CloseElbow, recovered);
        pathEndThrowsOnce = true;
        string halfWritten = Rebuild(failing);
        Check("a failure AFTER the elbow's pieces were written (planted in the path's End): the game's one line, no piece of ours left in it",
              halfWritten == CloseSlant && !pathEndThrowsOnce && gaveUp == 2, halfWritten + " | gave up " + gaveUp);
        Check("    a failure of another cause is logged too, by its cause",
              log.Count == 2 && log[1].StartsWith("Warning: [TechLink] routing a link failed") && log[1].Contains("planted: the path could not be closed"), Log());
        pathEndThrowsOnce = true;
        string sameAgain = Rebuild(failing);
        Check("    the same failure a second time: the game's line again, and no third line in the log",
              sameAgain == CloseSlant && !pathEndThrowsOnce && log.Count == 2, sameAgain + " | " + Log());

        // the switch: [Technologies] TechLinkElbows
        // BepInEx's ConfigFile opens its own core file when the class is first touched: point that at the scratch folder
        typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", ALL).SetValue(null, Path.Combine(scratch, "BepInEx.cfg"), null);
        var switches = new BepInEx.Configuration.ConfigFile(Path.Combine(scratch, "drill.cfg"), false);
        Plugin.TechLinkElbows = switches.Bind("Technologies", "TechLinkElbows", true, "drill");
        Plugin.TechLinkElbows.Value = false;
        gaveUp = 0;
        string off = Rebuild(close);
        Check("TechLinkElbows = false: the game's slanted line, drawn by the game's code", off == CloseSlant && gaveUp == 1, off + " | gave up " + gaveUp);
        Plugin.TechLinkElbows.Value = true;
        string on = Rebuild(close);
        Check("TechLinkElbows = true again: the elbow", on == CloseElbow && gaveUp == 1, on);
        return Verdict();
    }

    static bool RejectViewportShape(int stores)
    {
        var code = new List<CodeInstruction>();
        for (int i = 0; i < stores; i++) code.Add(new CodeInstruction(OpCodes.Stfld, AccessTools.Field(tLink, "IsVisible")));
        var generator = new DynamicMethod("viewportShape", typeof(void), Type.EmptyTypes).GetILGenerator();
        var rewritten = (IEnumerable<CodeInstruction>)AccessTools.Method(typeof(Hk_TechLinkViewport), "Transpiler").Invoke(null, new object[] { code, generator });
        int emitted = 0;
        try { foreach (var instruction in rewritten) emitted++; }
        catch (InvalidOperationException ex) { return emitted == 0 && ex.Message.Contains("expected one assignment"); }
        return false;
    }

    static int RunViewport(Harmony h, string scratch)
    {
        Console.WriteLine("--- viewport culling: the game's real RefreshViewport, with managed UITransform fields ---");
        h.CreateClassProcessor(typeof(Hk_TechLinkRoute)).Patch();
        var reverse = Link(Card(0, 300), Card(-400, 0));
        Rebuild(reverse);
        Check("CONTROL: the original viewport hides a mirrored elbow crossing x=100..200", !Viewport(reverse, 100, 200));
        var far = Link(Card(0, 300), Card(400, 0));
        var overlap = Link(Card(0, 300), Card(100, 350));
        Rebuild(far); Rebuild(overlap);
        float[] windows = { -500, -400, -10, 10, 150, 160, 320, 350, 710, 720 };
        var before = new List<bool>();
        for (int i = 0; i < windows.Length; i += 2)
        { before.Add(Viewport(far, windows[i], windows[i + 1])); before.Add(Viewport(overlap, windows[i], windows[i + 1])); }

        // Apply the viewport hook here after the unpatched control has exposed the defect.
        Check("a changed viewport method with no visibility store is refused before emitting any IL", RejectViewportShape(0));
        Check("a changed viewport method with two visibility stores is refused before emitting any IL", RejectViewportShape(2));
        var applied = h.CreateClassProcessor(typeof(Hk_TechLinkViewport)).Patch();
        Check("Hk_TechLinkViewport patched the game's RefreshViewport", applied != null && applied.Count == 1);
        Check("a mirrored elbow crossing the viewport stays visible", Viewport(reverse, 100, 200));
        Check("the mirrored elbow's horizontal leg stays visible", Viewport(reverse, -80, -20));
        Check("the mirrored elbow's vertical leg stays visible", Viewport(reverse, 154, 156));
        Check("the mirrored elbow's incoming edge stays visible", Viewport(reverse, -91, -89));
        Check("the mirrored elbow outside the viewport on the left stays hidden", !Viewport(reverse, -200, -150));
        Check("the mirrored elbow outside the viewport on the right stays hidden", !Viewport(reverse, 350, 400));
        var level = Link(Card(0, 300), Card(-500, 350)); Rebuild(level);
        Check("a mirrored level line crossing the viewport stays visible", Viewport(level, -100, -50));
        Check("a mirrored level line outside the viewport stays hidden", !Viewport(level, -400, -300));
        var upright = Link(Card(0, 300), Card(-74, 0)); Rebuild(upright);
        Check("a close upright link stays visible", Viewport(upright, 117, 119));
        bool unchanged = true; int n = 0;
        for (int i = 0; i < windows.Length; i += 2)
        { unchanged &= before[n++] == Viewport(far, windows[i], windows[i + 1]); unchanged &= before[n++] == Viewport(overlap, windows[i], windows[i + 1]); }
        Check("the game's own routes keep their original visibility across five viewports", unchanged);
        Check("a second viewport refresh hides the previous visible route when it moves off screen", !Viewport(reverse, 350, 400));
        Check("and returning to the route shows it again", Viewport(reverse, 100, 200));
        // The game refreshes the viewport every frame while the screen moves: the hook answers from what the last
        // REBUILD wrote, and reads no card there.
        rectThrowsOnceFor = tLink.GetField("Start", ALL).GetValue(reverse);
        Check("a viewport refresh reads no card's rectangle (a failing one is not touched, the route stays visible)", Viewport(reverse, 100, 200) && rectThrowsOnceFor != null);
        rectThrowsOnceFor = null;
        // ... so every rebuild must replace what is remembered. The mirrored route spans -90..155; the game's own test
        // for the same link moved to the right (400) hides it in -80..-20.
        MoveEnd(reverse, Card(400, 0)); Rebuild(reverse);
        Check("a link rebuilt as one the game routes itself gets the game's visibility again, not its old route's", !Viewport(reverse, -80, -20) && Viewport(reverse, 100, 200) && !TechLinks.Remembers(reverse));
        MoveEnd(reverse, Card(-400, 0)); Rebuild(reverse);
        Check("    rebuilt as the mirrored route: visible there again", Viewport(reverse, -80, -20));
        rectThrowsOnceFor = tLink.GetField("Start", ALL).GetValue(reverse);
        string failedRebuild = Rebuild(reverse);
        Check("a rebuild that fails (the game's own line is drawn) leaves nothing remembered: the game's visibility",
              failedRebuild == "L(155,358)(-245,58) | 1" && rectThrowsOnceFor == null && !Viewport(reverse, -80, -20), failedRebuild);
        Rebuild(reverse);
        Check("    the next rebuild routes it and it is visible again", Viewport(reverse, -80, -20));
        // The game clears a link's path in Link.Unbind (its presentation shutting down; a pooled link before it is
        // bound to other cards): what is remembered of the path goes with it.
        {
            var appliedUnbind = h.CreateClassProcessor(typeof(Hk_TechLinkUnbind)).Patch();
            Check("Hk_TechLinkUnbind patched the game's Link.Unbind", appliedUnbind != null && appliedUnbind.Count == 1);
            var gone = Link(Card(0, 300), Card(-400, 0)); Rebuild(gone);
            int held = TechLinks.Remembered;
            bool remembered = TechLinks.Remembers(gone);
            AccessTools.Method(tLink, "Unbind").Invoke(gone, null);
            Check("the game's Link.Unbind clears the path, and the link is forgotten with it",
                  remembered && !TechLinks.Remembers(gone) && TechLinks.Remembered == held - 1 && PathOf(gone).StartsWith(" |"), "remembered before " + remembered + ", after " + TechLinks.Remembers(gone) + ", path [" + PathOf(gone) + "]");
        }
        // HAF's session re-arm is not tied to the tech screen: one that comes while the links are bound must leave
        // what is remembered alone (the paths stay drawn until the next load).
        {
            int cleared = SessionState.Reset(SessionScope.Model);
            Check("a session re-arm leaves the remembered routes alone: the mirrored elbow is still kept visible",
                  cleared > 0 && TechLinks.Remembers(reverse) && Viewport(reverse, -80, -20), "collections cleared " + cleared + ", remembered " + TechLinks.Remembers(reverse));
        }
        // What a refresh costs: 334 links off screen, as the ENC tree has them. The collector's counter moves in 4 KB
        // blocks, so a batch is 2,000 refreshes: one block is then 2 bytes a refresh, and one small object allocated
        // per refresh fills a dozen. (Batches of 25 passed a planted object per refresh; review of PR #368.)
        {
            var screen = FormatterServices.GetUninitializedObject(tLink.DeclaringType);
            var field = AccessTools.Field(tLink.DeclaringType, "activeLinks");
            var own = (IList)Activator.CreateInstance(field.FieldType); var ours = (IList)Activator.CreateInstance(field.FieldType);
            for (int i = 0; i < 334; i++)
            {
                var g = Link(Card(i * 400, 300), Card(i * 400 + 400, i % 4 == 0 ? 0 : 350)); Rebuild(g); own.Add(g);
                var m = Link(Card(i * 400, 300), Card(i * 400 - 400, 0)); Rebuild(m); ours.Add(m);
            }
            var refresh = (Action<float, float>)Delegate.CreateDelegate(typeof(Action<float, float>), screen, AccessTools.Method(tLink.DeclaringType, "RefreshViewport"));
            Func<IList, float, float, long> bytesPerRefresh = (links, minX, maxX) =>
            {
                field.SetValue(screen, links);
                for (int i = 0; i < 50; i++) refresh(minX, maxX);
                long least = long.MaxValue;   // bytes over one batch of 2,000 refreshes; no batch without a collection = MaxValue = FAIL
                for (int batch = 0; batch < 6; batch++)
                {
                    int collections = GC.CollectionCount(0); long before = GC.GetTotalMemory(false);
                    for (int i = 0; i < 2000; i++) refresh(minX, maxX);
                    long after = GC.GetTotalMemory(false);
                    if (GC.CollectionCount(0) == collections && after >= before) least = Math.Min(least, after - before);
                }
                return least;
            };
            Func<IList, int> shown = links => { int c = 0; foreach (var l in links) if ((bool)AccessTools.Field(tLink, "IsVisible").GetValue(l)) c++; return c; };
            long ownBytes = bytesPerRefresh(own, -9000f, -7080f);
            Check("a refresh over 334 hidden links the game routes itself allocates nothing", ownBytes == 0 && shown(own) == 0, ownBytes + " bytes over 2,000 refreshes, " + shown(own) + " visible");
            long oursBytes = bytesPerRefresh(ours, -9000f, -7080f);
            Check("a refresh over 334 hidden links routed here allocates nothing", oursBytes == 0 && shown(ours) == 0, oursBytes + " bytes over 2,000 refreshes, " + shown(ours) + " visible");
            // the mirrored routes of links 0..4 span -90..155, 310..555, 710..955, 1110..1355, 1510..1755: this window meets the first three
            long crossing = bytesPerRefresh(ours, 100f, 800f);
            Check("    the same links with three of their routes in view: those three visible, nothing allocated", crossing == 0 && shown(ours) == 3, crossing + " bytes over 2,000 refreshes, " + shown(ours) + " visible");
        }
        typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", ALL).SetValue(null, Path.Combine(scratch, "BepInEx.cfg"), null);
        var switches = new BepInEx.Configuration.ConfigFile(Path.Combine(scratch, "viewport.cfg"), false);
        Plugin.TechLinkElbows = switches.Bind("Technologies", "TechLinkElbows", true, "drill");
        // The switch turned off at run time: the game rebuilds no link for it, so the mirrored elbow is still what
        // is drawn, and what is drawn is what is judged. The next rebuild draws the game's line and forgets.
        Plugin.TechLinkElbows.Value = false;
        Check("TechLinkElbows=false, no rebuild: the mirrored elbow is still drawn and still kept visible", Viewport(reverse, 100, 200) && TechLinks.Remembers(reverse));
        string offRebuilt = Rebuild(reverse);
        Check("    rebuilt with the switch off: the game's line, the game's visibility, nothing remembered",
              offRebuilt == "L(155,358)(-245,58) | 1" && !Viewport(reverse, 100, 200) && !TechLinks.Remembers(reverse), offRebuilt);
        Plugin.TechLinkElbows.Value = true;
        Check("TechLinkElbows=true, no rebuild: still the game's line and the game's visibility", !Viewport(reverse, 100, 200));
        Rebuild(reverse);
        Check("    rebuilt with the switch on: the mirrored route, visible again", Viewport(reverse, 100, 200) && TechLinks.Remembers(reverse));
        return Verdict();
    }

    static int Verdict()
    {
        Console.WriteLine(checks + " checks, " + fails + " failed");
        Console.WriteLine(fails == 0 ? "DRILL PASS" : "DRILL FAIL (" + fails + ")");
        return fails == 0 ? 0 : 1;
    }
}
