// TechCardArtRules.cs — where the image of a tech screen card stands, moved by a per-technology offset (2026-12-20) and mirrored (2026-12-21).
//
// No game type, no Unity type, no reflection: the tests drive the rule directly.
//
// ONE SOURCE, TWO ASSEMBLIES, like TechLinkRules.cs: Unity compiles this file into the authoring package (the Tech
// Tree window draws a card's image with it), and the plugin's project links it (HumankindAssetFramework.csproj;
// Patches/TechCardArtPatch.cs writes the answer into the game's own card). What the window draws is therefore what
// the game draws with the plugin. Both assemblies already use Newtonsoft.Json.
//
// What the game has (the card's prefab, TechnologyItem in AssetBundles/UI_Textures, read with UnityPy 2026-12-20):
//   - the card is 310 x 116, in the units of the game's UI. The game lays its whole UI out in those units and scales
//     the result to the screen, so a length in them is the same part of a card at every resolution;
//   - a card holds its image TWICE (TechnologyItem.artworkImages). The one that stands out of the card is its last
//     child, "Artwork": a box of 200 x 200, 200 right of the card's left edge and 60 above its top. The other is a
//     faint backdrop (450 x 450, alpha 0.2) centred in the card and cut off at the card's edge;
//   - the box is not placed by a position. It hangs on the card's RIGHT and BOTTOM edges (UITransform's border
//     anchors; UITransform.ComputeHorizontalAnchoring / ComputeVerticalAnchoring, decompiled):
//         left = cardWidth  * Percent - boxWidth  - Offset      Percent 1, Offset -90  ->  310 - 200 + 90 = 200
//         top  = cardHeight * Percent - boxHeight - Offset      Percent 1, Offset -24  ->  116 - 200 + 24 = -60
//     The game computes the position from those anchors whenever the card is laid out, so a position written
//     directly is lost again. The offset therefore goes INTO the anchors: Offset - x moves the box x to the right,
//     Offset - y moves it y down (Y grows downwards on the tech screen, like TechTreeY).
//
// The offset is a pair of whole numbers in those units, X to the right and Y down, for the image that stands out
// of the card. The backdrop stays where it is.
//
// MIRROR (2026-12-21): a technology's image can also be shown mirrored, left for right. The game's images flip by
// their own texture scale: UIAbstractImage.TextureScale, applied about the image's centre (the game's own prefabs
// mirror 9 images with (-1, 1) and turn 4 by pi with no translation, which only stands in place about the centre;
// UnityPy census of AssetBundles/UI_Textures, 2026-12-21). Only the picture flips: the box, its anchors, its layout
// and the tooltips opened at it stay as they are. BOTH of the card's images are mirrored, the box and the faint
// backdrop: they show the same picture. (A UITransform's Scale would flip the whole box about its pivot, the box's
// top left corner, and its GlobalRect, where the tooltips open, would then lie 200 to the right of the image.)
//
// WHAT THE GAME HIDES: TechnologyScreen.FindVisibleIndices shows a card while its own rectangle is within 100 units
// of the screen (xMin <= width + 100 and xMax >= -100) and hides the WHOLE card, image included, beyond that. The
// box reaches 90 past the card's right edge, so at the game's own place nothing of it is on screen when its card
// goes. Moved more than 10 to the right, or more than 300 to the left, a strip of the box is still on screen at that
// moment and disappears with the card (CutAtScreenEdge says how wide; never wider than the box). Moved more than 210
// to the right the WHOLE box is still on screen then, some way in from the edge (InsideScreenWhenHidden). Nothing
// here changes the game's culling.
//
// THE BOX IS ALSO WHERE THE CARD'S TOOLTIPS OPEN (found by the review of this file's first form, in the prefab:
// TechnologyItem.rightTooltipAnchor is the box's own transform, mode Right_Center; leftTooltipAnchor is the card,
// Left_Center). For a card in the left half of the screen the game opens the card's tooltip, and the tooltip of
// each icon in its unlock row, at the box's right edge, level with the box's middle (TechnologyItem.SetTooltipsOnLeft,
// UITooltip.ComputeAnchorPosition). So a moved box takes those tooltips with it. While the box still reaches past
// the card's right edge that is what the game does itself: the tooltip opens beside the image. Moved further left
// (X below -90) the tooltip would open ON the card; from there on the card itself is the anchor
// (TooltipBesideCard), so the tooltip opens at the card's right edge.

using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace HumankindAssetFramework
{
    internal static class TechCardArtRules
    {
        /// <summary>The file the plugin reads from BepInEx/config, and the key of its list.</summary>
        internal const string FileName = "haf_tech_card_art.json";
        internal const string ArrayKey = "offsets";

        // the game's card and its image box, in the game's UI units (see the header)
        internal const float CardWidth = 310f, CardHeight = 116f;
        internal const float BoxLeft = 200f, BoxTop = -60f, BoxSide = 200f;
        /// <summary>The Offset of the box's right and bottom anchor in the game's prefab. The hook reads the live value; these are what it is expected to find.</summary>
        internal const float PrefabRightOffset = -90f, PrefabBottomOffset = -24f;
        /// <summary>How far outside the screen the game still shows a card (TechnologyScreen.FindVisibleIndices).</summary>
        internal const float CullMargin = 100f;

        /// <summary>
        /// The furthest an offset goes in either direction. Twice the box: far enough to put the image clear of its
        /// card on any side, and a typed 4000 does not send it to another era.
        /// </summary>
        internal const int Limit = 400;

        /// <summary>What a technology's list entry does to its card's image: moves it, mirrors it, or both.</summary>
        internal struct Offset
        {
            public int X, Y;      // X to the right, Y down, in the game's UI units
            public bool Mirror;   // the picture shown left for right (see the header)
            public Offset(int x, int y, bool mirror = false) { X = x; Y = y; Mirror = mirror; }
            /// <summary>Moves nothing and mirrors nothing: the image as the game has it. Not kept in the list.</summary>
            public bool IsPlain => X == 0 && Y == 0 && !Mirror;
            public bool Same(Offset other) => X == other.X && Y == other.Y && Mirror == other.Mirror;
        }

        internal static int Clamp(int value) => value < -Limit ? -Limit : value > Limit ? Limit : value;
        internal static Offset Clamp(Offset o) => new Offset(Clamp(o.X), Clamp(o.Y), o.Mirror);

        /// <summary>The X of an image's texture scale for <paramref name="mirror"/>, from the X the game gave it (<paramref name="home"/>): the same, or turned over.</summary>
        internal static float TextureScaleX(float home, bool mirror) => mirror ? -home : home;

        /// <summary>
        /// The offsets in the file, by technology name: clamped to the rule's limit, without the ones that move and
        /// mirror nothing. A missing or malformed list is NO offsets plus a <paramref name="problem"/> that says why,
        /// never an exception. <paramref name="skipped"/> counts the entries that are not an offset (no name, no
        /// numbers, a "mirror" that is not true or false).
        /// </summary>
        internal static Dictionary<string, Offset> ParseOffsets(string json, out string problem, out int skipped)
        {
            var found = new Dictionary<string, Offset>(StringComparer.Ordinal);
            problem = ""; skipped = 0;
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (Exception ex) { problem = "not valid JSON: " + ex.Message; return found; }
            if (!(root[ArrayKey] is JArray list)) { problem = $"no \"{ArrayKey}\" list in the file"; return found; }
            foreach (var token in list)
            {
                var entry = token as JObject;
                string name = entry != null && entry["technology"] != null && entry["technology"].Type == JTokenType.String ? ((string)entry["technology"] ?? "").Trim() : "";
                if (name.Length == 0 || !Whole(entry["x"], out int x) || !Whole(entry["y"], out int y) || !Flag(entry["mirror"], out bool mirror)) { skipped++; continue; }
                var offset = new Offset(x, y, mirror);
                if (offset.IsPlain) found.Remove(name); else found[name] = offset;   // a name twice: the later entry stands
            }
            return found;
        }

        // A number of the file as a whole number of units: an absent one is 0, a fraction loses what is behind the
        // point (both the window and the game read the same value), anything else (a text, a list) is not a number. The editor only ever writes whole numbers.
        static bool Whole(JToken token, out int value)
        {
            value = 0;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            double number = (double)token;
            if (double.IsNaN(number) || double.IsInfinity(number)) return false;
            value = (int)Math.Max(-Limit, Math.Min(Limit, number));
            return true;
        }

        // "mirror" of an entry: absent (a list written before there was a mirror) or null is false; anything but true
        // or false makes the entry not an entry.
        static bool Flag(JToken token, out bool value)
        {
            value = false;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Boolean) return false;
            value = (bool)token;
            return true;
        }

        /// <summary>
        /// The image box of a card whose top left corner is at (<paramref name="cardLeft"/>,
        /// <paramref name="cardTop"/>) and which is drawn <paramref name="scale"/> times the game's size.
        /// </summary>
        internal static void Box(float cardLeft, float cardTop, float scale, Offset offset, out float left, out float top, out float side)
        {
            left = cardLeft + (BoxLeft + offset.X) * scale;
            top = cardTop + (BoxTop + offset.Y) * scale;
            side = BoxSide * scale;
        }

        /// <summary>The right anchor's Offset that moves the box <paramref name="x"/> to the right of where <paramref name="unmoved"/> has it.</summary>
        internal static float RightAnchorOffset(float unmoved, int x) => unmoved - x;
        /// <summary>The bottom anchor's Offset that moves the box <paramref name="y"/> down from where <paramref name="unmoved"/> has it.</summary>
        internal static float BottomAnchorOffset(float unmoved, int y) => unmoved - y;

        /// <summary>The X offsets between which nothing of the box is on screen when the game hides its card: -300 and 10.</summary>
        internal const int UncutMinX = -(int)(BoxLeft + CullMargin), UncutMaxX = (int)(CardWidth + CullMargin - BoxLeft - BoxSide);

        /// <summary>
        /// How wide a strip of the image box is still on screen when the game hides its card at the screen's left or
        /// right edge: 0 for an X from UncutMinX to UncutMaxX, and never more than the box is wide.
        /// </summary>
        internal static float CutAtScreenEdge(int x)
        {
            float pastRight = BoxLeft + x + BoxSide - CardWidth;   // the box beyond the card's right edge
            float pastLeft = -(BoxLeft + x);                       // the box beyond the card's left edge
            return Math.Min(BoxSide, Math.Max(0f, Math.Max(pastRight, pastLeft) - CullMargin));
        }

        /// <summary>
        /// How far inside the screen the nearer edge of the box still is when the game hides its card: above 0 only
        /// where the WHOLE box is on screen at that moment (an X above 210; to the left the limit stops short of it).
        /// </summary>
        internal static float InsideScreenWhenHidden(int x)
        {
            float pastRight = BoxLeft + x + BoxSide - CardWidth, pastLeft = -(BoxLeft + x);
            return Math.Max(0f, Math.Max(pastRight, pastLeft) - CullMargin - BoxSide);
        }

        /// <summary>
        /// True where the moved box no longer reaches past the card's right edge (an X below -90): the card's
        /// tooltips, which the game opens at the box's right edge, open at the card's right edge instead.
        /// </summary>
        internal static bool TooltipBesideCard(int x) => BoxLeft + x + BoxSide < CardWidth;
    }
}
