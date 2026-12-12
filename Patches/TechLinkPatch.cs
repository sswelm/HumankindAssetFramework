// TechLinkPatch.cs — the tech screen's links keep their elbows when two cards are close together (2026-12-12).
//
// The game routes a link from a prerequisite's card to a technology's card with one rounded elbow, but only while
// the technology's card starts right of the END of the prerequisite's card. Closer than that (fewer than five columns
// apart with the game's card) its code logs "Right-to-left links are not handled (yet?)" and draws one straight line
// from centre to centre: a slanted line across the tree. editor/TechLinkRules.cs holds the game's rule and what is
// done instead (an elbow where there is room for one, a vertical line where the cards sit above each other); this
// file writes that answer into the game's own path, so the game draws it with its own line, colour and fade.
//
// A prefix on TechnologyScreen_Links.Link.RebuildCurve (a private nested class; the game calls it when a
// link is bound, when its curviness is set and when a card changes size). The prefix takes a link over ONLY where the
// game gives up (TechLinkRules.Route.GameOwn is false); every link the game routes itself runs the game's code,
// untouched. Presentation only, MAIN thread, nothing saved: switch [Technologies] TechLinkElbows off, or remove the
// plugin, and the links are the game's again the next time they are built, which is when a game is loaded (the
// screen binds its links once, as the game's presentation starts; opening the screen rebuilds nothing).
//
// The game's path is a struct (Amplitude.UI.PathBuilder) on a private class, so it is read as a boxed copy, filled
// through its own methods and written back. A failure anywhere returns the link to the game's code, which starts by
// clearing the path: a half-written one is never drawn.
//
// RefreshViewport also needs to recognize the new routes: its original test assumes Start is left of End. A
// transpiler preserves that test and keeps a link visible when our route intersects the viewport as well. The game
// runs it every frame while the screen moves, over every link, so it answers from the X extent kept when the path
// was written (TechLinks.routed) and never from the cards: no reflection and no allocation there. The extent lives
// exactly as long as the path it belongs to: the game writes a link's path in RebuildCurve and clears it in
// Link.Unbind, and both forget it first (the prefix here, and Hk_TechLinkUnbind).

using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace HumankindAssetFramework
{
    internal static class TechLinks
    {
        sealed class Bind
        {
            public readonly FieldInfo Start, End, Path, Curviness;
            public readonly MethodInfo LinkableRect, PathStart, LineTo, BezierTo, PathEnd;
            public readonly PropertyInfo DefinitionName;   // for the one log line; null = the line names no technology
            public Bind(Type link)
            {
                Start = LinkField(link, "Start");
                End = LinkField(link, "End");
                Path = LinkField(link, "PathBuilder");
                Curviness = LinkField(link, "curviness");
                LinkableRect = LinkMethod(Start.FieldType, "GetLinkableRect");
                Type path = Path.FieldType, point = typeof(Vector2);
                PathStart = LinkMethod(path, "Start", point);
                LineTo = LinkMethod(path, "AbsoluteLineTo", point);
                BezierTo = LinkMethod(path, "AbsoluteBezierTo", point, point, point);
                PathEnd = LinkMethod(path, "End");
                if (End.FieldType != Start.FieldType || LinkableRect.ReturnType != typeof(Rect) || Curviness.FieldType != typeof(float) || !path.IsValueType)
                    throw new InvalidOperationException("a link's cards, their rectangle, its curviness or its path no longer have the shape this hook was written for");
                DefinitionName = AccessTools.Property(Start.FieldType, "TechnologyDefinitionName");
            }
            // names of their own: the binding gate follows a helper by NAME
            static FieldInfo LinkField(Type t, string name) =>
                AccessTools.Field(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name} not found");
            static MethodInfo LinkMethod(Type t, string name, params Type[] parameters) =>
                AccessTools.Method(t, name, parameters) ?? throw new InvalidOperationException($"{t.Name}.{name}({parameters.Length} argument(s)) not found");
        }

        [MainThread("the tech screen's link rebuild")] [ProcessLived("the link's members, resolved once")]
        static Bind bind;
        [MainThread("the tech screen's link rebuild")] [ProcessLived("set when the link's members did not resolve: the links stay the game's, said once")]
        static bool unusable;

        internal static bool On => Plugin.TechLinkElbows == null || Plugin.TechLinkElbows.Value;

        static bool TryPlan(Bind b, object link, out TechLinkRules.Route route)
        {
            route = default;
            object start = b.Start.GetValue(link), end = b.End.GetValue(link);
            if (start == null || end == null) return false;
            Rect s = (Rect)b.LinkableRect.Invoke(start, null), e = (Rect)b.LinkableRect.Invoke(end, null);
            route = TechLinkRules.Plan(new TechLinkRules.Box(s.xMin, s.yMin, s.xMax, s.yMax),
                                       new TechLinkRules.Box(e.xMin, e.yMin, e.xMax, e.yMax), (float)b.Curviness.GetValue(link));
            return true;
        }

        // The X extent of each path THIS hook wrote, kept from the rebuild that wrote it. The game writes a link's
        // path in RebuildCurve and clears it in Link.Unbind, nowhere else, and both forget the entry first: it is
        // exactly as fresh as what is drawn, and the table holds bound links only (the game unbinds every link when
        // its presentation shuts down). RefreshViewport runs every frame while the tech screen moves, over every
        // link: it must not read a rectangle, reflect or allocate there.
        // Measured 2026-12-12 on Unity's Mono, 334 links off screen, none of them routed here: the game alone 0.004 ms
        // and 0 bytes per refresh; planning each hidden link again at every refresh 0.62 ms and 54 KB.
        // NOT session-scoped: HAF's re-arm is not tied to the tech screen, and one that came after the links were
        // bound would drop every extent while the paths stay drawn until the next load (review of PR #368).
        struct Extent { public float MinX, MaxX; }
        [MainThread("the tech screen's link rebuild, unbind and viewport refresh")]
        [ProcessLived("link -> the X extent of the path this hook wrote into it; an entry leaves at that link's next rebuild or unbind, so only bound links are held")]
        static readonly Dictionary<object, Extent> routed = new Dictionary<object, Extent>();

        /// <summary>Every rebuild and every unbind starts here: whatever path the link has next, the old extent is not its extent.</summary>
        internal static void Forget(object link) { if (routed.Count != 0 && link != null) routed.Remove(link); }

        /// <summary>True while the link's drawn path is one this hook wrote (the drill reads it).</summary>
        internal static bool Remembers(object link) => link != null && routed.ContainsKey(link);
        internal static int Remembered => routed.Count;

        // Called only at RefreshViewport's visibility assignment. Only expands visibility, and only for a link whose
        // drawn path this hook wrote: the game's own routes keep the game's test. One lookup for a link the game's
        // test hides; nothing while no link is routed here. NOT gated on the switch: with the switch turned off at
        // run time the paths written here stay drawn until their next rebuild, and what is drawn is what is judged.
        internal static bool KeepVisible(object link, bool visible, float minX, float maxX)
        {
            if (visible || routed.Count == 0 || link == null) return visible;
            // every piece, the Bezier's control points included, lies between the path's first and last X
            return routed.TryGetValue(link, out var extent) ? extent.MinX <= maxX && extent.MaxX >= minX : visible;
        }

        /// <summary>
        /// True = the link's path was written here (the game's own code must not run); false = this is a link the
        /// game routes itself, or one nothing better is known for: the game's code runs untouched.
        /// </summary>
        internal static bool TryRoute(object link)
        {
            if (unusable || link == null) return false;
            Bind b = bind;
            if (b == null)
            {
                try { bind = b = new Bind(link.GetType()); }
                catch (Exception ex)
                {
                    unusable = true;
                    Plugin.Log.LogWarning("[TechLink] the tech screen's links stay the game's own (straight lines between cards that are close together): " + ex.Message);
                    return false;
                }
            }
            if (!TryPlan(b, link, out var route) || route.GameOwn) return false;

            object path = b.Path.GetValue(link);   // a boxed copy of the struct: filled here, written back below
            b.PathStart.Invoke(path, new object[] { new Vector2(route.FromX, route.FromY) });
            if (route.Elbow)
            {
                var corner = new Vector2(route.CornerX, route.CornerY);
                b.LineTo.Invoke(path, new object[] { new Vector2(route.BeforeX, route.BeforeY) });
                b.BezierTo.Invoke(path, new object[] { corner, corner, new Vector2(route.AfterX, route.AfterY) });
            }
            b.LineTo.Invoke(path, new object[] { new Vector2(route.ToX, route.ToY) });
            b.PathEnd.Invoke(path, null);
            b.Path.SetValue(link, path);
            routed[link] = new Extent { MinX = Math.Min(route.FromX, route.ToX), MaxX = Math.Max(route.FromX, route.ToX) };

            if (Plugin.Once("techlink:first"))
                Plugin.Log.LogInfo($"[TechLink] links between cards that are close together are routed with an elbow or a vertical line instead of the game's line from centre to centre (first: {NameOf(b, b.Start.GetValue(link))} -> {NameOf(b, b.End.GetValue(link))})");
            return true;
        }

        static string NameOf(Bind b, object item)
        {
            try { return b.DefinitionName?.GetValue(item, null)?.ToString() ?? "?"; }
            catch { return "?"; }
        }
    }

    [HarmonyPatch] internal static class Hk_TechLinkViewport
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.TechScreenLinks;
            var m = t != null ? AccessTools.Method(t, "RefreshViewport", new[] { typeof(float), typeof(float) }) : null;
            if (m != null) Plugin.Log.LogInfo("[TechLink] hooked TechnologyScreen_Links.RefreshViewport (keep rerouted links visible across the viewport)");
            else Plugin.Log.LogWarning("[TechLink] NOT found: TechnologyScreen_Links.RefreshViewport — the game's culling may hide links to the left");
            return m;
        }

        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = new List<CodeInstruction>(instructions);
            var visible = AccessTools.Field(GameBinding.TechScreenLink, "IsVisible");
            int stores = 0;
            foreach (var instruction in code)
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, visible)) stores++;
            // Refuse an unfamiliar method before emitting anything. Plugin's per-hook error log names the failure;
            // routing remains available, and visibility remains the game's original test.
            if (visible == null || stores != 1)
                throw new InvalidOperationException("RefreshViewport: expected one assignment to Link.IsVisible, found " + stores);
            var result = generator.DeclareLocal(typeof(bool));
            Func<object, bool, float, float, bool> keepVisible = TechLinks.KeepVisible;
            var keep = keepVisible.Method;
            foreach (var instruction in code)
            {
                if (instruction.opcode == OpCodes.Stfld && Equals(instruction.operand, visible))
                {
                    // stack: link, visible -> link, link, visible, minX, maxX -> link, correctedVisible
                    var save = new CodeInstruction(OpCodes.Stloc, result);
                    save.labels.AddRange(instruction.labels); instruction.labels.Clear();
                    save.blocks.AddRange(instruction.blocks); instruction.blocks.Clear();
                    yield return save;
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Ldloc, result);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call, keep);
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch] internal static class Hk_TechLinkRoute
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.TechScreenLink;
            var m = t != null ? AccessTools.Method(t, "RebuildCurve") : null;
            if (m != null) Plugin.Log.LogInfo("[TechLink] hooked TechnologyScreen_Links.Link.RebuildCurve (a link between cards that are close together keeps its elbow)");
            else Plugin.Log.LogWarning("[TechLink] NOT found: TechnologyScreen_Links.Link.RebuildCurve — links between cards that are close together stay straight lines from centre to centre (vanilla)");
            return m;
        }

        // false = skip the game's code (the path was written here). Runs twice per link when the tech screen binds
        // its links (Link.Bind builds with the class's own curviness of 4, then the screen sets its 40 and
        // SetCurviness builds again; only the second path is ever drawn), and again when a card changes size.
        static bool Prefix(object __instance)
        {
            TechLinks.Forget(__instance);
            if (!TechLinks.On) return true;
            try { return !TechLinks.TryRoute(__instance); }
            catch (Exception ex)
            {
                // The game's code starts by clearing the path, so whatever was written so far is not drawn.
                // A failure inside a game method arrives wrapped by the reflection call: the cause is what is named
                // and what the once-only key is made of, or a second, different failure would never be logged.
                TechLinks.Forget(__instance);   // the game's line is what is drawn next: nothing of ours to remember
                var cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Plugin.LogOnceWarning("techlink:route:" + cause.GetType().Name + ":" + (cause.TargetSite != null ? cause.TargetSite.Name : ""),
                                      "[TechLink] routing a link failed — the game's own line is drawn (first occurrence of this failure): " + cause);
                return true;
            }
        }
    }
    // The game clears a link's path in Link.Unbind (when the screen's presentation shuts down, and before a pooled
    // link is bound to other cards): the extent kept for that path goes with it. Without this hook nothing drawn is
    // wrong - an unbound link is in no list the viewport walks, and its next bind rebuilds it, which forgets too -
    // the table would only keep unbound links, and what they hold, until then.
    [HarmonyPatch] internal static class Hk_TechLinkUnbind
    {
        static MethodBase TargetMethod()
        {
            var t = GameBinding.TechScreenLink;
            var m = t != null ? AccessTools.Method(t, "Unbind", Type.EmptyTypes) : null;
            if (m != null) Plugin.Log.LogInfo("[TechLink] hooked TechnologyScreen_Links.Link.Unbind (an unbound link is forgotten)");
            else Plugin.Log.LogWarning("[TechLink] NOT found: TechnologyScreen_Links.Link.Unbind — a rerouted link is remembered until it is bound again (a little memory; nothing drawn changes)");
            return m;
        }

        static void Prefix(object __instance) => TechLinks.Forget(__instance);
    }
}
