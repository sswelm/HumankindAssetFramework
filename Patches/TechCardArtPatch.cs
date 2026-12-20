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
// THE CARD'S TOOLTIPS. The box is also the transform the game opens the card's tooltips at when the card is in the
// left half of the screen (TechnologyItem.rightTooltipAnchor; editor/TechCardArtRules.cs has the detail), so they
// move with the image, as the game has it: beside the image. Where the moved box no longer reaches past the card's
// right edge (X below -90) the tooltip would open on the card itself; there the card's own transform is written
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
// NOT covered: the game hides a whole card once it is 100 units outside the screen, so an image moved more than 10
// to the right or 300 to the left loses a strip at the screen's edge a moment early (TechCardArtRules.CutAtScreenEdge;
// the Tech Tree window says so for such an offset). The game's culling is left alone.

using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Newtonsoft.Json.Linq;

namespace HumankindAssetFramework
{
    internal static class TechCardArt
    {
        /// <summary>
        /// The offsets in the file, by technology name: clamped to the rule's limit, without the ones that move
        /// nothing. A missing or malformed list is NO offsets plus a <paramref name="problem"/> that says why, never
        /// an exception. <paramref name="skipped"/> counts the entries that are not an offset (no name, no numbers).
        /// </summary>
        internal static Dictionary<string, TechCardArtRules.Offset> ParseOffsets(string json, out string problem, out int skipped)
        {
            var found = new Dictionary<string, TechCardArtRules.Offset>(StringComparer.Ordinal);
            problem = ""; skipped = 0;
            JObject root;
            try { root = JObject.Parse(json ?? ""); }
            catch (Exception ex) { problem = "not valid JSON: " + ex.Message; return found; }
            if (!(root[TechCardArtRules.ArrayKey] is JArray list)) { problem = $"no \"{TechCardArtRules.ArrayKey}\" list in the file"; return found; }
            foreach (var token in list)
            {
                var entry = token as JObject;
                string name = entry != null && entry["technology"] != null && entry["technology"].Type == JTokenType.String ? ((string)entry["technology"] ?? "").Trim() : "";
                if (name.Length == 0 || !Whole(entry["x"], out int x) || !Whole(entry["y"], out int y)) { skipped++; continue; }
                var offset = TechCardArtRules.Clamp(new TechCardArtRules.Offset(x, y));
                if (offset.IsZero) found.Remove(name); else found[name] = offset;   // a name twice: the later entry stands
            }
            return found;
        }

        // A number of the file as a whole number of units: an absent one is 0, a fraction loses what is behind the
        // point (as the editor's reader takes it: the window and the game must show the same place for the same
        // file), anything else (a text, a list) is not a number. The editor only ever writes whole numbers.
        static bool Whole(JToken token, out int value)
        {
            value = 0;
            if (token == null || token.Type == JTokenType.Null) return true;
            if (token.Type != JTokenType.Integer && token.Type != JTokenType.Float) return false;
            double number = (double)token;
            if (double.IsNaN(number) || double.IsInfinity(number)) return false;
            value = (int)Math.Max(-TechCardArtRules.Limit, Math.Min(TechCardArtRules.Limit, number));
            return true;
        }

        [MainThread("the tech screen's card bind")] [ProcessLived("set once the file was looked for: read once per launch")]
        static bool loaded;
        [MainThread("the tech screen's card bind")] [ProcessLived("technology -> its image's offset, from haf_tech_card_art.json: read once, replaced whole, never mutated")]
        static Dictionary<string, TechCardArtRules.Offset> offsets = new Dictionary<string, TechCardArtRules.Offset>(StringComparer.Ordinal);

        internal static bool On => Plugin.TechCardImageOffsets == null || Plugin.TechCardImageOffsets.Value;
        internal static int Listed { get { EnsureLoaded(); return offsets.Count; } }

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
                var parsed = ParseOffsets(File.ReadAllText(path), out string problem, out int skipped);
                if (problem.Length > 0) { Plugin.Log.LogError($"[TechArt] {TechCardArtRules.FileName} is not used: {problem}"); return; }
                offsets = parsed;
                if (skipped > 0) Plugin.Log.LogWarning($"[TechArt] {skipped} entr{(skipped == 1 ? "y" : "ies")} of {TechCardArtRules.FileName} {(skipped == 1 ? "is" : "are")} not an offset (a technology name with whole numbers x and y) and {(skipped == 1 ? "is" : "are")} left out");
                if (parsed.Count > 0)
                    Plugin.Log.LogInfo($"[TechArt] {parsed.Count} technolog{(parsed.Count == 1 ? "y has" : "ies have")} the image of {(parsed.Count == 1 ? "its" : "their")} tech screen card moved ({TechCardArtRules.FileName})");
            }
            catch (Exception ex) { Plugin.Log.LogError($"[TechArt] {TechCardArtRules.FileName} could not be read (it is read once per launch: every image stays where the game has it until the game is started again): " + ex); }
        }

        // ---- the game's members, resolved once; a missing one throws with its name ----
        sealed class Bind
        {
            public readonly FieldInfo Images, Transform, Attach, AnchorOffset, PivotAttach;
            public readonly FieldInfo Card, RightTip;   // the card's own transform, and where its tooltips open on the right; RightTip is null when the game has no such field
            public readonly PropertyInfo DefinitionName, Left, Right, Top, Bottom, PivotX, PivotY;
            public Bind(Type item)
            {
                DefinitionName = ArtProperty(item, "TechnologyDefinitionName");
                Images = ArtField(item, "artworkImages");
                Type image = Images.FieldType.IsArray ? Images.FieldType.GetElementType() : throw new InvalidOperationException("TechnologyItem.artworkImages is no longer an array");
                Transform = ArtField(image, "UITransform");
                Type transform = Transform.FieldType;
                // The tooltip's place is a courtesy on top of the move: without these two the image is still moved.
                Card = AccessTools.Field(item, "UITransform");
                RightTip = AccessTools.Field(item, "rightTooltipAnchor");
                if (Card == null || RightTip == null || Card.FieldType != transform || RightTip.FieldType != transform) { Card = null; RightTip = null; }
                Left = ArtProperty(transform, "LeftAnchor"); Right = ArtProperty(transform, "RightAnchor");
                Top = ArtProperty(transform, "TopAnchor"); Bottom = ArtProperty(transform, "BottomAnchor");
                PivotX = ArtProperty(transform, "PivotXAnchor"); PivotY = ArtProperty(transform, "PivotYAnchor");
                Type border = Right.PropertyType, pivot = PivotX.PropertyType;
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

            /// <summary>Through the game's own setter, which lays the box out again. An equal value is not written.</summary>
            public void SetOffset(PropertyInfo anchor, object transform, float value)
            {
                object boxed = anchor.GetValue(transform, null);   // a copy of the struct: changed here, handed back whole
                if ((float)AnchorOffset.GetValue(boxed) == value) return;
                AnchorOffset.SetValue(boxed, value);
                anchor.SetValue(transform, boxed, null);
            }
        }

        [MainThread("the tech screen's card bind")] [ProcessLived("the card's members, resolved once")]
        static Bind bind;
        [MainThread("the tech screen's card bind")] [ProcessLived("set when the card's members did not resolve or its images have another shape: the images stay the game's, said once")]
        static bool unusable;

        // The two anchor offsets of a box as the game had them, kept while the box is moved. Weak keys: nothing
        // here keeps a card alive that the game lets go of.
        sealed class Home
        {
            public float Right, Bottom;
            public bool TipOnBox;   // the card opened its right-hand tooltips at this box when it was first moved (the game's prefab)
        }
        [MainThread("the tech screen's card bind")] [ProcessLived("image box -> its anchors' offsets before this hook moved it; an entry leaves when the box is put back, or with its card")]
        static readonly WeakKeyed<Home> moved = new WeakKeyed<Home>();
        [MainThread("the tech screen's card bind")] [ProcessLived("set by the first box moved: from then on every bind looks whether its box must go back")]
        static bool everMoved;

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
            if (!On && !everMoved) return;                  // switched off and nothing to put back: the file is not even read
            EnsureLoaded();
            if (offsets.Count == 0 && !everMoved) return;   // nothing listed and nothing to put back: not one read of the card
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

            object box = null; int boxes = 0, notReady = 0;
            if (b.Images.GetValue(item) is Array images)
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
                // Every card comes from the one prefab: what this card lacks, all of them lack.
                unusable = true;
                Plugin.Log.LogWarning($"[TechArt] the images of the tech screen's cards stay where the game has them: a card is expected to have ONE image that hangs on its right and bottom edges, and '{name}' has {boxes}");
                return;
            }

            bool known = moved.TryGetValue(box, out var home);
            if (!known)
            {
                if (want.IsZero) return;   // where the game has it, and wanted there
                // The factory captures nothing, on purpose: a lambda that read `b` or `box` would have its closure
                // allocated at the top of this method, on every bind, the ones that return at the second line
                // included (the drill measured 22 bytes a bind with no list at all).
                home = moved.GetValue(box, _ => new Home());
                home.Right = b.OffsetOf(b.Right, box); home.Bottom = b.OffsetOf(b.Bottom, box);
                home.TipOnBox = b.RightTip != null && ReferenceEquals(b.RightTip.GetValue(item), box);
                everMoved = true;
            }
            b.SetOffset(b.Right, box, TechCardArtRules.RightAnchorOffset(home.Right, want.X));
            b.SetOffset(b.Bottom, box, TechCardArtRules.BottomAnchorOffset(home.Bottom, want.Y));
            if (home.TipOnBox)
            {
                // Beside the image while the image reaches past the card; beside the card once it does not. Put back
                // to the box when the image is put back (want is 0, 0: the box reaches 90 past the card).
                object card = TechCardArtRules.TooltipBesideCard(want.X) ? b.Card.GetValue(item) : null;
                object tip = card ?? box;
                if (!ReferenceEquals(b.RightTip.GetValue(item), tip)) b.RightTip.SetValue(item, tip);
            }
            if (want.IsZero) moved.Remove(box);   // back where the game has it: nothing of ours to remember
            else if (Plugin.Once("techart:first"))
                Plugin.Log.LogInfo($"[TechArt] the image of a tech screen card is moved by its offset from {TechCardArtRules.FileName} (first: {name}, {want.X} to the right and {want.Y} down)");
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
                                      "[TechArt] moving the image of a tech screen card failed — that card keeps what it had (first occurrence of this failure): " + cause);
            }
        }
    }
}
