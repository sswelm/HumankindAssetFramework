// TechCardArtRules.cs — where the image of a tech screen card stands, moved by a per-technology offset (2026-12-20).
//
// No game type, no Unity type, no reflection: the tests drive the rule directly.
//
// ONE SOURCE, TWO ASSEMBLIES, like TechLinkRules.cs: Unity compiles this file into the authoring package (the Tech
// Tree window draws a card's image with it), and the plugin's project links it (HumankindAssetFramework.csproj;
// Patches/TechCardArtPatch.cs writes the answer into the game's own card). What the window draws is therefore what
// the game draws with the plugin. Keep it to C# 9 and to System.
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
// WHAT THE GAME HIDES: TechnologyScreen.FindVisibleIndices shows a card while its own rectangle is within 100 units
// of the screen (xMin <= width + 100 and xMax >= -100) and hides the WHOLE card, image included, beyond that. The
// box reaches 90 past the card's right edge, so at the game's own place nothing of it is on screen when its card
// goes. Moved more than 10 to the right, or more than 300 to the left, a strip of the box is still on screen at that
// moment and disappears with the card (CutAtScreenEdge says how wide). Nothing here changes the game's culling.

using System;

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

        internal struct Offset
        {
            public int X, Y;   // X to the right, Y down, in the game's UI units
            public Offset(int x, int y) { X = x; Y = y; }
            public bool IsZero => X == 0 && Y == 0;
        }

        internal static int Clamp(int value) => value < -Limit ? -Limit : value > Limit ? Limit : value;
        internal static Offset Clamp(Offset o) => new Offset(Clamp(o.X), Clamp(o.Y));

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
        /// right edge: 0 for an X from UncutMinX to UncutMaxX. The image itself may be narrower than its box.
        /// </summary>
        internal static float CutAtScreenEdge(int x)
        {
            float pastRight = BoxLeft + x + BoxSide - CardWidth;   // the box beyond the card's right edge
            float pastLeft = -(BoxLeft + x);                       // the box beyond the card's left edge
            return Math.Max(0f, Math.Max(pastRight, pastLeft) - CullMargin);
        }
    }
}
