// TechLinkRules.cs — where a tech screen link runs between two cards (2026-12-12).
//
// No game type, no Unity type, no reflection: the tests drive the rule directly.
//
// ONE SOURCE, TWO ASSEMBLIES. This file lives in editor/ and is compiled twice: by Unity into the authoring package
// (the Tech Tree window draws its links with it), and by the plugin's project, which links it
// (HumankindAssetFramework.csproj; Patches/TechLinkPatch.cs writes the answer into the game's own path). What the
// window draws is therefore what the game draws with the plugin. Keep it to C# 9 and to System.
//
// What the game does (TechnologyScreen_Links.Link.RebuildCurve, decompiled 2026-12-12). S is the prerequisite's
// card, E the technology's card, both as the rectangles TechnologyItem.GetLinkableRect returns:
//   1. S ends left of E's left edge (S.xMax <= E.xMin) and they share no height: out of the middle of S's top or
//      bottom edge (the one that faces E), straight to the height of E's middle, round an elbow (a cubic Bezier with
//      both control points on the corner, radius `curviness`, cut down to the room there is), then along to the
//      middle of E's left edge.
//   2. S ends left of E's left edge and they share some height: one horizontal line at the middle of the shared
//      height, from S's right edge to E's left edge.
//   3. Anything else (S.xMax > E.xMin): the game logs "Right-to-left links are not handled (yet?)" and draws ONE
//      STRAIGHT LINE from S's centre to E's centre. With the game's card (310 wide) and column step (74) that is
//      every technology placed fewer than five columns right of a prerequisite: a slanted line across the screen.
//
// What this file adds is case 3. Cases 1 and 2 are returned exactly as the game computes them and marked GameOwn:
// the plugin's hook leaves those links to the game's own code.
//   3a. They share no height and E's left edge is at least one elbow right of S's middle: the game's own elbow of
//       case 1 (it only needs E's left edge to be right of S's MIDDLE, where it starts, not right of S's end).
//   3b. They share no height and E's right edge is at least one elbow left of S's middle: the same elbow mirrored,
//       into the middle of E's right edge.
//   3c. They share no height and neither elbow has room (E sits above or below S): one vertical line at the middle of
//       the width they share, from S's facing edge to E's facing edge. The upright twin of case 2.
//   3d. They share some height and E ends left of S's left edge: the mirror of case 2, from S's left edge to E's
//       right edge.
//   3e. The cards overlap: the game's own line from centre to centre (GameOwn; nothing sensible to draw).
// "One elbow" is the curviness, not below 0 and at most half of S's width, so one of 3a, 3b and 3c always applies.
//
// The rule never asks which way the Y axis points: "the edge that faces E" is S.yMin when E's yMax is below S's
// yMin and S.yMax otherwise, as in the game's code.

using System;

namespace HumankindAssetFramework
{
    internal static class TechLinkRules
    {
        /// <summary>A card's rectangle, as TechnologyItem.GetLinkableRect gives it.</summary>
        internal struct Box
        {
            public float XMin, YMin, XMax, YMax;
            public Box(float xMin, float yMin, float xMax, float yMax) { XMin = xMin; YMin = yMin; XMax = xMax; YMax = yMax; }
        }

        /// <summary>
        /// One link. A straight line From -> To, or with <see cref="Elbow"/>: From -> Before, a cubic Bezier from
        /// Before to After with both control points on Corner, After -> To.
        /// </summary>
        internal struct Route
        {
            /// <summary>
            /// The game's own code draws this link (cases 1, 2 and 3e): the hook leaves it to the game. Cases 1 and 2
            /// are the game's arithmetic to the bit; the centres of 3e can differ from Unity's Rect.center in the last
            /// place off the grid, which only the editor's canvas ever draws.
            /// </summary>
            public bool GameOwn;
            public bool Elbow;
            public float FromX, FromY, ToX, ToY;
            public float CornerX, CornerY, BeforeX, BeforeY, AfterX, AfterY;   // only with Elbow
        }

        /// <summary>True where the game's own code gives up and draws centre to centre (its case 3).</summary>
        internal static bool GameGivesUp(Box start, Box end) => start.XMax > end.XMin;

        internal static Route Plan(Box start, Box end, float curviness)
        {
            bool endBeforeStart = end.YMax < start.YMin;                 // "above" where Y grows downwards
            bool shareNoHeight = endBeforeStart || start.YMax < end.YMin;
            float startMiddleX = (start.XMin + start.XMax) * 0.5f;

            if (!GameGivesUp(start, end))
            {
                Route own = shareNoHeight
                    ? ElbowRoute(start, end, startMiddleX, endBeforeStart, end.XMin, true, curviness)              // case 1
                    : Level(start.XMax, end.XMin, start, end);                                                    // case 2
                own.GameOwn = true;
                return own;
            }

            if (shareNoHeight)
            {
                float oneElbow = Math.Min(Math.Max(0f, curviness), (start.XMax - start.XMin) * 0.5f);
                if (end.XMin - startMiddleX >= oneElbow)
                    return ElbowRoute(start, end, startMiddleX, endBeforeStart, end.XMin, true, curviness);        // case 3a
                if (startMiddleX - end.XMax >= oneElbow)
                    return ElbowRoute(start, end, startMiddleX, endBeforeStart, end.XMax, false, curviness);       // case 3b
                float left = Math.Max(start.XMin, end.XMin), right = Math.Min(start.XMax, end.XMax);
                if (left <= right)                                                                                // case 3c
                {
                    float x = (left + right) * 0.5f;
                    return new Route
                    {
                        FromX = x, FromY = endBeforeStart ? start.YMin : start.YMax,
                        ToX = x, ToY = endBeforeStart ? end.YMax : end.YMin,
                    };
                }
            }
            else if (end.XMax <= start.XMin)
                return Level(start.XMin, end.XMax, start, end);                                                   // case 3d

            return CentreToCentre(start, end);                                                                    // case 3e
        }

        /// <summary>
        /// What the game ALONE draws, without the plugin's hook (or with [Technologies] TechLinkElbows off): its own
        /// cases 1 and 2, and for everything else its one straight line from centre to centre (its case 3). The Tech
        /// Tree window's "Vanilla links" view draws by this.
        /// </summary>
        internal static Route GameAlone(Box start, Box end, float curviness) =>
            GameGivesUp(start, end) ? CentreToCentre(start, end) : Plan(start, end, curviness);

        // The game's line where it gives up: Rect.center to Rect.center.
        static Route CentreToCentre(Box start, Box end) => new Route
        {
            GameOwn = true,
            FromX = start.XMin + (start.XMax - start.XMin) * 0.5f, FromY = start.YMin + (start.YMax - start.YMin) * 0.5f,
            ToX = end.XMin + (end.XMax - end.XMin) * 0.5f, ToY = end.YMin + (end.YMax - end.YMin) * 0.5f,
        };

        // One horizontal line at the middle of the height the two cards share (the game's case 2, and its mirror).
        static Route Level(float fromX, float toX, Box start, Box end)
        {
            float y = (Math.Max(start.YMin, end.YMin) + Math.Min(start.YMax, end.YMax)) * 0.5f;
            return new Route { FromX = fromX, FromY = y, ToX = toX, ToY = y };
        }

        // The game's elbow (case 1), with the side of E it arrives at as a parameter: E's left edge (the game's own)
        // or its right edge (the mirror). The radius is cut down as the game's FixCurviness cuts it. The side the
        // curve leaves the corner on is the caller's word, not read off the points: the game always adds, also for
        // a rectangle of negative width.
        static Route ElbowRoute(Box start, Box end, float startMiddleX, bool endBeforeStart, float arriveX, bool toTheRight, float curviness)
        {
            var r = new Route { Elbow = true };
            r.FromX = startMiddleX; r.FromY = endBeforeStart ? start.YMin : start.YMax;
            r.ToX = arriveX; r.ToY = (end.YMin + end.YMax) * 0.5f;
            r.CornerX = r.FromX; r.CornerY = r.ToY;
            float c = curviness;
            if (c < 0f) c = 0f;
            float down = Math.Abs(r.FromY - r.CornerY);
            if (c > down) c = down;
            float along = Math.Abs(r.CornerX - r.ToX);
            if (c > along) c = along;
            r.BeforeX = r.CornerX; r.BeforeY = endBeforeStart ? r.CornerY + c : r.CornerY - c;
            r.AfterX = toTheRight ? r.CornerX + c : r.CornerX - c; r.AfterY = r.CornerY;
            return r;
        }
    }
}
