// TechCardArtPatch.cs — the image of a tech screen card stands where the Tech Tree window put it (2026-12-20).
//
// A card of the tech screen shows its technology's image in a box that stands out of the card's right end. The
// game's data has no field for where: every card has it at the same place, so an image of another shape can lie
// over the card beside it. The editor's Tech Tree window stores an offset per technology (X to the right, Y down, in
// the units of the game's UI) in haf_tech_card_art.json in BepInEx/config; this file moves the box by it.
// editor/TechCardArtRules.cs holds the geometry and what the game's prefab has, and is compiled into both.
//
// A postfix on TechnologyItem.Bind. The game binds every card once, as a game's presentation starts
// (TechnologyScreen.DoBindAll, its only caller); the cards come out of a pool and go back into it when the
// presentation shuts down, so at the next start a card can meet another technology. The box is not placed by a
// position: it hangs on the card's right and bottom edges by two anchors, and the game computes the position from
// them whenever it lays the card out. So the offset is written into those two anchors' Offset, through the game's
// own setters, which lay the box out again. Of the card's two images only the one that stands out is moved: it is
// found by its SHAPE (anchored to the right and the bottom edge and to nothing else), not by its index. The faint
// backdrop inside the card stays.
//
// A card that showed a moved image can therefore be bound to a technology without an offset: the anchors of every
// box moved here are remembered as the game had them, and put back then.
//
// MIRROR (2026-12-21): an entry can also show the picture left for right. Both of the card's images (the box and
// the faint backdrop, which show the same picture) get the X of their texture scale (UIAbstractImage.TextureScale,
// the game's own setter) turned over; the game applies it about the image's centre, so only the picture flips and
// the box, its layout and the tooltips stay (editor/TechCardArtRules.cs has the evidence). The scale each image had
// is remembered the same way and put back when the card's next technology is not mirrored. The mirror is written
// AFTER the anchors: a card this hook leaves alone (no box found, a failure in the anchor setters) is left alone
// whole. A failure while mirroring puts back the scales already written. Without a TextureScale on the game's image
// (another game version) the images are moved and not mirrored, said once.
//
// SCALE (2026-12-28): an entry can also show the image at 50 to 150 percent of the game's size. The box is made that
// much larger or smaller through the game's own setter (UITransform.WidthHeight), and the two anchors' Offset take
// up half of the difference, so it grows about its centre; the game stretches the picture over the box. Size and
// anchors are written as one: a failure in any of the three setters puts all three back. The game's size is
// remembered only while HAF scales the box. Without a WidthHeight on the game's transform (another game version) the image is
// moved and not scaled, said once.
//
// THE CARD'S TOOLTIPS. The box is also the transform the game opens the card's tooltips at when the card is in the
// left half of the screen (TechnologyItem.rightTooltipAnchor; editor/TechCardArtRules.cs has the detail), so they
// move with the image, as the game has it: beside the image. Where the moved box no longer reaches past the card's
// right edge (X below -90 at the game's size) the tooltip would open on the card itself; there the card's own transform is written
// into rightTooltipAnchor instead, and the box is written back when the image is. The game hands that field to
// the tooltips in SetTooltipsOnLeft: once inside Bind, BEFORE this postfix, and again for every card in view whenever
// the range of cards in view changes (TechnologyScreen.RefreshTechnologyItemsVisibility; the range is reset each time
// the screen is hidden, so each showing of the screen does it). Read from the game's code, not run. A card whose
// rightTooltipAnchor is not the box (another game version) has its tooltips left alone.
//
// Presentation only, MAIN thread, nothing saved, no baked asset: switch [Technologies] TechCardImageOffsets off,
// empty the list or remove the plugin, and every image is where the game has it the next time its card is bound
// (when a game is loaded). With the switch off the file is not read; without the file, or with an empty list, the
// hook returns before it reads anything of the card.
//
// NOT covered: the game hides a whole card once it is 100 units outside the screen, so an image (of the game's size)
// moved more than 10 to the right or 300 to the left loses a strip at the screen's edge a moment early (TechCardArtRules.CutAtScreenEdge;
// the Tech Tree window says so for such an offset). The game's culling is left alone.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;

namespace HumankindAssetFramework
{
    internal static class TechCardArt
    {
        [MainThread("the tech screen's card bind")] [ProcessLived("set once the file was looked for: read once per launch")]
        static bool loaded;
        [MainThread("the tech screen's card bind")] [ProcessLived("technology -> its image's offset, from haf_tech_card_art.json: read once, replaced whole, never mutated")]
        static Dictionary<string, TechCardArtRules.Offset> offsets = new Dictionary<string, TechCardArtRules.Offset>(StringComparer.Ordinal);

        internal static bool On => Plugin.TechCardImageOffsets == null || Plugin.TechCardImageOffsets.Value;
        internal static int Listed { get { EnsureLoaded(); return offsets.Count; } }
        /// <summary>True while that image shows its picture mirrored by this hook (the drill reads it).</summary>
        internal static bool MirrorRemembers(object image) => image != null && mirrored.TryGetValue(image, out _);
        internal static int MirrorRemembered => mirrored.Count;

        /// <summary>For the drill and the tests: the list as if the file held it.</summary>
        internal static void SetOffsets(Dictionary<string, TechCardArtRules.Offset> list)
        {
            offsets = list ?? new Dictionary<string, TechCardArtRules.Offset>(StringComparer.Ordinal);
            loaded = true;
        }

        static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                var path = Path.Combine(Paths.ConfigPath, TechCardArtRules.FileName);
                if (!File.Exists(path)) return;
                var parsed = TechCardArtRules.ParseOffsets(File.ReadAllText(path), out string problem, out int skipped);
                if (problem.Length > 0) { Plugin.Log.LogError($"[TechArt] {TechCardArtRules.FileName} is not used: {problem}"); return; }
                offsets = parsed;
                if (skipped > 0) Plugin.Log.LogWarning($"[TechArt] {skipped} entr{(skipped == 1 ? "y" : "ies")} of {TechCardArtRules.FileName} {(skipped == 1 ? "is" : "are")} not an offset (a technology name with whole numbers x and y, and, where there is one, a scale in percent and a mirror of true or false) and {(skipped == 1 ? "is" : "are")} left out");
                if (parsed.Count > 0)
                    Plugin.Log.LogInfo($"[TechArt] {parsed.Count} technolog{(parsed.Count == 1 ? "y has" : "ies have")} the image of {(parsed.Count == 1 ? "its" : "their")} tech screen card moved, scaled or mirrored ({TechCardArtRules.FileName})");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[TechArt] {TechCardArtRules.FileName} could not be read (it is read once per launch: every image stays where the game has it until the game is started again): " + ex); }
        }

        // ---- the game's members, resolved once; a missing one throws with its name ----
        sealed class Bind
        {
            public readonly FieldInfo Images, Transform, Attach, AnchorOffset, PivotAttach;
            public readonly FieldInfo Card, RightTip;   // the card's own transform, and where its tooltips open on the right; RightTip is null when the game has no such field
            public readonly PropertyInfo DefinitionName, Left, Right, Top, Bottom, PivotX, PivotY;
            public readonly PropertyInfo Size;       // a transform's width and height (UITransform.WidthHeight); null when the game has none: no scaling
            public readonly PropertyInfo TexScale;   // an image's texture scale (UIAbstractImage.TextureScale); null when the game has none: no mirror
            public Bind(Type item)
            {
                DefinitionName = ArtProperty(item, "TechnologyDefinitionName");
                Images = ArtField(item, "artworkImages");
                Type image = Images.FieldType.IsArray ? Images.FieldType.GetElementType() : throw new InvalidOperationException("TechnologyItem.artworkImages is no longer an array");
                Transform = ArtField(image, "UITransform");
                // The mirror is a courtesy on top of the move too: without it the image is still moved.
                TexScale = AccessTools.Property(image, "TextureScale");
                if (TexScale == null || TexScale.PropertyType != typeof(UnityEngine.Vector2) || !TexScale.CanRead || !TexScale.CanWrite) TexScale = null;
                Type transform = Transform.FieldType;
                // The tooltip's place is a courtesy on top of the move: without these two the image is still moved.
                Card = AccessTools.Field(item, "UITransform");
                RightTip = AccessTools.Field(item, "rightTooltipAnchor");
                if (Card == null || RightTip == null || Card.FieldType != transform || RightTip.FieldType != transform) { Card = null; RightTip = null; }
                Left = ArtProperty(transform, "LeftAnchor"); Right = ArtProperty(transform, "RightAnchor");
                Top = ArtProperty(transform, "TopAnchor"); Bottom = ArtProperty(transform, "BottomAnchor");
                PivotX = ArtProperty(transform, "PivotXAnchor"); PivotY = ArtProperty(transform, "PivotYAnchor");
                Type border = Right.PropertyType, pivot = PivotX.PropertyType;
                // The scale is a courtesy on top of the move as well.
                Size = AccessTools.Property(transform, "WidthHeight");
                if (Size == null || Size.PropertyType != typeof(UnityEngine.Vector2) || !Size.CanRead || !Size.CanWrite) Size = null;
                Attach = ArtField(border, "Attach");
                AnchorOffset = ArtField(border, "Offset");
                PivotAttach = ArtField(pivot, "Attach");
                if (!border.IsValueType || !pivot.IsValueType || Left.PropertyType != border || Top.PropertyType != border || Bottom.PropertyType != border
                    || PivotY.PropertyType != pivot || Attach.FieldType != typeof(bool) || PivotAttach.FieldType != typeof(bool) || AnchorOffset.FieldType != typeof(float)
                    || !Right.CanWrite || !Bottom.CanWrite)
                    throw new InvalidOperationException("the anchors of a card's image no longer have the shape this hook was written for");
            }
            // names of their own: the binding gate follows a helper by NAME
            static FieldInfo ArtField(Type t, string name) =>
                AccessTools.Field(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name} not found");
            static PropertyInfo ArtProperty(Type t, string name) =>
                AccessTools.Property(t, name) ?? throw new InvalidOperationException($"{t.Name}.{name} not found");

            bool Attached(PropertyInfo anchor, object transform) => (bool)Attach.GetValue(anchor.GetValue(transform, null));
            bool PivotAttached(PropertyInfo anchor, object transform) => (bool)PivotAttach.GetValue(anchor.GetValue(transform, null));

            /// <summary>The image that stands out of the card hangs on the card's right and bottom edges, and on nothing else.</summary>
            public bool IsBox(object transform) =>
                Attached(Right, transform) && Attached(Bottom, transform) && !Attached(Left, transform) && !Attached(Top, transform)
                && !PivotAttached(PivotX, transform) && !PivotAttached(PivotY, transform);

            public float OffsetOf(PropertyInfo anchor, object transform) => (float)AnchorOffset.GetValue(anchor.GetValue(transform, null));

            public UnityEngine.Vector2 SizeOf(object transform) => (UnityEngine.Vector2)Size.GetValue(transform, null);

            /// <summary>Write both anchor offsets and any requested size together, restoring them if a setter fails.</summary>
            public void Place(object transform, float right, float bottom, UnityEngine.Vector2? size)
            {
                float previousRight = OffsetOf(Right, transform), previousBottom = OffsetOf(Bottom, transform);
                UnityEngine.Vector2? previousSize = size.HasValue ? SizeOf(transform) : (UnityEngine.Vector2?)null;
                try
                {
                    if (size.HasValue && !size.Value.Equals(previousSize.Value)) Size.SetValue(transform, size.Value, null);
                    if (right != previousRight) SetOffset(Right, transform, right);
                    if (bottom != previousBottom) SetOffset(Bottom, transform, bottom);
                }
                catch
                {
                    // A setter can fail during layout after updating its value. Restore all that was in use
                    // before this bind, including an earlier technology's offset and size if this card was reused.
                    try
                    {
                        if (previousSize.HasValue && !previousSize.Value.Equals(SizeOf(transform)))
                            Size.SetValue(transform, previousSize.Value, null);
                    }
                    finally
                    {
                        try { SetOffset(Right, transform, previousRight); }
                        finally { SetOffset(Bottom, transform, previousBottom); }
                    }
                    throw;
                }
            }

            // Use the game's setter to lay out the box. An equal value needs no write.
            void SetOffset(PropertyInfo anchor, object transform, float value)
            {
                object boxed = anchor.GetValue(transform, null);   // a copy of the struct: changed here, handed back whole
                if ((float)AnchorOffset.GetValue(boxed) == value) return;
                AnchorOffset.SetValue(boxed, value);
                anchor.SetValue(transform, boxed, null);
            }
        }

        [MainThread("the tech screen's card bind")] [ProcessLived("the card's members, resolved once")]
        static Bind bind;
        [MainThread("the tech screen's card bind")] [ProcessLived("set when the card's members did not resolve")]
        static bool unusable;

        // The two anchor offsets and the size of a box as the game had them, kept while the box is moved or scaled. Weak keys: nothing
        // here keeps a card alive that the game lets go of.
        sealed class Home
        {
            public float Right, Bottom;
            public UnityEngine.Vector2? Size;   // the game's size immediately before the first scale, until it is restored
            public bool TipOnBox;   // the card opened its right-hand tooltips at this box when it was first moved (the game's prefab)
        }
        [MainThread("the tech screen's card bind")] [ProcessLived("image box -> its anchors' offsets and its size before this hook moved or scaled it; an entry leaves when the box is put back, or with its card")]
        static readonly WeakKeyed<Home> moved = new WeakKeyed<Home>();
        // The texture scale of an image as the game had it, kept while its picture is mirrored. Weak keys, as above.
        sealed class ScaleHome { public UnityEngine.Vector2 Scale; }
        struct ScaleWrite
        {
            public object Image;
            public UnityEngine.Vector2 Before;
            public bool AddedHome;
        }
        [MainThread("the tech screen's card bind")] [ProcessLived("card image -> its texture scale before this hook mirrored it; an entry leaves when the image is put back, or with its card")]
        static readonly WeakKeyed<ScaleHome> mirrored = new WeakKeyed<ScaleHome>();
        [MainThread("the tech screen's card bind")] [ProcessLived("set by the first box moved or image mirrored: from then on every bind looks whether its card must go back")]
        static bool everChanged;

        // Unity's own lookup of an image's transform, for an image bound before the game loaded it. A seam: the
        // drill's widgets have no native half to ask.
        [MainThread("the tech screen's card bind")] [ProcessLived("a seam for the drill: Unity's GetComponent, never replaced in the game")]
        internal static Func<object, Type, object> ComponentOf = (image, type) => (image as UnityEngine.Component)?.GetComponent(type);

        /// <summary>True while that image box stands where this hook put it (the drill reads it).</summary>
        internal static bool Remembers(object box) => box != null && moved.TryGetValue(box, out _);
        internal static int Remembered => moved.Count;

        /// <summary>
        /// The game has bound the card: its image goes where the list has it, or back where the game has it.
        /// </summary>
        internal static void Apply(object item)
        {
            if (unusable || item == null) return;
            if (!On && !everChanged) return;                  // switched off and nothing to put back: the file is not even read
            EnsureLoaded();
            if (offsets.Count == 0 && !everChanged) return;   // nothing listed and nothing to put back: not one read of the card
            Bind b = bind;
            if (b == null)
            {
                try { bind = b = new Bind(item.GetType()); }
                catch (Exception ex)
                {
                    unusable = true;
                    Plugin.Log.LogWarning("[TechArt] the images of the tech screen's cards stay where the game has them: " + ex.Message);
                    return;
                }
            }
            string name = b.DefinitionName.GetValue(item, null)?.ToString() ?? "";
            var want = On && offsets.TryGetValue(name, out var listed) ? listed : default(TechCardArtRules.Offset);

            if (want.Scale != TechCardArtRules.PlainScale && b.Size == null)
            {
                Plugin.LogOnceWarning("techart:noscale", $"[TechArt] the images of the tech screen's cards have no size that can be set in this game version: '{name}' and every other card listed with a scale show their image at the game's size (first occurrence)");
                want = new TechCardArtRules.Offset(want.X, want.Y, want.Mirror);
            }
            bool scales = want.Scale != TechCardArtRules.PlainScale;
            bool moves = want.X != 0 || want.Y != 0 || scales;   // moved or scaled: the box is ours to write

            object box = null; int boxes = 0, notReady = 0;
            var images = b.Images.GetValue(item) as Array;
            if (images != null)
                foreach (object image in images)
                {
                    if (image == null) continue;
                    // An image keeps its transform in a field the game fills when the image is loaded. The game's
                    // Bind reads its other children's the same way, so it is there; an image bound before it was
                    // loaded is asked for it as Unity gives it.
                    object transform = b.Transform.GetValue(image) ?? ComponentOf(image, b.Transform.FieldType);
                    if (transform == null) notReady++;
                    else if (b.IsBox(transform)) { box = transform; boxes++; }
                }
            if (boxes != 1 && notReady > 0)
            {
                // Not a verdict on the card's shape: this card keeps what it has, the next bind looks again.
                Plugin.LogOnceWarning("techart:notready", $"[TechArt] a tech screen card was bound before its images had a transform ('{name}'): its image is not moved this time (first occurrence)");
                return;
            }
            if (boxes != 1)
            {
                Plugin.LogOnceWarning("techart:shape:" + boxes,
                    $"[TechArt] a card is expected to have ONE image that hangs on its right and bottom edges, and '{name}' has {boxes}. The card was left alone (first occurrence).");
                return;
            }

            bool known = moved.TryGetValue(box, out var home);
            if (known || moves)   // not moved by this hook and not to be moved: the anchors are the game's, nothing to write
            {
                if (!known)
                {
                    // The factory captures nothing, on purpose: a lambda that read `b` or `box` would have its closure
                    // allocated at the top of this method, on every bind, the ones that return at the second line
                    // included (the drill measured 22 bytes a bind with no list at all).
                    home = moved.GetValue(box, _ => new Home());
                    home.Right = b.OffsetOf(b.Right, box); home.Bottom = b.OffsetOf(b.Bottom, box);
                    home.TipOnBox = b.RightTip != null && ReferenceEquals(b.RightTip.GetValue(item), box);
                    everChanged = true;
                }
                float wider = 0f, higher = 0f;
                var newSize = home.Size;   // restore a previously scaled box when returning to 100 percent
                if (scales)
                {
                    var size = home.Size ?? b.SizeOf(box);
                    home.Size = size;
                    wider = TechCardArtRules.Growth(size.x, want.Scale);
                    higher = TechCardArtRules.Growth(size.y, want.Scale);
                    newSize = new UnityEngine.Vector2(size.x + 2f * wider, size.y + 2f * higher);
                }
                float right = TechCardArtRules.RightAnchorOffset(home.Right, want.X, wider);
                b.Place(box, right, TechCardArtRules.BottomAnchorOffset(home.Bottom, want.Y, higher), newSize);
                if (!scales) home.Size = null;
                if (home.TipOnBox)
                {
                    // A positive right anchor offset puts the box's right edge inside the card. Use the same
                    // offset as placement so the tooltip accounts for growth from the box's actual size.
                    object card = moves && TechCardArtRules.TooltipBesideCard(right) ? b.Card.GetValue(item) : null;
                    object tip = card ?? box;
                    if (!ReferenceEquals(b.RightTip.GetValue(item), tip)) b.RightTip.SetValue(item, tip);
                }
                if (!moves) moved.Remove(box);   // back where the game has it: nothing of ours to remember
                else if (Plugin.Once("techart:first"))
                    Plugin.Log.LogInfo($"[TechArt] the image of a tech screen card is moved by its offset from {TechCardArtRules.FileName} (first: {name}, {want.X} to the right and {want.Y} down{(want.Scale == TechCardArtRules.PlainScale ? "" : ", at " + want.Scale + " percent")})");
            }
            Mirror(b, images, want.Mirror, name);
        }

        /// <summary>
        /// Every image of the card shows its picture mirrored, or as the game had it. An image this hook never
        /// mirrored and that is not to be mirrored is not read.
        /// </summary>
        static void Mirror(Bind b, Array images, bool mirror, string name)
        {
            if (b.TexScale == null)
            {
                if (mirror) Plugin.LogOnceWarning("techart:nomirror", $"[TechArt] the images of the tech screen's cards have no texture scale in this game version: '{name}' and every other card listed as mirrored show their picture as the game has it (first occurrence)");
                return;
            }
            int count = images.Length;
            ScaleWrite[] writes = null;
            int written = 0;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    object image = images.GetValue(i);
                    if (image == null) continue;
                    bool known = mirrored.TryGetValue(image, out var home);
                    if (!known && !mirror) continue;   // the game's own scale, and wanted so
                    var now = (UnityEngine.Vector2)b.TexScale.GetValue(image, null);
                    var original = known ? home.Scale : now;
                    var want = new UnityEngine.Vector2(TechCardArtRules.TextureScaleX(original.x, mirror), original.y);
                    if (now == want) continue;
                    if (!known)
                    {
                        home = mirrored.GetValue(image, _ => new ScaleHome());   // captures nothing: see Apply
                        home.Scale = original;
                        everChanged = true;
                    }
                    if (writes == null) writes = new ScaleWrite[count];
                    writes[written++] = new ScaleWrite { Image = image, Before = now, AddedHome = !known };
                    b.TexScale.SetValue(image, want, null);
                }
            }
            catch
            {
                // Undo this bind's writes, including a setter that threw after changing the value. Keep the saved
                // scale for an image already mirrored before this bind, or if its undo could not be completed.
                for (int j = written - 1; j >= 0; j--)
                {
                    var write = writes[j];
                    try
                    {
                        if ((UnityEngine.Vector2)b.TexScale.GetValue(write.Image, null) != write.Before)
                            b.TexScale.SetValue(write.Image, write.Before, null);
                        if (write.AddedHome) mirrored.Remove(write.Image);
                    }
                    catch { }
                }
                throw;
            }
            // Every image shows the game's scale again: nothing of ours to remember. Only once ALL were written.
            if (!mirror)
                for (int j = 0; j < count; j++)
                {
                    object image = images.GetValue(j);
                    if (image != null) mirrored.Remove(image);
                }
        }
    }

    [HarmonyPatch] internal static class Hk_TechCardArt
    {
        static MethodBase TargetMethod()
        {
            Type t = GameBinding.TechnologyItem, info = GameBinding.TechnologyInfo;
            var m = t != null && info != null ? AccessTools.Method(t, "Bind", new[] { info.MakeByRefType() }) : null;
            if (m != null) Plugin.Log.LogInfo("[TechArt] hooked TechnologyItem.Bind (the image of a tech screen card stands where the Tech Tree window put it)");
            else Plugin.Log.LogWarning("[TechArt] NOT found: TechnologyItem.Bind — the images of the tech screen's cards stay where the game has them (vanilla)");
            return m;
        }

        // Runs for every card when the tech screen binds its cards (as a game's presentation starts): without a list
        // it returns before it reads anything of the card.
        static void Postfix(object __instance)
        {
            try { TechCardArt.Apply(__instance); }
            catch (Exception ex)
            {
                // A failure inside a game setter arrives wrapped by the reflection call: the cause is what is named
                // and what the once-only key is made of.
                var cause = ex is TargetInvocationException && ex.InnerException != null ? ex.InnerException : ex;
                Plugin.LogOnceWarning("techart:apply:" + cause.GetType().Name + ":" + (cause.TargetSite != null ? cause.TargetSite.Name : ""),
                                      "[TechArt] moving, scaling or mirroring the image of a tech screen card failed (first occurrence of this failure): " + cause);
            }
        }
    }
}
