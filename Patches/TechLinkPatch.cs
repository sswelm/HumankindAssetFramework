// TechLinkPatch.cs — the tech screen's links keep their elbows when two cards are close together (2026-12-12).
//
// The game routes a link from a prerequisite's card to a technology's card with one rounded elbow, but only while
// the technology's card starts right of the END of the prerequisite's card. Closer than that (fewer than five columns
// apart with the game's card) its code logs "Right-to-left links are not handled (yet?)" and draws one straight line
// from centre to centre: a slanted line across the tree. editor/TechLinkRules.cs holds the game's rule and what is
// done instead (an elbow where there is room for one, a vertical line where the cards sit above each other); this
// file writes that answer into the game's own path, so the game draws it with its own line, colour and fade.
//
// ONE hook: a prefix on TechnologyScreen_Links.Link.RebuildCurve (a private nested class; the game calls it when a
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
// Not covered: which links the screen culls (TechnologyScreen_Links.RefreshViewport hides a link by its two cards'
// positions, assuming the technology is right of its prerequisite). A link to a technology placed LEFT of its
// prerequisite can be hidden while part of it would be on screen, as the game's own centre-to-centre line was.

using System;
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
            object start = b.Start.GetValue(link), end = b.End.GetValue(link);
            if (start == null || end == null) return false;
            Rect s = (Rect)b.LinkableRect.Invoke(start, null), e = (Rect)b.LinkableRect.Invoke(end, null);
            var route = TechLinkRules.Plan(new TechLinkRules.Box(s.xMin, s.yMin, s.xMax, s.yMax),
                                           new TechLinkRules.Box(e.xMin, e.yMin, e.xMax, e.yMax), (float)b.Curviness.GetValue(link));
            if (route.GameOwn) return false;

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

            if (Plugin.Once("techlink:first"))
                Plugin.Log.LogInfo($"[TechLink] links between cards that are close together are routed with an elbow or a vertical line instead of the game's line from centre to centre (first: {NameOf(b, start)} -> {NameOf(b, end)})");
            return true;
        }

        static string NameOf(Bind b, object item)
        {
            try { return b.DefinitionName?.GetValue(item, null)?.ToString() ?? "?"; }
            catch { return "?"; }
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
            if (!TechLinks.On) return true;
            try { return !TechLinks.TryRoute(__instance); }
            catch (Exception ex)
            {
                // The game's code starts by clearing the path, so whatever was written so far is not drawn.
                // A failure inside a game method arrives wrapped by the reflection call: the cause is what is named
                // and what the once-only key is made of, or a second, different failure would never be logged.
                var cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Plugin.LogOnceWarning("techlink:route:" + cause.GetType().Name + ":" + (cause.TargetSite != null ? cause.TargetSite.Name : ""),
                                      "[TechLink] routing a link failed — the game's own line is drawn (first occurrence of this failure): " + cause);
                return true;
            }
        }
    }
}
