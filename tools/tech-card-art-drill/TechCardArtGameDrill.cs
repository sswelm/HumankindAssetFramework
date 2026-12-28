using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using HarmonyLib;
using HumankindAssetFramework;
using R = HumankindAssetFramework.TechCardArtRules;

// Drive the tech screen's card image hook (Patches/TechCardArtPatch.cs) on the installed game's own code without
// launching the game: a TechnologyItem with its two images, built without constructors and given the numbers of the
// game's prefab (AssetBundles/UI_Textures, read with UnityPy 2026-12-20), bound through the game's own
// TechnologyItem.Bind with the hook applied as the plugin applies it.
//
// The game's code that RUNS here: UITransform's anchor setters (RightAnchor, BottomAnchor), which the hook writes
// through, and UITransform.RecomputeLocalPosAndSizeWithAnchoring, the game's layout step that turns anchors into a
// position. So "the game puts the box where the Tech Tree window draws it" is the game's own arithmetic on the
// anchors the hook wrote, compared with editor/TechCardArtRules.cs by number.
//
// NOT the game's code here:
//   - the body of TechnologyItem.Bind is replaced by a stand-in (the real one writes a dozen live widgets). The
//     stand-in does the one thing of the real body the hook depends on, AT THE PLACE the real body does it: it
//     writes the card's new technology name (the game's `cache = new Cache(ref technologyInfo)`). So a hook that
//     ran BEFORE the body would read the name of the technology the card had before, as it would in the game (the
//     review of PR #396: with the name written ahead of the call, the hook passed every check as a prefix too);
//   - most widgets here have their sorting range set to Invalid, the state of a widget that is not registered in
//     the UI hierarchy: the game's setter then stores the anchor and returns, and the drill calls the game's layout
//     step itself. IN THE GAME a pooled card under the loaded tech screen has a VALID range (the range is not tied
//     to being visible), and the setter itself runs that layout step. One block gives a box a valid range and
//     calls no layout step: there the game's setter alone moves the box. What that path does beyond the managed
//     code (the matrices the renderer reads) is not looked at;
//   - Unity's GetComponent, the hook's fallback for an image that has no transform yet, is a seam;
//   - the card's tooltips: the drill reads the field the hook writes (TechnologyItem.rightTooltipAnchor). That the
//     game opens the tooltips at that field's transform is read from its code, not run.
// What it cannot show: the image and the tooltip on screen, and whether one of the game's style animations writes
// the same anchors (the card's prefab names no style on any of its transforms; the style sheets are in another
// bundle).
//
// ONLY ON MONO, the game's runtime, entered through tools/deploy-drill/MonoHost.cs: Bind names engine calls, and
// .NET Framework refuses to compile (and so to hook) a method that does.
//
//   <exe> <Humankind_Data/Managed> <a scratch folder>      HAF_DRILL_STAGE = full | nofile | broken | locked | off | twoboxes | nobox | unknown
static class TechCardArtGameDrill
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
    static readonly List<string> log = new List<string>();
    static string Log() => log.Count == 0 ? "(nothing logged)" : string.Join(" || ", log.ConvertAll(l => l.Split('\n')[0].Trim()));

    static Type tItem, tInfo, tAbstractImage, tImage, tTransform, tBorder, tPivot, tRange;
    static MethodInfo bindMethod, layoutMethod;
    static bool rightAnchorThrowsOnce, bottomAnchorThrowsOnce;
    static bool sizeSetterThrowsOnce;   // the box's size setter fails, once, after it has written (planted)
    static void PlantedSizeSetter()
    {
        if (!sizeSetterThrowsOnce) return;
        sizeSetterThrowsOnce = false;
        throw new InvalidOperationException("planted: the size failed after it was written");
    }
    static object scaleSetterThrowsOn;   // the image whose texture scale setter fails, once, before it writes (planted)
    static object scaleSetterThrowsAfterOn;   // the same AFTER the setter has written (planted as a postfix)
    static void PlantedScaleSetterAfter(object __instance)
    {
        if (scaleSetterThrowsAfterOn == null || !ReferenceEquals(__instance, scaleSetterThrowsAfterOn)) return;
        scaleSetterThrowsAfterOn = null;
        throw new InvalidOperationException("planted: the texture scale failed after it was written");
    }
    static void PlantedScaleSetter(object __instance)
    {
        if (scaleSetterThrowsOn == null || !ReferenceEquals(__instance, scaleSetterThrowsOn)) return;
        scaleSetterThrowsOn = null;
        throw new InvalidOperationException("planted: the texture scale could not be written");
    }

    // The stand-in for the body of the game's Bind: the card's new technology name, written inside the call.
    static string nextName;
    static void BindBodyStandIn(object item)
    {
        if (nextName == null) return;
        var cache = F(tItem, "cache"); object boxed = cache.GetValue(item);
        var name = F(cache.FieldType, "DefinitionName");
        name.SetValue(boxed, Activator.CreateInstance(name.FieldType, nextName));
        cache.SetValue(item, boxed);
        nextName = null;
    }
    static IEnumerable<CodeInstruction> ReplaceBindBody(IEnumerable<CodeInstruction> original)
    {
        yield return new CodeInstruction(OpCodes.Ldarg_0);
        yield return new CodeInstruction(OpCodes.Call, typeof(TechCardArtGameDrill).GetMethod(nameof(BindBodyStandIn), ALL));
        yield return new CodeInstruction(OpCodes.Ret);
    }
    static void PlantedSetter()
    {
        if (!rightAnchorThrowsOnce) return;
        rightAnchorThrowsOnce = false;
        throw new InvalidOperationException("planted: the anchor could not be written");
    }

    static void PlantedBottomSetter()
    {
        if (!bottomAnchorThrowsOnce) return;
        bottomAnchorThrowsOnce = false;
        throw new InvalidOperationException("planted: the bottom anchor could not be written");
    }

    static FieldInfo F(Type t, string name) => AccessTools.Field(t, name) ?? throw new InvalidOperationException(t.Name + "." + name + " not found");
    static object Uninitialized(Type t)
    {
        object o = FormatterServices.GetUninitializedObject(t);
        // A Unity object without its native half is "== null" to Unity, and the game's layout tests a widget's parent
        // that way: give it a non-zero native pointer (never followed here).
        var native = typeof(UnityEngine.Object).GetField("m_CachedPtr", ALL) ?? throw new InvalidOperationException("UnityEngine.Object.m_CachedPtr not found");
        native.SetValue(o, new IntPtr(1));
        return o;
    }
    static object Border(bool attach, float percent, float offset) => Activator.CreateInstance(tBorder, attach, percent, 0f, offset);
    static object Pivot(bool attach, float percent) => Activator.CreateInstance(tPivot, attach, percent, 0f, 0f, 0f);

    // One widget's transform, with no anchor attached (the game's own defaults for the four edges and the two pivots).
    static object Transform(float x, float y, float width, float height, float pivotX, float pivotY, object parent)
    {
        object t = Uninitialized(tTransform);
        F(tTransform, "position").SetValue(t, new UnityEngine.Vector3(x, y, 0f));
        F(tTransform, "widthHeight").SetValue(t, new UnityEngine.Vector2(width, height));
        F(tTransform, "pivot").SetValue(t, new UnityEngine.Vector2(pivotX, pivotY));
        F(tTransform, "scale").SetValue(t, UnityEngine.Vector3.one);
        F(tTransform, "leftAnchor").SetValue(t, Border(false, 0f, 0f)); F(tTransform, "rightAnchor").SetValue(t, Border(false, 1f, 0f));
        F(tTransform, "topAnchor").SetValue(t, Border(false, 0f, 0f)); F(tTransform, "bottomAnchor").SetValue(t, Border(false, 1f, 0f));
        F(tTransform, "pivotXAnchor").SetValue(t, Pivot(false, 0f)); F(tTransform, "pivotYAnchor").SetValue(t, Pivot(false, 0f));
        F(tTransform, "parent").SetValue(t, parent);
        F(tTransform, "sortingRange").SetValue(t, tRange.GetField("Invalid", ALL).GetValue(null));   // not in the hierarchy: see the header
        return t;
    }
    static object Image(object transform)
    {
        object image = Uninitialized(tImage);
        F(tImage, "UITransform").SetValue(image, transform);
        F(tImage, "textureScale").SetValue(image, UnityEngine.Vector2.one);   // the prefab's two images: (1, 1), as every image's default
        return image;
    }
    // An image's texture scale through the game's own getter (UIAbstractImage.TextureScale), as "x,y".
    static string Scale(object image)
    {
        var v = (UnityEngine.Vector2)AccessTools.Property(tAbstractImage, "TextureScale").GetValue(image, null);
        return Num(v.x) + "," + Num(v.y);
    }
    static string Scales(Card c) => "front " + Scale(c.Front) + " back " + Scale(c.Back);
    const string Plain = "front 1,1 back 1,1", Mirrored = "front -1,1 back -1,1";

    sealed class Card { public object Item, Root, Box, Backdrop, Front, Back; public string Technology; }

    // The card as the game's prefab has it: 310 x 116; "Artwork", 200 x 200, hung on the card's right edge (Offset
    // -90) and bottom edge (Offset -24); and the backdrop, 450 x 450, centred by its pivot anchors in a group of
    // 306 x 112 that sits 2 inside the card. `extraBox`: a second image hung like the first (a card of another shape).
    // `decoys`: two more images that are NOT the box: one hung on the right, the bottom AND the left edge, one on the
    // right edge only. The card is made WITHOUT a name: it gets its technology when it is bound, inside Bind.
    static Card NewCard(string technology, float rightOffset = R.PrefabRightOffset, float bottomOffset = R.PrefabBottomOffset, bool box = true, bool extraBox = false, bool decoys = false)
    {
        var c = new Card { Item = Uninitialized(tItem), Technology = technology };
        object card = Transform(387.98f, 568.9f, 310f, 116f, 0.5f, 0.5f, null);
        c.Root = card;
        F(tItem, "UITransform").SetValue(c.Item, card);
        // The box and the backdrop start at a place that is NOT theirs (7, 7): where they stand afterwards is the
        // work of the game's layout on their anchors, and of nothing the drill wrote.
        c.Box = Transform(7f, 7f, 200f, 200f, 0f, 0f, card);
        if (box)
        {
            F(tTransform, "rightAnchor").SetValue(c.Box, Border(true, 1f, rightOffset));
            F(tTransform, "bottomAnchor").SetValue(c.Box, Border(true, 1f, bottomOffset));
        }
        // as the prefab has it: the card opens its right-hand tooltips at the box, its left-hand ones at itself
        F(tItem, "rightTooltipAnchor").SetValue(c.Item, c.Box);
        F(tItem, "leftTooltipAnchor").SetValue(c.Item, card);
        object group = Transform(2f, 2f, 306f, 112f, 0f, 0f, card);
        c.Backdrop = Transform(7f, 7f, 450f, 450f, 0.5f, 0.5f, group);
        F(tTransform, "pivotXAnchor").SetValue(c.Backdrop, Pivot(true, 0.5f));
        F(tTransform, "pivotYAnchor").SetValue(c.Backdrop, Pivot(true, 0.5f));
        var images = Array.CreateInstance(tAbstractImage, extraBox ? 3 : decoys ? 4 : 2);
        c.Front = Image(c.Box); c.Back = Image(c.Backdrop);
        images.SetValue(c.Front, 0); images.SetValue(c.Back, 1);
        if (extraBox)
        {
            object second = Transform(0f, 0f, 50f, 50f, 0f, 0f, card);
            F(tTransform, "rightAnchor").SetValue(second, Border(true, 1f, 0f));
            F(tTransform, "bottomAnchor").SetValue(second, Border(true, 1f, 0f));
            images.SetValue(Image(second), 2);
        }
        if (decoys)
        {
            object threeEdges = Transform(0f, 0f, 50f, 50f, 0f, 0f, card);
            F(tTransform, "rightAnchor").SetValue(threeEdges, Border(true, 1f, 0f));
            F(tTransform, "bottomAnchor").SetValue(threeEdges, Border(true, 1f, 0f));
            F(tTransform, "leftAnchor").SetValue(threeEdges, Border(true, 0f, 0f));
            object rightOnly = Transform(0f, 0f, 50f, 50f, 0f, 0f, card);
            F(tTransform, "rightAnchor").SetValue(rightOnly, Border(true, 1f, 0f));
            images.SetValue(Image(threeEdges), 2); images.SetValue(Image(rightOnly), 3);
        }
        F(tItem, "artworkImages").SetValue(c.Item, images);
        return c;
    }
    // The card bound to a technology: its own (the first bind) or another (a pooled card handed out again). The
    // name goes into the card INSIDE the call, where the game's Bind writes it.
    static void CallBind(Card c, string technology)
    {
        if (technology != null) c.Technology = technology;
        nextName = c.Technology;
        bindMethod.Invoke(c.Item, new object[] { Activator.CreateInstance(tInfo) });
    }
    static string Bind(Card c, string technology = null)
    {
        try { CallBind(c, technology); }
        catch (TargetInvocationException ex) { var inner = ex.InnerException ?? ex; return "THREW " + inner.GetType().Name + ": " + inner.Message; }
        Layout(c.Box); Layout(c.Backdrop);
        return Show(c);
    }
    // Bound WITHOUT the drill's layout call: where the box stands is what the game's setters left (a box with a
    // valid sorting range is laid out by the setter itself; one with an Invalid range is not moved at all).
    static string BindLive(Card c, string technology = null)
    {
        try { CallBind(c, technology); }
        catch (TargetInvocationException ex) { var inner = ex.InnerException ?? ex; return "THREW " + inner.GetType().Name + ": " + inner.Message; }
        return Place(c.Box);
    }
    // The game's own layout step: the position from the anchors (what the game runs when the widget is laid out).
    static void Layout(object transform) => layoutMethod.Invoke(transform, new object[] { true });
    static string Num(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture);
    static float AnchorOffset(object transform, string anchor) => (float)F(tBorder, "Offset").GetValue(F(tTransform, anchor).GetValue(transform));
    static string Place(object transform)
    {
        var r = (UnityEngine.Rect)AccessTools.Property(tTransform, "Rect").GetValue(transform, null);
        return Num(r.x) + "," + Num(r.y) + " " + Num(r.width) + "x" + Num(r.height);
    }
    // where the card opens its right-hand tooltips: at the image's box, at the card itself, or somewhere else
    static string Tip(Card c)
    {
        object tip = F(tItem, "rightTooltipAnchor").GetValue(c.Item);
        return ReferenceEquals(tip, c.Box) ? "box" : ReferenceEquals(tip, c.Root) ? "card" : tip == null ? "none" : "other";
    }
    // where the box stands, the two anchor offsets that put it there, and where the backdrop stands
    static string Show(Card c) => "box " + Place(c.Box) + " anchors " + Num(AnchorOffset(c.Box, "rightAnchor")) + "/" + Num(AnchorOffset(c.Box, "bottomAnchor")) + " backdrop " + Place(c.Backdrop);
    // The same from the rule the Tech Tree window draws with (editor/TechCardArtRules.cs), for a card whose top left corner is the origin.
    static string Window(int x, int y, int scale = 100)
    {
        R.Box(0f, 0f, 1f, new R.Offset(x, y, false, scale), out float left, out float top, out float side);
        return Num(left) + "," + Num(top) + " " + Num(side) + "x" + Num(side);
    }

    const string Backdrop = " backdrop -72,-169 450x450";   // centred in the 306 x 112 group: 153 - 225, 56 - 225
    const string Unmoved = "box 200,-60 200x200 anchors -90/-24" + Backdrop;
    const string MovedA = "box 160,-48 200x200 anchors -50/-36" + Backdrop;    // A = -40, 12: 310 - 200 + 50, 116 - 200 + 36
    const string MovedB = "box 230,-60 200x200 anchors -120/-24" + Backdrop;   // B = 30, 0
    const string MovedD = "box 600,-460 200x200 anchors -490/376" + Backdrop;  // D = 400, -400, the limit both ways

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

    // What 2,000 calls of the game's own Bind cost, entered as the game enters it: through the method Harmony
    // patched (the drill's prefix that skips the body, then the hook's postfix). The call is a compiled delegate, so
    // the caller allocates nothing itself (a reflection call would box its argument every time). The collector's
    // counter moves in 4 KB blocks, so a batch is 2,000 binds: one small object allocated per bind fills a dozen.
    // The least of six batches without a collection; none such = MaxValue = FAIL.
    static long BytesOver2000Binds(object item)
    {
        var target = System.Linq.Expressions.Expression.Parameter(typeof(object), "item");
        var info = System.Linq.Expressions.Expression.Variable(tInfo, "info");
        var call = System.Linq.Expressions.Expression.Lambda<Action<object>>(
            System.Linq.Expressions.Expression.Block(new[] { info },
                System.Linq.Expressions.Expression.Call(System.Linq.Expressions.Expression.Convert(target, tItem), bindMethod, info)), target).Compile();
        for (int i = 0; i < 50; i++) call(item);
        long least = long.MaxValue;
        for (int batch = 0; batch < 6; batch++)
        {
            int collections = GC.CollectionCount(0); long before = GC.GetTotalMemory(false);
            for (int i = 0; i < 2000; i++) call(item);
            long after = GC.GetTotalMemory(false);
            if (GC.CollectionCount(0) == collections && after >= before) least = Math.Min(least, after - before);
        }
        return least;
    }

    static int Verdict()
    {
        Console.WriteLine(checks + " checks, " + fails + " failed");
        Console.WriteLine(fails == 0 ? "DRILL PASS" : "DRILL FAIL (" + fails + ")");
        return fails == 0 ? 0 : 1;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    static int Run(string scratch)
    {
        bool mono = Type.GetType("Mono.Runtime") != null;
        Console.WriteLine("runtime: " + (mono ? "Mono" : ".NET Framework") + (IntPtr.Size == 8 ? " 64-bit" : " 32-bit"));
        if (!mono) { Console.WriteLine("DRILL FAIL (this drill runs on Mono only: .NET Framework cannot compile the game's Bind)"); return 1; }
        string stage = Environment.GetEnvironmentVariable("HAF_DRILL_STAGE") ?? "";
        Console.WriteLine("stage: " + stage);

        var cs = Assembly.LoadFrom(Path.Combine(Managed, "Assembly-CSharp.dll"));
        tItem = cs.GetType("Amplitude.Mercury.UI.TechnologyItem", true);
        tAbstractImage = F(tItem, "artworkImages").FieldType.GetElementType();
        tImage = tAbstractImage.Assembly.GetType(tAbstractImage.Namespace + ".UIImage", true);   // the prefab's two images are of this class
        tTransform = F(tAbstractImage, "UITransform").FieldType;
        tBorder = F(tTransform, "rightAnchor").FieldType;
        tPivot = F(tTransform, "pivotXAnchor").FieldType;
        tRange = F(tTransform, "sortingRange").FieldType;
        bindMethod = AccessTools.Method(tItem, "Bind") ?? throw new InvalidOperationException("TechnologyItem.Bind not found");
        tInfo = bindMethod.GetParameters()[0].ParameterType.GetElementType();
        layoutMethod = AccessTools.Method(tTransform, "RecomputeLocalPosAndSizeWithAnchoring") ?? throw new InvalidOperationException("UITransform.RecomputeLocalPosAndSizeWithAnchoring not found");

        var logSource = new BepInEx.Logging.ManualLogSource("drill");
        logSource.LogEvent += (s, e) => { log.Add(e.Level + ": " + e.Data); Console.WriteLine("      log " + e.Level + ": " + e.Data); };
        Plugin.Log = logSource;
        // where the hook looks for haf_tech_card_art.json: a folder of this run's own
        string config = Path.Combine(scratch, "config-" + stage);
        Directory.CreateDirectory(config);
        typeof(BepInEx.Paths).GetProperty("ConfigPath", ALL).SetValue(null, config, null);
        string listFile = Path.Combine(config, R.FileName);
        TechCardArt.ComponentOf = (image, type) => throw new InvalidOperationException("the drill's widgets have no native half: Unity was asked for a component");

        var me = typeof(TechCardArtGameDrill);
        var h = new Harmony("drill");
        h.Patch(bindMethod, transpiler: new HarmonyMethod(me.GetMethod(nameof(ReplaceBindBody), ALL)));
        h.Patch(AccessTools.Property(tTransform, "RightAnchor").GetSetMethod(true), prefix: new HarmonyMethod(me.GetMethod(nameof(PlantedSetter), ALL)));
        h.Patch(AccessTools.Property(tTransform, "BottomAnchor").GetSetMethod(true), postfix: new HarmonyMethod(me.GetMethod(nameof(PlantedBottomSetter), ALL)));
        h.Patch(AccessTools.Property(tTransform, "WidthHeight").GetSetMethod(true), postfix: new HarmonyMethod(me.GetMethod(nameof(PlantedSizeSetter), ALL)));
        h.Patch(AccessTools.Property(tAbstractImage, "TextureScale").GetSetMethod(true), prefix: new HarmonyMethod(me.GetMethod(nameof(PlantedScaleSetter), ALL)),
                postfix: new HarmonyMethod(me.GetMethod(nameof(PlantedScaleSetterAfter), ALL)));

        Console.WriteLine("--- CONTROL: the game's own code, HAF's hook not applied ---");
        var control = NewCard("Technology_A");
        string built = "box " + Place(control.Box) + " backdrop " + Place(control.Backdrop);
        Check("the card is built with its box and its backdrop at a place that is not theirs", built == "box 7,7 200x200 backdrop -218,-218 450x450", built);
        Check("the prefab's numbers through the game's own layout: the box 200 right of the card's left edge and 60 above its top, the backdrop centred",
              Bind(control) == Unmoved, Show(control));
        Check("    which is where the Tech Tree window draws a box without an offset", "box " + Window(0, 0) + " anchors -90/-24" + Backdrop == Unmoved, Window(0, 0));
        F(tTransform, "rightAnchor").SetValue(control.Box, Border(true, 1f, -50f));
        F(tTransform, "bottomAnchor").SetValue(control.Box, Border(true, 1f, -36f));
        Layout(control.Box);
        Check("the game's layout on anchors written by hand: Offset 40 higher is 40 to the LEFT, Offset 12 lower is 12 DOWN",
              Show(control) == MovedA, Show(control));
        Check("no word in the log so far", log.Count == 0, Log());

        Console.WriteLine("--- the hook, applied as the plugin applies it ---");
        if (stage == "full" || stage == "off" || stage == "locked")
            File.WriteAllText(listFile, "{\n    \"offsets\": [\n        {\n            \"technology\": \"Technology_A\",\n            \"x\": -40,\n            \"y\": 12\n        },\n" +
                "        {\n            \"technology\": \"Technology_B\",\n            \"x\": 30,\n            \"y\": 0,\n            \"mirror\": true\n        },\n" +
                "        {\n            \"technology\": \"Technology_D\",\n            \"x\": 4000,\n            \"y\": -4000,\n            \"mirror\": false,\n            \"scale\": 100\n        },\n        {\n            \"x\": 5,\n            \"y\": 5\n        }\n    ]\n}");
        else if (stage == "broken") File.WriteAllText(listFile, "{ \"offsets\": [ { \"technology\": \"Technology_A\", \"x\": -40");
        else if (stage != "nofile")
            TechCardArt.SetOffsets(new Dictionary<string, R.Offset>(StringComparer.Ordinal) { { "Technology_A", new R.Offset(-40, 12) } });
        { var applied = h.CreateClassProcessor(typeof(Hk_TechCardArt)).Patch(); Check("Hk_TechCardArt patched the game's TechnologyItem.Bind", applied != null && applied.Count == 1); }
        Check("    and said so", log.Count == 1 && log[0].StartsWith("Info: [TechArt] hooked TechnologyItem.Bind"), Log());
        log.Clear();

        if (stage == "nofile" || stage == "broken")
        {
            var card = NewCard("Technology_A");
            Check(stage == "nofile" ? "no list file: the card's image stays where the game has it" : "a list file that is cut off: the card's image stays where the game has it",
                  Bind(card) == Unmoved && TechCardArt.Listed == 0 && TechCardArt.Remembered == 0, Show(card));
            if (stage == "nofile") Check("    and not a word in the log", log.Count == 0, Log());
            else Check("    and the file is named in the log as not used, with the reason, once",
                       log.Count == 1 && log[0].StartsWith("Error: [TechArt] " + R.FileName + " is not used: not valid JSON"), Log());
            // The bind of a card costs nothing then: not one read of the card (a card that has no images at all is
            // not even looked at), nothing allocated. The collector's counter moves in 4 KB blocks, so a batch is
            // 2,000 binds: one small object allocated per bind fills a dozen blocks.
            object bare = Uninitialized(tItem);
            long least = BytesOver2000Binds(bare);
            Check("    2,000 calls of the game's Bind, hooked, on a card that has no images at all: nothing read, nothing allocated, nothing logged",
                  least == 0 && log.Count == (stage == "nofile" ? 0 : 1), least + " bytes over 2,000 binds | " + Log());
            return Verdict();
        }

        if (stage == "locked")
        {
            // the list file held by another program at the moment the game binds its first card
            var card = NewCard("Technology_A");
            string bound;
            using (new FileStream(listFile, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) bound = Bind(card);
            Check("a list file another program holds at the first bind: the game's Bind does not see the failure, the image stays where the game has it", bound == Unmoved && TechCardArt.Remembered == 0, bound);
            Check("    said once, as an error that names the file, the cause, and that it is read once per launch",
                  log.Count == 1 && log[0].StartsWith("Error: [TechArt] " + R.FileName + " could not be read (it is read once per launch") && log[0].Contains("IOException"), Log());
            Check("    the file free again, the next bind: still the game's place and no second line (read once per launch)", Bind(card) == Unmoved && log.Count == 1, Show(card) + " | " + Log());
            return Verdict();
        }

        if (stage == "off")
        {
            // [Technologies] TechCardImageOffsets = false from the start, with a list file in place
            typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", ALL).SetValue(null, Path.Combine(scratch, "BepInEx.cfg"), null);
            var early = new BepInEx.Configuration.ConfigFile(Path.Combine(scratch, "off.cfg"), false);
            Plugin.TechCardImageOffsets = early.Bind("Technologies", "TechCardImageOffsets", true, "drill");
            Plugin.TechCardImageOffsets.Value = false;
            var card = NewCard("Technology_A");
            Check("the switch off from the start, a list file in place: the image stays where the game has it", Bind(card) == Unmoved && Tip(card) == "box" && TechCardArt.Remembered == 0, Show(card));
            Check("    the file is not read: no count line, not a word in the log", log.Count == 0, Log());
            long least = BytesOver2000Binds(Uninitialized(tItem));
            Check("    2,000 calls of the game's Bind, hooked, with the switch off: nothing allocated, nothing logged", least == 0 && log.Count == 0, least + " bytes over 2,000 binds | " + Log());
            Plugin.TechCardImageOffsets.Value = true;
            Check("    switched on, the next bind reads the file and moves the image", Bind(card) == MovedA && log.Count == 3 && log[1].StartsWith("Info: [TechArt] 3 technologies have the image"), Show(card) + " | " + Log());
            return Verdict();
        }

        if (stage == "unknown")
        {
            TechCardArt.Apply(new object());
            Check("a card class of an unknown shape: said once, as a warning that names the missing member",
                  log.Count == 1 && log[0].StartsWith("Warning: [TechArt] the images of the tech screen's cards stay where the game has them:") && log[0].Contains("TechnologyDefinitionName not found"), Log());
            var card = NewCard("Technology_A");
            Check("    after that a listed technology's card keeps the game's place, without another word", Bind(card) == Unmoved && log.Count == 1 && TechCardArt.Remembered == 0, Show(card) + " | " + Log());
            return Verdict();
        }
        if (stage == "twoboxes" || stage == "nobox")
        {
            var card = stage == "twoboxes" ? NewCard("Technology_A", extraBox: true) : NewCard("Technology_A", box: false);
            string shown = Bind(card);
            // the card without such an image has its first image where the drill built it, held by no anchor (offsets 0 / 0)
            Check(stage == "twoboxes" ? "a card with TWO images hung on its right and bottom edges: neither is moved" : "a card with NO image hung on its right and bottom edges: nothing is moved",
                  shown == (stage == "twoboxes" ? Unmoved : "box 7,7 200x200 anchors 0/0" + Backdrop) && TechCardArt.Remembered == 0, shown);
            Check("    said once, as a warning that names the technology and the count",
                  log.Count == 1 && log[0].Contains("a card is expected to have ONE image that hangs on its right and bottom edges, and 'Technology_A' has " + (stage == "twoboxes" ? "2" : "0")), Log());
            var next = NewCard("Technology_A");
            Check("    a malformed card does not disable a later card of the known shape or prevent pooled restoration",
                  Bind(next) == MovedA && Bind(next, "Technology_C") == Unmoved && TechCardArt.Remembered == 0, Show(next) + " | " + Log());
            return Verdict();
        }
        if (stage != "full") { Console.WriteLine("DRILL FAIL (unknown stage '" + stage + "')"); return 1; }

        // ---- the list from the file, as the editor writes it ----
        var a = NewCard("Technology_A");
        string first = Bind(a);
        Check("the list is read from " + R.FileName + " at the first bind: 3 technologies, the entry without a name left out and said",
              TechCardArt.Listed == 3 && log.Count == 3 && log[0].StartsWith("Warning: [TechArt] 1 entry of " + R.FileName + " is not an offset")
              && log[1].StartsWith("Info: [TechArt] 3 technologies have the image of their tech screen card moved"), Log());
        Check("A = -40, 12: the game's layout puts the box 40 to the left and 12 down; the backdrop stays", first == MovedA, first);
        Check("    which is where the Tech Tree window draws it", MovedA.StartsWith("box " + Window(-40, 12) + " "), Window(-40, 12));
        Check("    the first moved image is in the log, once", log[2].StartsWith("Info: [TechArt] the image of a tech screen card is moved by its offset from " + R.FileName + " (first: Technology_A, -40 to the right and 12 down)"), Log());
        Check("    bound a second time: the same place, nothing added up, nothing logged", Bind(a) == MovedA && log.Count == 3, Show(a) + " | " + Log());

        var b = NewCard("Technology_B");
        Check("B = 30, 0: 30 to the right, the bottom anchor not touched", Bind(b) == MovedB && MovedB.StartsWith("box " + Window(30, 0) + " "), Show(b));
        Check("    B is mirrored in the file: both images' texture scale turned over by the game's setter, A's (not mirrored) left as the game has it",
              Scales(b) == Mirrored && Scales(a) == Plain && TechCardArt.MirrorRemembers(b.Front) && TechCardArt.MirrorRemembers(b.Back) && !TechCardArt.MirrorRemembers(a.Front), Scales(b) + " | A " + Scales(a));
        var d = NewCard("Technology_D");
        Check("D = 4000, -4000 in the file: limited to 400 each way", Bind(d) == MovedD && MovedD.StartsWith("box " + Window(400, -400) + " "), Show(d));
        var c = NewCard("Technology_C");
        Check("C is not in the list: where the game has it, and nothing remembered for it", Bind(c) == Unmoved && !TechCardArt.Remembers(c.Box), Show(c));
        Check("    three boxes are remembered as moved", TechCardArt.Remembered == 3 && TechCardArt.Remembers(a.Box) && TechCardArt.Remembers(b.Box) && TechCardArt.Remembers(d.Box), TechCardArt.Remembered + " remembered");

        // ---- which image is the box: hung on the right and the bottom edge AND ON NOTHING ELSE ----
        var decoy = NewCard("Technology_A", decoys: true);
        int beforeDecoy = log.Count;
        Check("a card with two more images that are not the box (one hung on right, bottom AND left; one on the right only): the one box is found and moved, nothing said",
              Bind(decoy) == MovedA && log.Count == beforeDecoy, Show(decoy) + " | " + Log());
        var backLate = NewCard("Technology_A");
        F(tImage, "UITransform").SetValue(backLate.Back, null);
        TechCardArt.ComponentOf = (image, type) => null;
        Check("the BACKDROP without a transform, the box with one: the box is found and moved all the same, nothing said",
              Bind(backLate) == MovedA && log.Count == beforeDecoy, Show(backLate) + " | " + Log());
        TechCardArt.ComponentOf = (image, type) => throw new InvalidOperationException("the drill's widgets have no native half: Unity was asked for a component");

        // ---- the cards are pooled: one card, one technology after another ----
        Check("the card of A given to B (a pooled card): B's place, from the game's own anchors and not on top of A's", Bind(a, "Technology_B") == MovedB, Show(a));
        Check("    then given to C, which has no offset: back where the game has it, to the bit, and forgotten", Bind(a, "Technology_C") == Unmoved && !TechCardArt.Remembers(a.Box), Show(a));
        Check("    then to D and back to A: A's place again", Bind(a, "Technology_D") == MovedD && Bind(a, "Technology_A") == MovedA, Show(a));
        string cycled = "";
        for (int i = 0; i < 200; i++) cycled = Bind(a, i % 4 == 0 ? "Technology_B" : i % 4 == 1 ? "Technology_C" : i % 4 == 2 ? "Technology_D" : "Technology_A");
        Check("    200 more binds through B, C, D, A: still A's place to the bit (nothing drifts)", cycled == MovedA, cycled);

        // ---- a box that IS in the hierarchy, as a card under the loaded tech screen: the game's setter lays it out itself ----
        var live = NewCard("Technology_A");
        F(tTransform, "sortingRange").SetValue(live.Box, Activator.CreateInstance(tRange, 5L, 6L));
        var parked = NewCard("Technology_A");
        int beforeLive = log.Count;
        Check("control: a box with an Invalid sorting range is NOT moved by the setter alone (it stays where the drill built it until the layout step runs)", BindLive(parked) == "7,7 200x200", Place(parked.Box));
        Check("a box with a VALID sorting range: the game's setter alone puts it at A's place, with no layout call by the drill and no failure logged",
              BindLive(live) == "160,-48 200x200" && log.Count == beforeLive, Place(live.Box) + " | " + Log());
        Check("    given to B, to D, and to a technology without an offset: the setter puts it there each time, and back where the game has it",
              BindLive(live, "Technology_B") == "230,-60 200x200" && BindLive(live, "Technology_D") == "600,-460 200x200" && BindLive(live, "Technology_C") == "200,-60 200x200" && log.Count == beforeLive, Place(live.Box) + " | " + Log());

        // ---- where the card's tooltips open: at the box (the game's own), or at the card once the box is left of its edge ----
        Check("the tooltips of a card whose image is moved but still reaches past the card (A = -40, B = 30) open at the box, as the game has it",
              Tip(a) == "box" && Tip(b) == "box" && Tip(c) == "box", Tip(a) + " " + Tip(b) + " " + Tip(c));
        TechCardArt.SetOffsets(new Dictionary<string, R.Offset>(StringComparer.Ordinal) {
            { "Technology_A", new R.Offset(-40, 12) }, { "Technology_B", new R.Offset(30, 0) }, { "Technology_D", new R.Offset(400, -400) },
            { "Technology_E", new R.Offset(-90, 0) }, { "Technology_F", new R.Offset(-91, 0) }, { "Technology_G", new R.Offset(-300, 40) } });
        var tips = NewCard("Technology_E");
        Check("X = -90, the box flush with the card's right edge: still the box", Bind(tips) == "box 110,-60 200x200 anchors 0/-24" + Backdrop && Tip(tips) == "box", Show(tips) + " tip " + Tip(tips));
        Check("X = -91, one unit inside the card: the tooltips open at the CARD", Bind(tips, "Technology_F") == "box 109,-60 200x200 anchors 1/-24" + Backdrop && Tip(tips) == "card", Show(tips) + " tip " + Tip(tips));
        Check("    X = -300: the card", Bind(tips, "Technology_G") == "box -100,-20 200x200 anchors 210/-64" + Backdrop && Tip(tips) == "card", Show(tips) + " tip " + Tip(tips));
        Check("    the card given back to A (-40): the box again", Bind(tips, "Technology_A") == MovedA && Tip(tips) == "box", Show(tips) + " tip " + Tip(tips));
        Check("    to G and then to C, which has no offset: the box again, with the image back", Bind(tips, "Technology_G").StartsWith("box -100,-20 ") && Tip(tips) == "card" && Bind(tips, "Technology_C") == Unmoved && Tip(tips) == "box" && !TechCardArt.Remembers(tips.Box), Show(tips) + " tip " + Tip(tips));
        var elsewhere = NewCard("Technology_G");
        object foreign = Transform(0f, 0f, 10f, 10f, 0f, 0f, null);
        F(tItem, "rightTooltipAnchor").SetValue(elsewhere.Item, foreign);
        Check("a card that opens its tooltips somewhere else than at the box (another game version): the image is moved, the tooltip's place is not touched",
              Bind(elsewhere).StartsWith("box -100,-20 ") && ReferenceEquals(F(tItem, "rightTooltipAnchor").GetValue(elsewhere.Item), foreign), Show(elsewhere) + " tip " + Tip(elsewhere));
        Check("    nor when that card is put back", Bind(elsewhere, "Technology_C") == Unmoved && ReferenceEquals(F(tItem, "rightTooltipAnchor").GetValue(elsewhere.Item), foreign), Tip(elsewhere));
        var leftTip = F(tItem, "leftTooltipAnchor");
        Check("    the left-hand tooltip anchor of every card is the card, untouched", ReferenceEquals(leftTip.GetValue(tips.Item), tips.Root) && ReferenceEquals(leftTip.GetValue(a.Item), a.Root));

        // ---- a card whose anchors are not the prefab's: the offset is taken from what the card HAS ----
        var other = NewCard("Technology_C", rightOffset: -100f, bottomOffset: 0f);
        Check("a card whose own anchors are -100 / 0 (not the prefab's): unmoved at 210, -84", Bind(other) == "box 210,-84 200x200 anchors -100/0" + Backdrop, Show(other));
        Check("    given to A: 40 left and 12 down of ITS place, and back to it afterwards",
              Bind(other, "Technology_A") == "box 170,-72 200x200 anchors -60/-12" + Backdrop && Bind(other, "Technology_C") == "box 210,-84 200x200 anchors -100/0" + Backdrop, Show(other));

        // ---- an image that has no transform yet ----
        var late = NewCard("Technology_A");
        F(tImage, "UITransform").SetValue(late.Front, null);
        int asked = 0;
        TechCardArt.ComponentOf = (image, type) => { asked++; return ReferenceEquals(image, late.Front) && type == tTransform ? late.Box : null; };
        Check("an image without its transform (bound before the game loaded it): Unity is asked for it, once, and the box is moved", Bind(late) == MovedA && asked == 1, Show(late) + " | asked " + asked);
        var never = NewCard("Technology_A");
        F(tImage, "UITransform").SetValue(never.Front, null);
        TechCardArt.ComponentOf = (image, type) => null;
        int before2 = log.Count;
        Check("an image with no transform at all: this card is left alone and it is said once, as a warning, not as a verdict on every card",
              Bind(never) == Unmoved && log.Count == before2 + 1 && log[before2].StartsWith("Warning: [TechArt] a tech screen card was bound before its images had a transform ('Technology_A')"), Show(never) + " | " + Log());
        F(tImage, "UITransform").SetValue(never.Front, never.Box);
        Check("    bound again once it has one: moved, and other cards were never switched off", Bind(never) == MovedA && Bind(b) == MovedB && log.Count == before2 + 1, Show(never) + " | " + Log());
        TechCardArt.ComponentOf = (image, type) => throw new InvalidOperationException("the drill's widgets have no native half: Unity was asked for a component");

        // ---- a failure inside the game's setter ----
        var failing = NewCard("Technology_A");
        rightAnchorThrowsOnce = true;
        int before3 = log.Count;
        string failed = Bind(failing);
        Check("a failure in the game's anchor setter (planted, once): the game's Bind does not see it, the card keeps what it had",
              failed == Unmoved && !rightAnchorThrowsOnce, failed);
        Check("    and the failure is in the log, as a warning, by its cause",
              log.Count == before3 + 1 && log[before3].StartsWith("Warning: [TechArt] moving, scaling or mirroring the image of a tech screen card failed") && log[before3].Contains("planted: the anchor could not be written"), Log());
        Check("    the cause itself is what is named, not the reflection call's wrapper around it",
              log[before3].Contains("(first occurrence of this failure): System.InvalidOperationException: planted") && !log[before3].Split('\n')[0].Contains("TargetInvocationException"), log[before3].Split('\n')[0]);
        Check("    the next bind of that card moves it", Bind(failing) == MovedA && log.Count == before3 + 1, Show(failing));
        rightAnchorThrowsOnce = true;
        Bind(NewCard("Technology_A"));
        Check("    the same failure a second time: no second line in the log", !rightAnchorThrowsOnce && log.Count == before3 + 1, Log());
        var failTip = NewCard("Technology_G");
        rightAnchorThrowsOnce = true;
        string failedTip = Bind(failTip);
        Check("    the same failure on a card whose tooltips would go to the card (G = -300): the image is not moved and the tooltips stay at the box (the anchors are written first)",
              failedTip == Unmoved && Tip(failTip) == "box" && !rightAnchorThrowsOnce, failedTip + " tip " + Tip(failTip));

        var failedRebind = NewCard("Technology_A");
        Bind(failedRebind);
        bottomAnchorThrowsOnce = true;
        string afterSecondSetter = Bind(failedRebind, "Technology_G");
        Check("a failure after the second setter changes its anchor rolls back both anchors of the reused card",
              afterSecondSetter == MovedA && Tip(failedRebind) == "box" && !bottomAnchorThrowsOnce,
              afterSecondSetter + " tip " + Tip(failedRebind));

        // ---- the switch: [Technologies] TechCardImageOffsets ----
        // BepInEx's ConfigFile opens its own core file when the class is first touched: point that at the scratch folder
        typeof(BepInEx.Paths).GetProperty("BepInExConfigPath", ALL).SetValue(null, Path.Combine(scratch, "BepInEx.cfg"), null);
        var switches = new BepInEx.Configuration.ConfigFile(Path.Combine(scratch, "drill.cfg"), false);
        Plugin.TechCardImageOffsets = switches.Bind("Technologies", "TechCardImageOffsets", true, "drill");
        Plugin.TechCardImageOffsets.Value = false;
        Check("TechCardImageOffsets = false, no bind: a moved image stays where it is until its card is bound", Show(b) == MovedB && TechCardArt.Remembers(b.Box), Show(b));
        Check("    bound with the switch off: back where the game has it, and forgotten", Bind(b) == Unmoved && !TechCardArt.Remembers(b.Box), Show(b));
        Plugin.TechCardImageOffsets.Value = true;
        var gone = NewCard("Technology_G");
        Bind(gone);
        Plugin.TechCardImageOffsets.Value = false;
        Check("    a card whose tooltips were at the card: image and tooltip anchor both back", Tip(gone) == "card" && Bind(gone) == Unmoved && Tip(gone) == "box", Show(gone) + " tip " + Tip(gone));
        Check("    a card that was never moved is not touched with the switch off", Bind(NewCard("Technology_A")) == Unmoved);
        Plugin.TechCardImageOffsets.Value = true;
        Check("TechCardImageOffsets = true again, bound: moved", Bind(b) == MovedB, Show(b));

        // ---- the mirror: the picture left for right, by the images' own texture scale (the game's setter) ----
        TechCardArt.SetOffsets(new Dictionary<string, R.Offset>(StringComparer.Ordinal) {
            { "Technology_A", new R.Offset(-40, 12) }, { "Technology_B", new R.Offset(30, 0, true) }, { "Technology_M", new R.Offset(0, 0, true) } });
        {
            var m = NewCard("Technology_M");
            int beforeMirror = log.Count;
            Check("M = 0, 0 mirrored: the box stays where the game has it and its anchors are not even remembered; both images mirrored; nothing said",
                  Bind(m) == Unmoved && !TechCardArt.Remembers(m.Box) && Scales(m) == Mirrored && log.Count == beforeMirror, Show(m) + " | " + Scales(m) + " | " + Log());
            Check("    the tooltips stay at the box", Tip(m) == "box", Tip(m));
            Check("    the pooled card given to C (no entry): both images back to the game's (1, 1), and forgotten",
                  Bind(m, "Technology_C") == Unmoved && Scales(m) == Plain && !TechCardArt.MirrorRemembers(m.Front) && !TechCardArt.MirrorRemembers(m.Back), Scales(m));
            Check("    to B (moved AND mirrored), then to A (moved, not mirrored): B's place mirrored, then A's place as the game shows the picture",
                  Bind(m, "Technology_B") == MovedB && Scales(m) == Mirrored && Bind(m, "Technology_A") == MovedA && Scales(m) == Plain, Show(m) + " | " + Scales(m));
            for (int i = 0; i < 201; i++) Bind(m, i % 3 == 0 ? "Technology_M" : i % 3 == 1 ? "Technology_C" : "Technology_B");   // i = 200 is B
            Check("    201 more binds through M, C, B: ends on B, mirrored once (a scale turned over twice would show the picture as the game has it)",
                  Scales(m) == Mirrored && Show(m) == MovedB, Scales(m));

            // an image the game itself zooms (its prefab scale is not 1, 1): the X turned over from THAT, the Y kept, and back to the bit
            var zoomed = NewCard("Technology_M");
            F(tImage, "textureScale").SetValue(zoomed.Front, new UnityEngine.Vector2(1.15f, 0.9f));
            Bind(zoomed);
            string zoomedOn = Scale(zoomed.Front);
            Bind(zoomed, "Technology_C");
            Check("an image whose own texture scale is 1.15, 0.9: mirrored to -1.15, 0.9, and given back exactly 1.15, 0.9",
                  zoomedOn == Num(-1.15f) + "," + Num(0.9f) && Scale(zoomed.Front) == Num(1.15f) + "," + Num(0.9f), zoomedOn + " -> " + Scale(zoomed.Front));

            // a failure inside the game's texture scale setter, on the SECOND image: the first one is put back too
            var failingScale = NewCard("Technology_M");
            scaleSetterThrowsOn = failingScale.Back;
            int beforeFail = log.Count;
            string failedShow = Bind(failingScale);
            Check("a failure in the game's texture scale setter on the backdrop (planted, once): the game's Bind does not see it, BOTH images keep the game's scale",
                  scaleSetterThrowsOn == null && failedShow == Unmoved && Scales(failingScale) == Plain
                  && !TechCardArt.MirrorRemembers(failingScale.Front) && !TechCardArt.MirrorRemembers(failingScale.Back), failedShow + " | " + Scales(failingScale));
            Check("    said once, as a warning that names the cause",
                  log.Count == beforeFail + 1 && log[beforeFail].StartsWith("Warning: [TechArt] moving, scaling or mirroring the image of a tech screen card failed") && log[beforeFail].Contains("planted: the texture scale could not be written"), Log());
            F(tImage, "textureScale").SetValue(failingScale.Front, new UnityEngine.Vector2(1.25f, 0.75f));
            Check("    the next bind of that card mirrors the game's current scale", Bind(failingScale) == Unmoved
                  && Scale(failingScale.Front) == Num(-1.25f) + "," + Num(0.75f) && Scale(failingScale.Back) == "-1,1"
                  && log.Count == beforeFail + 1, Scales(failingScale) + " | " + Log());

            // a failure AFTER the setter wrote, on the backdrop, while a mirrored card is given a technology that is
            // not mirrored (the review of PR #401: the front was forgotten before the backdrop failed, put back to
            // mirrored by the roll-back, and from then on taken for the game's own scale: the wrong way round for good)
            var unmirror = NewCard("Technology_B");
            Bind(unmirror);
            scaleSetterThrowsAfterOn = unmirror.Back;
            int beforeUnmirror = log.Count;
            Bind(unmirror, "Technology_C");
            Check("a failure in the texture scale setter AFTER it wrote, on the backdrop, while un-mirroring (planted, once): both images still mirrored as before, both still remembered",
                  scaleSetterThrowsAfterOn == null && Scales(unmirror) == Mirrored && TechCardArt.MirrorRemembers(unmirror.Front) && TechCardArt.MirrorRemembers(unmirror.Back) && log.Count == beforeUnmirror + 1,
                  Scales(unmirror) + " | " + Log());
            Check("    the next bind to C: the game's (1, 1) on both, forgotten; then B: mirrored; then C: the game's again (nothing kept the wrong way round)",
                  Bind(unmirror, "Technology_C") == Unmoved && Scales(unmirror) == Plain && !TechCardArt.MirrorRemembers(unmirror.Front)
                  && Bind(unmirror, "Technology_B") == MovedB && Scales(unmirror) == Mirrored && Bind(unmirror, "Technology_C") == Unmoved && Scales(unmirror) == Plain, Scales(unmirror));

            // a card this hook leaves alone is left alone WHOLE: a mirrored technology on a card whose anchor setter
            // fails, and on a card of another shape
            var anchorFails = NewCard("Technology_B");
            rightAnchorThrowsOnce = true;
            string anchorFailed = Bind(anchorFails);
            Check("a mirrored technology (B) whose anchor setter fails (planted, once): the box keeps the game's place AND both images the game's scale",
                  !rightAnchorThrowsOnce && anchorFailed == Unmoved && Scales(anchorFails) == Plain && !TechCardArt.MirrorRemembers(anchorFails.Front), anchorFailed + " | " + Scales(anchorFails));
            var twoBoxes = NewCard("Technology_M", extraBox: true);
            Check("a mirrored technology (M) on a card with TWO images hung on its right and bottom edges: nothing mirrored either",
                  Bind(twoBoxes) == Unmoved && Scales(twoBoxes) == Plain && !TechCardArt.MirrorRemembers(twoBoxes.Front), Scales(twoBoxes));

            // the switch off: a mirrored card bound again shows the picture as the game has it
            Plugin.TechCardImageOffsets.Value = false;
            Check("TechCardImageOffsets = false, a mirrored card bound again: both images back to the game's scale, and forgotten",
                  Bind(failingScale) == Unmoved && Scale(failingScale.Front) == Num(1.25f) + "," + Num(0.75f)
                  && Scale(failingScale.Back) == "1,1" && !TechCardArt.MirrorRemembers(failingScale.Front), Scales(failingScale));
            Plugin.TechCardImageOffsets.Value = true;
            Check("    on again: mirrored", Bind(failingScale) == Unmoved && Scale(failingScale.Front) == Num(-1.25f) + "," + Num(0.75f)
                  && Scale(failingScale.Back) == "-1,1", Scales(failingScale));
        }

        // ---- the scale: the box itself larger or smaller about its centre, by the game's own size setter ----
        TechCardArt.SetOffsets(new Dictionary<string, R.Offset>(StringComparer.Ordinal) {
            { "Technology_A", new R.Offset(-40, 12) }, { "Technology_L", new R.Offset(0, 0, false, 150) }, { "Technology_S", new R.Offset(0, 0, false, 50) },
            { "Technology_T", new R.Offset(-40, 12, true, 73) }, { "Technology_P", new R.Offset(-50, -50, false, 150) },
            { "Technology_U", new R.Offset(-41, 0, false, 50) }, { "Technology_V", new R.Offset(-140, 0, false, 150) },
            { "Technology_W", new R.Offset(-125, 0, false, 150) } });
        {
            const string Large = "box 150,-110 300x300 anchors -140/-74" + Backdrop;    // 310 - 300 + 140, 116 - 300 + 74
            const string Small = "box 250,-10 100x100 anchors -40/26" + Backdrop;       // 310 - 100 + 40, 116 - 100 - 26
            const string Tilted = "box 187,-21 146x146 anchors -23/-9" + Backdrop;      // 73 percent of 200 = 146, 27 less a side: 310 - 146 + 23, 116 - 146 + 9
            var s = NewCard("Technology_L");
            int beforeScale = log.Count;
            Check("L at 150 percent: the game's layout puts a box of 300 with the centre where the game has it; the backdrop stays; the texture scale is not touched; nothing said",
                  Bind(s) == Large && Scales(s) == Plain && TechCardArt.Remembers(s.Box) && log.Count == beforeScale, Show(s) + " | " + Scales(s) + " | " + Log());
            Check("    which is where the Tech Tree window draws it", Large.StartsWith("box " + Window(0, 0, 150) + " "), Window(0, 0, 150));
            Check("    bound a second time: the same size, not 150 percent of 300", Bind(s) == Large, Show(s));
            Check("    the pooled card given to S, 50 percent: half of the GAME's size", Bind(s, "Technology_S") == Small && Small.StartsWith("box " + Window(0, 0, 50) + " "), Show(s));
            Check("    to T, moved, scaled to 73 percent and mirrored: all three", Bind(s, "Technology_T") == Tilted && Tilted.StartsWith("box " + Window(-40, 12, 73) + " ") && Scales(s) == Mirrored, Show(s) + " | " + Scales(s));
            Check("    to A, moved only: the game's size at A's place", Bind(s, "Technology_A") == MovedA && Scales(s) == Plain, Show(s));
            Check("    to C, which has no entry: place and size the game's to the bit, and forgotten", Bind(s, "Technology_L") == Large && Bind(s, "Technology_C") == Unmoved && !TechCardArt.Remembers(s.Box), Show(s));
            for (int i = 0; i < 201; i++) Bind(s, i % 4 == 0 ? "Technology_T" : i % 4 == 1 ? "Technology_L" : i % 4 == 2 ? "Technology_S" : "Technology_C");   // i = 200 is T
            Check("    201 more binds through T, L, S, C: ends on T's place and size (nothing drifts), and C gives the game's back", Show(s) == Tilted && Bind(s, "Technology_C") == Unmoved, Show(s));

            // in the hierarchy the setters lay the box out themselves. P moves by exactly what the box grows (-50 against
            // 50), so its two anchors keep their value and the size setter alone has to put the box in its place.
            var liveScale = NewCard("Technology_A");
            F(tTransform, "sortingRange").SetValue(liveScale.Box, Activator.CreateInstance(tRange, 5L, 6L));
            Bind(liveScale, "Technology_C");
            Check("a box with a VALID sorting range, no layout call by the drill: the setters alone put L, S and T in place",
                  BindLive(liveScale, "Technology_L") == "150,-110 300x300" && BindLive(liveScale, "Technology_S") == "250,-10 100x100" && BindLive(liveScale, "Technology_T") == "187,-21 146x146", Place(liveScale.Box) + " | " + Log());
            Check("    back to the game's, then P, whose anchors keep the game's value: the size setter alone lays it out",
                  BindLive(liveScale, "Technology_C") == "200,-60 200x200" && BindLive(liveScale, "Technology_P") == "100,-160 300x300" && AnchorOffset(liveScale.Box, "rightAnchor") == -90f && AnchorOffset(liveScale.Box, "bottomAnchor") == -24f,
                  Place(liveScale.Box) + " | " + Log());
            Check("    and back", BindLive(liveScale, "Technology_C") == "200,-60 200x200" && log.Count == beforeScale, Place(liveScale.Box) + " | " + Log());

            // where the tooltips open follows the scaled box's right edge
            var tipScale = NewCard("Technology_U");
            Bind(tipScale);
            string smallTip = Tip(tipScale);
            Bind(tipScale, "Technology_V");
            Check("the tooltips: at the CARD for 50 percent at X = -41 (the small box ends 1 inside the card), at the box for 150 percent at X = -140 (it ends flush with the card)",
                  smallTip == "card" && Tip(tipScale) == "box", smallTip + " " + Tip(tipScale));

            // a failure in the size setter after it wrote, and one in the last anchor setter: size and anchors go back together
            var sizeFails = NewCard("Technology_A");
            Bind(sizeFails);
            sizeSetterThrowsOnce = true;
            string afterSize = Bind(sizeFails, "Technology_T");
            Check("a failure in the size setter AFTER it wrote (planted, once): the reused card keeps A's place and the game's size, and nothing is mirrored",
                  !sizeSetterThrowsOnce && afterSize == MovedA && Scales(sizeFails) == Plain, afterSize + " | " + Scales(sizeFails));
            Bind(sizeFails, "Technology_L");
            bottomAnchorThrowsOnce = true;
            string afterBottom = Bind(sizeFails, "Technology_S");
            Check("a failure in the bottom anchor's setter while going from L to S (planted, once): L's size and L's place, not S's size at L's place",
                  !bottomAnchorThrowsOnce && afterBottom == Large, afterBottom);
            Check("    the next binds: S, and C with the game's size", Bind(sizeFails, "Technology_S") == Small && Bind(sizeFails, "Technology_C") == Unmoved, Show(sizeFails));

            var odd = NewCard("Technology_L");
            F(tTransform, "widthHeight").SetValue(odd.Box, new UnityEngine.Vector2(120f, 80f));
            Check("a card whose own box is 120 x 80 (not the prefab's): 150 percent of ITS size, 30 and 20 more a side, and exactly 120 x 80 afterwards",
                  Bind(odd) == "box 250,40 180x120 anchors -120/-44" + Backdrop && Bind(odd, "Technology_C") == "box 280,60 120x80 anchors -90/-24" + Backdrop, Show(odd));
            Check("the tooltip follows the actual resized box: at X = -125 the 180-wide box ends 5 inside the card",
                  Bind(odd, "Technology_W") == "box 125,40 180x120 anchors 5/-44" + Backdrop && Tip(odd) == "card",
                  Show(odd) + " tip " + Tip(odd));

            var resized = NewCard("Technology_A");
            Bind(resized);
            var sizeProperty = AccessTools.Property(tTransform, "WidthHeight");
            sizeProperty.SetValue(resized.Box, new UnityEngine.Vector2(120f, 80f));
            const string MovedResized = "box 240,72 120x80 anchors -50/-36" + Backdrop;
            Check("an offset-only rebind preserves the game's new box size", Bind(resized) == MovedResized, Show(resized));
            Check("scaling an offset card uses its current game size, and a move-only rebind restores that size",
                  Bind(resized, "Technology_L") == "box 250,40 180x120 anchors -120/-44" + Backdrop
                  && Bind(resized, "Technology_A") == MovedResized, Show(resized));
            sizeProperty.SetValue(resized.Box, new UnityEngine.Vector2(200f, 200f));
            Check("after restoring the size, leaving offset-only mode preserves a later game resize",
                  Bind(resized, "Technology_C") == Unmoved, Show(resized));

            Bind(s, "Technology_L");
            Plugin.TechCardImageOffsets.Value = false;
            Check("TechCardImageOffsets = false, a scaled card bound again: the game's size and place, and forgotten", Bind(s) == Unmoved && !TechCardArt.Remembers(s.Box), Show(s));
            Plugin.TechCardImageOffsets.Value = true;
        }

        // ---- what binding a whole tech screen costs (215 cards: about the size of the ENC tree, 216 to 229 technologies in 2026) ----
        {
            var deck = new List<Card>();
            for (int i = 0; i < 215; i++) deck.Add(NewCard(i % 4 == 0 ? "Technology_A" : i % 4 == 1 ? "Technology_B" : i % 4 == 2 ? "Technology_D" : "Technology_C"));
            var args = new object[] { Activator.CreateInstance(tInfo) };
            foreach (var card in deck) CallBind(card, null);   // the first bind of each: it gets its name, its anchors are read and written
            var watch = System.Diagnostics.Stopwatch.StartNew();
            for (int round = 0; round < 20; round++) foreach (var card in deck) bindMethod.Invoke(card.Item, args);
            watch.Stop();
            double perScreen = watch.Elapsed.TotalMilliseconds / 20.0;
            Console.WriteLine("      measured: " + perScreen.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms to bind 215 cards, 162 of them listed (this drill's reflection call of Bind included)");
            Check("binding a whole tech screen of 215 cards, three in four of them listed, stays under 50 ms", perScreen < 50.0, perScreen.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " ms");
        }
        return Verdict();
    }
}
