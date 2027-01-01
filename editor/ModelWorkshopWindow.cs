// ModelWorkshopWindow.cs — SELECTIVE part surgery on a GLB, before it enters the Vehicle Lab.
//
// Born from the Great Galley (2026-09-06): after ruthless vertex cutting the ship carried floating junk islands
// that could not be marked Ignore in the Vehicle Lab, because they live INSIDE parts shared with hull geometry —
// one row, one role, junk welded to keel. The blunt fix existed (Model Tools ▸ Split disconnected GLB parts…,
// PR #19) but it explodes EVERY part — the Khalandion's rigging alone became ~1,500 objects, far past reviewable.
//
// The Workshop is the aimed version of the same lossless splitter: Probe lists every mesh-carrying node with its
// triangle count and how many disconnected islands it holds — AND shows the model in a turntable (the Vehicle
// Lab's proven preview, minus clips) where clicking a row highlights that part, because an island count without
// eyes is guesswork. Check exactly the parts that hide junk; Split writes a new GLB in which ONLY those become
// _Part_NNN children (GlbDisconnectedParts' method untouched: byte-identical vertex data, appended index
// accessors, triangle-total verification). The output then goes through the normal pipeline: Vehicle Lab probe →
// mark the junk Ignore → rig → Factory bake.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// TWO WINDOWS, ONE IMPLEMENTATION (2026-09-18, user: "the Model Workshop has too many responsibilities, which makes it
// cluttered — split it up into two screens, one for cutting and one for merging"): the SPLITTER (island split + plane cut)
// and the FUSER (⊕ groups → welded shells) share the file pickers, the probe, the filtered part list, the preview, the
// mirror finder and the keyboard sweep; each shows only its own column, keys and buttons. The one-step Generate (fuse
// AND split) went with the split — chain the outputs instead: the ⊕ letters travel through a cut, so either order works.
public abstract class ModelWorkshopWindow : EditorWindow
{
    protected abstract bool Fusing { get; }   // the Fuser: ⊕ letters, weld, Fuse — else the Splitter: Split checkboxes, plane cut, Split

    [Serializable]
    class Row
    {
        public int nodeIndex;    // the STABLE identity Split filters on (names can be null or duplicated)
        public string node;      // display name - unique among the rows (see UniqueBytes)
        public string fileName;  // the name the FILE gives the node, which a sidecar written before the unique renaming carries (review of PR #85, P1)
        public string mesh;
        public int tris;
        public int islands;      // 1 = nothing to split (row disabled)
        public string blocked;   // non-null = the analyzer's reason this part cannot be split
        public bool triangleFree; // confirmed points/lines-only geometry, distinct from an unknown triangle count
        public int loose;        // point/line primitives BESIDE the part's triangles (GlbDisconnectedParts.LooseBesideTriangles): not drawn, left behind by a split, cut or fuse
        public bool split;       // the checkbox (Split)
        public bool tear;        // TEAR (2026-09-25): Split, plus a cut wherever the other side of the ship has the welded object as a separate island; T key or the row popup
        public bool delete;      // MARKED FOR DELETION (2026-09-18): the part loses its mesh in the output — Delete key or the row popup, in both windows; exclusive with split and fuse
        public string fuse = ""; // FUSE GROUP letter A..Z (2026-09-15; A..H until 09-16): rows sharing a letter fuse into one shell each; "" = none
        public int verts;        // for the list filters (2026-09-16): vertex count and the world bbox (min/max null = unmeasured, never hidden)
        public float[] min, max;
    }
    static GUIStyle wrappedButton;
    static GUIStyle WrappedButton => wrappedButton ?? (wrappedButton = new GUIStyle(GUI.skin.button) { wordWrap = true });   // built lazily: GUI.skin exists only inside OnGUI
    static readonly string[] FuseLabels = new[] { "–" }.Concat(Enumerable.Range(0, 26).Select(i => "⊕" + (char)('A' + i))).Concat(new[] { "✕ Delete" }).ToArray();   // the Fuser's row popup: no group, A–Z (was A–H; user 2026-09-16: a ship has more than eight boats), or marked for deletion; keys A–Z set it, – / 0 / Backspace clear
    const int DeleteEntry = 27;   // FuseLabels index of "✕ Delete"
    static readonly string[] SplitLabels = { "–", "Split", "Tear", "Delete" }, WholeLabels = { "–", "Tear", "Delete" };   // the Splitter's row popup (a whole part cannot be split, but it can be torn)

    [SerializeField] string srcFile = "";
    // the .fbx door (FbxConvert / FbxDoor, 2026-11-28): the .fbx the source copy was converted from, its texture rows (what
    // the copy holds per material, the user's picks), and whether the picks changed since the copy was written
    [SerializeField] string fbxSource = "";
    [SerializeField] List<FbxTextureRow> fbxRows = new List<FbxTextureRow>();
    [SerializeField] bool fbxRowsOutOfDate;
    [SerializeField] bool fbxRowsExpanded;
    // ONE TRUTH FOR THE PICKS (2026-11-28, user: a hull test pick made in the Model Cutter came back after the Model Fuser
    // re-converted without it - each window kept its own rows, and a Re-convert in one wrote that window's picks over the
    // other's): the copy's stamp when this window last wrote or read it; a copy rewritten since (by the other window, or
    // by hand) reloads the picks from its sidecar before they are shown. A change to the picks can leave the GLB identical.
    [SerializeField] string fbxCopyStamp = "";
    [SerializeField] string fbxPicksStamp = "";
    string fbxSyncNote = "";
    [SerializeField] string fbxRowsRebuiltFor = "";   // the .fbx whose part rows this window read once (serialized: a recompile does not repeat it)
    [SerializeField] string outGlb = "";
    [SerializeField] bool outGlbAuto = true;   // output path is auto-derived from srcFile and TRACKS it until the user edits the field to something else (external review of PR #22)
    [SerializeField] string probedFile = "";   // the file `rows` (and the checks/preview/output path) were built from — serialized so a domain reload doesn't read surviving rows as stale (review finding 8)
    [SerializeField] string probedStamp = "";  // …and WHICH file was there: its length and write time, so a file rewritten in place under the window is not read as the file the rows describe (WorkshopRules.RowsStillDescribe)
    [SerializeField] List<Row> rows = new List<Row>();
    [SerializeField] int triangleFreeCleanupVersion;   // 1: line cleanup applied; 2: mixed-primitive rows re-probed
    [SerializeField] bool hideWhole = false;   // filter: hide "1 island — already whole" rows (nothing to split there)
    // LIST FILTERS (2026-09-16, the Vehicle Lab's sliders brought over — user: "make these selection tools also available in
    // the Model Workshop"): the same bands, over the node bbox the analyzer reads from the accessors. Height is glTF +Y, the
    // side axis is the model's shorter horizontal extent (as the fuse's belly axis). The flat-surface filter came over on
    // 2026-09-18 and is measured on the preview meshes; the visibility filter stays Lab-only, needing the Blender probe's
    // escape rays, which the Workshop does not run.
    [SerializeField] int minVerts = 1;
    [SerializeField] float minPartSize = 0f;
    // The UPPER size bound (2026-09-19, user: "a hide parts over size filter so I can find all the small items, so I
    // can delete them"): the mirror of the slider above, so the two bracket a size band. Its natural use is alone —
    // drag it down and only the clutter is left in the list, ready for the Delete key or the row popup.
    [SerializeField] float maxPartSize = 1e9f;
    [SerializeField] float minHeight = -1e9f, maxHeight = 1e9f, minWidth = -1e9f, maxWidth = 1e9f;   // clamped into the model's span each frame: a fresh model hides nothing
    [SerializeField] int showOnly = 0;
    [SerializeField] float minFlatPct = 0f;   // 0 = off — hide parts whose LEVEL-surface share (% of area within 30° of horizontal) is below this: the Lab's deck finder, brought over 2026-09-18 ("group D is still missing part of the deck")
    Dictionary<int, float> flatShare; GameObject flatShareFor;   // per-NODE level-surface share over the preview meshes (the preview is one object per node since 2026-09-19 — no name aliasing needed)
    [SerializeField] string showOnlyLetter = "";   // "Show only" can also be ONE fuse group (user 2026-09-16): the popup lists every letter in use after the fixed kinds
    [Serializable] class GroupLabel { public string letter, name; }
    [SerializeField] List<GroupLabel> groupLabels = new List<GroupLabel>();   // GROUP NAMES (2026-09-25): letter -> the user's name for the group; saved in the groupings sidecar, shown in the combo, on the fused shell
    string GroupName(string letter) => groupLabels.FirstOrDefault(g => g.letter == letter)?.name ?? "";
    void SetGroupName(string letter, string name)
    {
        groupLabels.RemoveAll(g => g.letter == letter);
        if (!string.IsNullOrWhiteSpace(name)) groupLabels.Add(new GroupLabel { letter = letter, name = name.Trim() });
    }
    static readonly string[] ShowOnlyOptions = { "Normal (all parts)", "Checked for Split", "In a fuse group", "Not marked", "More than one island", "Already whole", "Skipped by the analyzer", "Marked for deletion", "Hide deleted parts" };
    // DISTANCE MERGE (2026-09-06, the 602-island rope): topology alone shreds segmented geometry into hundreds
    // of 3-vert parts millimetres apart. Islands within this % of a part's own diagonal count as ONE part, so
    // only genuinely distant geometry — the floating junk — separates. 0 = pure topology.
    [SerializeField] float mergePct = 1f;
    // Every list filter back to "hide nothing". Called when a file is probed INTO the window (2026-09-19, user: "ensure
    // that the first time a model is probed it minimizes the filter allowing you to see all parts") — the sliders keep
    // their values across files and are only clamped into the new model's span, so four sliders left at the ends of a
    // metre-scale ship arrived at the ends of a centimetre-scale one and hid all 113 parts ("why don't I see any
    // parts?"). A re-Probe or a slider move on the SAME file keeps the settings; the "Show all" button is the manual way.
    void ResetFilters()
    {
        minVerts = 1; minPartSize = 0f; maxPartSize = 1e9f; minFlatPct = 0f;
        minHeight = -1e9f; maxHeight = 1e9f; minWidth = -1e9f; maxWidth = 1e9f;
        showOnly = 0; showOnlyLetter = ""; hideWhole = false; isolateSelected = false;
    }
    // FUSE (2026-09-15): the checked parts become ONE welded shell with consistent winding — the fix for a hull
    // authored as separate plates (the Teutonic: see-through, a hole in its side, gaps under any reduction).
    // Seam vertices closer than this (in thousandths of each ⊕ GROUP's own length — GlbDisconnectedParts takes the
    // longest extent of the parts it is fusing) become one vertex. DEFAULT 0 = exactly
    // coincident positions only: measured on the Teutonic, its plates already touch exactly (the majority rule found
    // the 1,613-face hole at 0), while 0.5‰ collapsed 1,564 rivet-sized triangles and broke the hull island apart.
    [SerializeField] float weldPermille = 0f;
    // how many fuse groups are planned at once (0 = GlbDisconnectedParts.DefaultFuseGroupWorkers); loaded when the window is enabled
    const string GroupsAtOncePref = "HAF.ModelFuser.GroupsAtOnce";
    int groupsAtOnce;
    // CHECK MIRRORED PARTS (2026-09-19, the Confederate frigate; user: "make it an option"). Off by default: every file
    // fuses exactly as before. On, the fuse compares each mirrored part with the plain parts it is welded to and, when
    // they clearly agree the file stores mirrored parts already facing outward, undoes the glTF reversal that would turn
    // them inward (see GlbDisconnectedParts, step 3b). The fuse report and a warning say when it would help.
    [SerializeField] bool checkMirrored = false;
    // FIX CORNERS LIT FROM BEHIND (2026-12-25, the Heavy Xebec's sails; GlbDisconnectedParts.FuseRun.Output.cs, "a corner's normal follows its
    // own face"). A box and off by default on the user's word: always on, it moved the fused vertex count of 52 Workshop goldens.
    [SerializeField] bool cornerNormals = false;
    // TURN DOUBLE WALLS STORED INSIDE OUT (2026-12-31, the battleship Rodina's secondary turrets; GlbDisconnectedParts.FuseRun.Direction.cs,
    // ShowsOnlyItsBacks). A box and off by default for the reason cornerNormals is one: always on, it moved 13 Workshop goldens.
    [SerializeField] bool turnDoubleWalls = false;
    // FIX Z-FIGHTING PER GROUP (2026-12-05, the Sultanhisar's railing: the window-wide box lifted 2,455 faces of the
    // rail group by up to 0.15 - more than a rail is thick - and tore flags at every rail/post junction; user: "apply
    // the Z fighting more targeted on a selection group rather than globally"). Opted in by letter like the unseen faces.
    [SerializeField] List<string> zfightGroups = new List<string>();   // the fuse groups opted in to the "Fix z-fighting" pass (GlbDisconnectedParts.Layers.cs), by letter
    List<string> ZfightGroupsInUse() => zfightGroups.Where(l => rows.Any(r => r.fuse == l)).Distinct().OrderBy(l => l).ToList();
    const string ZfightTooltip =
        "Some models carry two surfaces in one place looking the same way: a painted band lying on the hull, a plate on a deck. " +
        "The renderer must pick one per pixel, and you see streaks and ragged edges that change with the camera, in the previews and in game. " +
        "Ticked for a group, the fuse finds, within that group, a sheet lying within a hair of another (0.06 % of the model's longest side) and lifts the one " +
        "on top until it stands that far clear: the one that plainly lies in front already, or - on each other - the one more of whose own surface lies " +
        "on the other (a band on a hull; a hull stored as loose triangles can come out on top of its band instead). Conflicting heights and circular " +
        "layer orders are reported and skipped. The faces that lie on the other " +
        "sheet are moved by their vertices, so their neighbours change shape, and a plate with hard edges leaves its walls behind. Surfaces of two " +
        "DIFFERENT groups are not looked at, a sheet lying on itself is left, and so are faces looking opposite ways (a wall and its other side) " +
        "and surfaces that cross at more than 5 degrees. At weld 0 only. Look at the result in the preview before you bake.\n\n" +
        "Leave it OFF for groups of thin parts - railings, wires, rigging, ladders: parts thinner than that hair are lifted apart and their joins " +
        "torn into flags (the Sultanhisar's railing). Groups not ticked fuse exactly as before; a ticked group's fuse report has a line starting " +
        "'z-fighting:' - what was lifted, what is left, or that nothing was found.";
    [SerializeField] List<string> unseenGroups = new List<string>();   // the fuse groups opted in to the unseen-faces pass (GlbDisconnectedParts.Unseen.cs), by letter
    List<string> UnseenGroupsInUse() => unseenGroups.Where(l => rows.Any(r => r.fuse == l)).Distinct().OrderBy(l => l).ToList();
    // the unseen-faces tick's text (the group's tick and the summary in the fuse options)
    const string UnseenTooltip =
        "After the fuse, the faces of this group's shell hidden on both sides in the sampled camera views are left out - what lies inside " +
        "the ship - gun bodies under the deck, the inner skin of the hull. Every other part still hides what is behind it and keeps all " +
        "its faces. The cameras are the game's: its camera tilts from 28 degrees below the horizon (fully zoomed in) to 80, so the pass " +
        "looks from straight above and down to the Lowest camera (larger faces from more directions). A face whose back shows stays, so the " +
        "Lab's inside-out fix, Flip, TwoSided and double-sided output do not turn a removed face into a hole, and two rings of faces around " +
        "everything that shows stay too (rays miss what a slit or a lip shows). The Factory bakes to a triangle budget, so what goes here is " +
        "detail the visible ship gets back. A Lab reduce percentage counts from the smaller part afterwards: lower it if it now eats faces " +
        "that show (the Saleg's Revenge deck at 65 %).\n\nThe Vehicle Lab's saved roles for this output are read (every recipe that loads " +
        "it, as its model or its second model, and the role lists that recipe's Generate wrote; a part with no record takes a marked role " +
        "of its parent name, else the Lab's guess from its name): a part the Lab ignores hides nothing; a part that moves (wheels, turrets, " +
        "guns, sails, flags, oars, rudders...), is placed, or is Flip or TwoSided hides nothing and loses nothing. Change a part to one of " +
        "those afterwards, or turn the model, and the Lab asks you to fuse again. A gun nothing moves (no turret, recoil, deploy raise or " +
        "gun elevation in the pack) stands still. Saleg's Revenge, the guns group alone: about 1.4 million faces.";
    [SerializeField] float unseenLowestCamera = (float)GlbDisconnectedParts.UnseenLowestCamera;   // its lowest camera, degrees above the horizon (user 2026-11-27: "make it configurable")
    bool analyzePending;   // slider moved: recount on the first Layout pass after the drag releases
    [SerializeField] Vector2 scroll;
    readonly List<Rect> rowRects = new List<Rect>();   // per shown row, measured at Repaint: the ↑/↓ keys keep the highlight in view by these, not by an assumed row height
    [NonSerialized] int shownSignature;                // the shown list's identity (which rows, in which order) at the last Repaint: a change reveals the highlighted row
    float listViewHeight = 330f;
    [SerializeField] Vector2 windowScroll;   // the WHOLE window: header + list (≤330) + preview (600) + Split/Fuse controls overflow a short window, and the Fuse row was cut off with no way to reach it (user 2026-09-16)
    string status = "Pick a GLB and press Probe parts.";

    // ---- turntable preview state (the Vehicle Lab's proven camera, minus clips/waterline) ----
    GameObject inst; PreviewRenderUtility pru;
    readonly Dictionary<int, Renderer> previewByNode = new Dictionary<int, Renderer>();   // node index -> its preview renderer (the identity rows and preview share)
    readonly List<Mesh> previewAssets = new List<Mesh>();                                  // built meshes, destroyed with the preview (runtime Unity objects never GC)
    readonly Dictionary<Color, Material> previewMats = new Dictionary<Color, Material>();
    // the preview's LOOK (2026-11-28, user on the Schnellboot: "the preview looks like this while it promised to look like
    // this" - a white flag whose texture was in the copy): the file's own materials through ModelPreview.MaterialFor, as
    // the Model Reader and the Vehicle Lab show them - base-colour textures, the sRGB conversion of the factors, alpha
    // modes, metallic and roughness. Its materials and decoded textures die with the preview.
    readonly List<UnityEngine.Object> previewLookAssets = new List<UnityEngine.Object>();
    // UN-MIRROR (2026-09-19, user: "could you make it a checkbox allowing me to unmirror it?"): glTF is right-handed
    // and Unity left-handed, so handing the file's coordinates over unchanged shows the model as a MIRROR — screen-left
    // is the file's starboard. Ticking this negates X and flips every triangle to compensate, which is measured to keep
    // the surface solid (drill_unity_facing.py on the Romanic split: 1.0 % of struck cells render back-facing either
    // way; negating WITHOUT the flip would invert the whole ship). Off by default so the view does not move under
    // anyone mid-session. Nothing else changes: the sliders, the mirror finder and every output read file coordinates.
    [SerializeField] bool unmirror = false;
    [SerializeField] bool isolateSelected = false;
    [SerializeField] Vector2 orbit = new Vector2(30f, -20f);
    [SerializeField] float zoom = 1.5f;
    Vector2 previewPan;
    Bounds bounds; bool boundsValid; float fullRadius;
    string selectedRow = "";   // the highlighted part's NAME (labels only — the preview is matched by node index)
    int selectedIdx = -1;      // the selected ROW's identity (node index — names can be duplicated)
    Material highlightMat;
    List<Renderer> highlightedRenderers; List<Material[]> highlightedOriginals;

    // ---- plane-cut state (2026-09-13, the Bremen deck: hull and deck are ONE welded island — nothing for the
    // island splitter to do). The cut preview is built from the SOURCE GLB's own bytes (ExtractPart — the same
    // world-space data the turntable is built from since 2026-09-19), so the two-color partition on screen is
    // exactly the triangle partition the cut writes — no axis-convention mapping to get wrong. ----
    [SerializeField] int cutAxis = 1;      // source-file world axis: 0=X 1=Y (up in standard glTF) 2=Z; 3 = along the part (its long axis, flat plane only)
    [SerializeField] float cutLeanA = 0f, cutLeanB = 0f;   // flat plane: the plane's normal tipped from the axis, in degrees (WorkshopRules.LeanNormal)
    double[] cutLongAxis;                  // the cut part's long axis (GlbDisconnectedParts.LongAxis), null when it has no area
    [SerializeField] float cutPct = 50f;
    [SerializeField] int cutRule = 0;      // 0 = flat plane; 1 = horizontal surfaces (facing) — deck vs bow plating
    [SerializeField] float cutTiltDeg = 45f;   // facing rule: a face counts as horizontal when tilted less than this from level
    GlbDisconnectedParts.PartGeometry cutGeo;
    Mesh cutMesh; GameObject cutGO;
    Material cutMatA, cutMatB;
    int cutTrisA, cutTrisB;
    bool cutNormalsDone;
    bool CutModeActive => cutGO != null;

    void OnEnable()
    {
        groupsAtOnce = EditorPrefs.GetInt(GroupsAtOncePref, 0);   // Unity forbids EditorPrefs reads in ScriptableObject field initializers
        // (< 2, 2026-12-19: rows a window held across the update that reads lines beside triangles still said "skipped"
        // for such a part, with nothing to make them current - the file had not changed - review of PR #394)
        if (rows.Count > 0 && triangleFreeCleanupVersion < 2) analyzePending = true;
        // a script reload brings null strings back as "" and null arrays as empty ones (WorkshopRules.RestoredReason)
        foreach (Row r in rows)
        {
            r.blocked = WorkshopRules.RestoredReason(r.blocked);
            r.fileName = WorkshopRules.RestoredFileName(r.fileName, r.node);
            r.min = WorkshopRules.RestoredBox(r.min); r.max = WorkshopRules.RestoredBox(r.max);
            if (r.min == null || r.max == null) r.min = r.max = null;
        }
    }
    void OnDisable() => DestroyPreview();

    // P1 OF THE REVIEW OF PR #97: the stamp check in Analyze() decides what a re-Probe shows, and an operation
    // started WITHOUT one never reached it — Fuse, Split and Cut work from the rows in the window, whose node indices
    // are indices into the file that was probed. So the window watches the file instead: when what is at the path
    // stops being what was probed, the rows go, here, before any button can be pressed on them. Twice a second at
    // most, and it reads a directory entry, not the GLB.
    double lastStampCheck;
    void DropRowsIfTheFileChanged()
    {
        if (Event.current != null && Event.current.type != EventType.Layout) return;   // IMGUI counts controls: the rows may only change on the Layout pass, or the repaint that follows draws a different list
        if (rows.Count == 0 || string.IsNullOrEmpty(probedFile) || !SamePath(probedFile, srcFile)) return;   // another source is the Probe button's business
        if (EditorApplication.timeSinceStartup - lastStampCheck < 0.5) return;
        lastStampCheck = EditorApplication.timeSinceStartup;
        if (WorkshopRules.RowsStillDescribe(probedFile, probedStamp, srcFile, StampOf(srcFile))) return;
        rows.Clear(); groupLabels.Clear(); selectedIdx = -1; selectedRow = ""; DestroyPreview();
        status = "This file has been rewritten since it was probed — by the Splitter, or from outside — so the rows were dropped: their node indices named parts of the file that used to be here. Probe it again, and the marks saved beside the new one will be read.";
        Repaint();
    }

    // …and the same question at each entry point that writes from the rows, for the moment between two of those
    // checks: a refusal naming what to do, rather than a wrong output.
    bool RowsDescribeTheFile(string verb)
    {
        if (MergeTypingPending)
        {
            status = verb + " refused: the Merge closer than box holds a value you typed but did not apply (" + mergeTyped + "). Press Enter in the box to apply it (the counts recount), or Esc to discard it, then " + verb + " again.";
            return false;
        }
        // keyed on what was PROBED, not on the rows: they are not the only state built from that file - the plane
        // cut holds a part's geometry and node index of its own, and a probe that threw leaves the rows empty with
        // that geometry alive. Nothing probed at all is the only case with nothing to misapply.
        if (string.IsNullOrEmpty(probedFile)) return true;
        if (WorkshopRules.RowsStillDescribe(probedFile, probedStamp, srcFile, StampOf(srcFile))) return true;
        status = verb + " refused: the rows in the window name parts of another file, or of this path before it was rewritten. Press Probe first — the marks saved beside the file will be read.";
        return false;
    }

    // THE WINDOW, TOP TO BOTTOM (split into named sections 2027-01-01). The methods below stand in the order the
    // window shows them, each with what it asks or sets off beside it. Tests/ModelWorkshopWindow.outline.txt lists all that is
    // drawn; Tests/ModelFactoryGuiTests.cs says how to change a window that has such a list.
    void OnGUI()
    {
        DropRowsIfTheFileChanged();
        windowScroll = EditorGUILayout.BeginScrollView(windowScroll, GUIStyle.none, GUI.skin.verticalScrollbar);   // vertical only: a bar appears when the window is shorter than its content, and no long line can push the window wide; the preview keeps its scroll-wheel zoom (it Use()s the event first)
        DrawTitle();
        DrawSourceRow();
        DrawConversionRows();
        DrawOutputRow();
        DrawMergeDistanceRow();
        RecountOrDropTheRows();
        DrawProbeButton();
        if (rows.Count > 0) DrawParts();
        if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.None);
        EditorGUILayout.EndScrollView();
    }

    // What the window is for, in the words of the one that is open.
    void DrawTitle()
    {
        if (Fusing)
        {
            EditorGUILayout.LabelField("Model Fuser — weld the parts of each ⊕ group into ONE shell with consistent winding", EditorStyles.boldLabel);
            // two short lines, not one long one: a single long label sets the window's minimum width (user 2026-09-16)
            EditorGUILayout.LabelField("For a hull authored as separate plates (see-through, holes, gaps under reduction): mark the plates with one letter, Fuse, then feed the output to the Vehicle Lab.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Triangles are kept as they are, except hidden twins (a face lying exactly on a visible one, wound the other way), which are left out; the source parts keep their transforms and children and lose only their mesh. To cut as well, open the output in the Model Cutter: each shell keeps its ⊕ letter there.", EditorStyles.wordWrappedMiniLabel);
        }
        else
        {
            EditorGUILayout.LabelField("Model Cutter — cut away the parts you do not need; split a part into its disconnected islands, or plane-cut a connected one", EditorStyles.boldLabel);
            // two short lines, not one long one: a single long label sets the window's minimum width (user 2026-09-16)
            EditorGUILayout.LabelField("For a part whose junk islands share a mesh with real geometry: split ONLY that part, then mark the junk Ignore in the Vehicle Lab.", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.LabelField("Lossless — vertex data, materials, skins and animations are preserved; only the checked parts gain _Part_NNN children. A CONNECTED part (1 island) can instead be plane-cut in two. To fuse as well, open the output in the Model Fuser.", EditorStyles.wordWrappedMiniLabel);
        }
    }

    // The model to work on. A .max or .fbx picked here is converted to a .glb beside it first.
    void DrawSourceRow()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            srcFile = EditorGUILayout.TextField(new GUIContent("Source GLB", "The model to operate on. Never overwritten. A 3ds Max file (.max) is converted to name_max.glb beside it first, an .fbx to name_fbx.glb (with its textures: pick them in the rows that appear)."), srcFile);
            if (GUILayout.Button("…", GUILayout.Width(28)))
            {
                string p = EditorUtility.OpenFilePanel("Choose the source GLB (or a 3ds Max or FBX file)", string.IsNullOrEmpty(srcFile) ? "D:/3DModels" : Path.GetDirectoryName(srcFile), "glb,max,fbx");
                // an .fbx is converted after this pass (its dialogs must not run inside it); the field changes when it is done
                if (FbxConvert.IsFbx(p)) { string fbx = p; FbxDoor.ConvertLater(fbx, null, (glb, converted, same) => TookFbx(fbx, glb, converted, same)); p = null; }
                p = MaxImport.Picked(p);   // a .max is converted to a .glb beside it; null = not converted (the user was told)
                if (!string.IsNullOrEmpty(p)) { srcFile = p.Replace('\\', '/'); outGlbAuto = true; rows.Clear(); groupLabels.Clear(); DestroyPreview(); }
                MaxImport.ExitGuiAfterDialogs();
            }
        }
    }

    // Under a typed .max or .fbx path its Convert button; under a converted .fbx where it came from and its texture rows.
    void DrawConversionRows()
    {
        // a typed .max path: a Convert button under the field
        if (MaxModel.IsMax(srcFile)) MaxImport.TypedPathGui(srcFile, glb => { srcFile = glb; outGlbAuto = true; rows.Clear(); groupLabels.Clear(); DestroyPreview(); Repaint(); });
        // a typed .fbx path: a Convert button under the field; a converted .fbx: its texture rows
        if (FbxConvert.IsFbx(srcFile)) { string fbx = srcFile.Trim(); FbxDoor.TypedPathGui(srcFile, (glb, converted, same) => TookFbx(fbx, glb, converted, same)); }
        else if (fbxSource.Length > 0 && fbxRows.Count > 0 && SamePath(srcFile, FbxConvert.DefaultGlbPath(fbxSource)))
        {
            // the copy keeps one name whatever it holds (user 2026-11-28: "I'm confused, did it reselect the old glb?"): say
            // where it came from and when it was last written
            string written = "";
            try { written = File.GetLastWriteTime(srcFile).ToString("HH:mm"); } catch (Exception) { }
            EditorGUILayout.LabelField("Converted from " + Path.GetFileName(fbxSource) + (written.Length > 0 ? ", last written " + written : ""), EditorStyles.miniLabel);
            SyncFbxPicks();
            if (fbxSyncNote.Length > 0) EditorGUILayout.HelpBox(fbxSyncNote, MessageType.Info);
            // rows built before part rows existed (a window open across the 2026-11-28 update: no part section ever showed)
            // gain their part rows ONCE by READING the .fbx - nothing is converted or written, no dialog, no lost marks, and
            // the picks this window holds (written or waiting) stay as they are (review of PR #328: a conversion here could ask
            // to overwrite, drop marks, and came back after every recompile)
            if (fbxRowsRebuiltFor != fbxSource && !fbxRows.Any(r => r.Part.Length > 0) && File.Exists(fbxSource))
            {
                fbxRowsRebuiltFor = fbxSource;
                string fbx = fbxSource, sidecar = FbxConvert.SidecarPath(srcFile);
                EditorApplication.delayCall += () =>
                {
                    try
                    {
                        EditorUtility.DisplayProgressBar("FBX file", "Reading the parts of " + Path.GetFileName(fbx) + " ...", 0.5f);
                        var withParts = FbxConvert.RowsWithParts(fbx, sidecar, fbxRows);
                        if (withParts != null && SamePath(fbxSource, fbx)) { fbxRows = withParts; Repaint(); }
                    }
                    catch (Exception e) { Debug.LogWarning("[HAF] the part rows of " + fbx + " could not be read: " + e.Message); }
                    finally { EditorUtility.ClearProgressBar(); }
                };
            }
            if (FbxDoor.RowsGui(fbxSource, fbxRows, fbxRowsOutOfDate, ref fbxRowsExpanded, out bool reconvert, selectedRow ?? "")) fbxRowsOutOfDate = true;
            if (reconvert) { string fbx = fbxSource; FbxDoor.ConvertLater(fbx, fbxRows, (glb, converted, same) => TookFbx(fbx, glb, converted, same)); }
        }
    }

    void DrawOutputRow()
    {
        // AUTO-DERIVED OUTPUT that TRACKS the source (external review of PR #22, 2026-09-07): the old
        // fill-when-empty derived exactly once — typing a source path derived from the FIRST keystroke's
        // fragment and then stuck (the reset in RecountOrDropTheRows fires only while rows exist), so Split could write the
        // completed source's output to a "sh_split.glb" stub, over whatever lived there. While the user
        // hasn't overridden the field it now re-derives every pass; an edit that differs takes ownership.
        // the suffix follows the operation — _split, or _cut while the cut panel is open — and chains: cutting ship_cut.glb
        // proposes ship_cut2.glb (user 2026-09-16: two cuts in a row needed two names typed by hand)
        string autoOut = string.IsNullOrEmpty(srcFile) ? ""
            : Path.Combine(Path.GetDirectoryName(srcFile), WorkshopRules.NextOutputName(Path.GetFileNameWithoutExtension(srcFile), Fusing ? "_fused" : CutModeActive ? "_cut" : "_split") + ".glb").Replace('\\', '/');
        if (outGlbAuto && !string.IsNullOrEmpty(autoOut)) outGlb = autoOut;
        using (new EditorGUILayout.HorizontalScope())
        {
            string typedOut = EditorGUILayout.TextField(new GUIContent("Output GLB", (Fusing ? "Where the fused copy is written" : "Where the split copy is written") + " — feed THIS file to the Vehicle Lab afterwards. Auto-follows the source file until you edit it."), outGlb);
            if (typedOut != outGlb) { outGlb = typedOut; outGlbAuto = SamePath(typedOut, autoOut); }
            using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(srcFile)))
                if (GUILayout.Button("…", GUILayout.Width(28)))
                {
                    string p = EditorUtility.SaveFilePanel("Write split GLB", Path.GetDirectoryName(srcFile), Path.GetFileNameWithoutExtension(srcFile) + (Fusing ? "_fused" : "_split"), "glb");
                    if (!string.IsNullOrEmpty(p)) { outGlb = p.Replace('\\', '/'); outGlbAuto = SamePath(outGlb, autoOut); }
                }
        }
    }

    void DrawMergeDistanceRow()
    {
        // DECIMALS (user 2026-11-26: 1 % merged too much, 0 % shredded too much, and the step between was out of
        // reach): the slider runs on a SQUARE-ROOT scale, so 0–1 % fills about a third of the track instead of a
        // tenth, and snaps to 0.01 %; the box beside it takes any value typed, with a dot or a comma (a Dutch
        // keyboard's numpad gives a comma), applied on Enter or when the box loses focus. Both apply only when
        // the user actually changed them, so a typed 0.125 is never re-rounded by the slider on the next pass.
        if (MergePctField(new GUIContent("Merge closer than (%)",
            "Islands whose VERTICES come nearer than this (percent of each part's own size) count as ONE part — so a " +
            "segmented rope stays one rope instead of shredding into hundreds of 3-vert fragments, while genuinely " +
            "distant junk still separates. Measured between vertices (a long edge passing near a vertex is not seen), " +
            "accurate to about one grid cell. 0 = pure topology. Decimals work (0.3, or 0,3): type in the box and press " +
            "Enter, or drag the slider (finer at the low end). The counts recount when you let go (no Blender re-run).")))
            analyzePending = rows.Count > 0;
    }

    // What a changed setting or source does to the rows, on the Layout pass: nothing is drawn here.
    void RecountOrDropTheRows()
    {
        // DEFERRED recount (review find 2026-09-06): running Analyze mid-OnGUI replaced `rows` between IMGUI's
        // Layout and event passes (control-count mismatch exceptions), and doing it per drag-tick re-parsed the
        // whole GLB on every mouse move (seconds per tick on a real ship). Recount once, on the first Layout
        // pass AFTER the drag ends.
        if (analyzePending && Event.current.type == EventType.Layout && GUIUtility.hotControl == 0)
        {
            analyzePending = false;
            if (triangleFreeCleanupVersion < 2) Probe();
            else Analyze();
        }
        // SOURCE-SWITCH HYGIENE (review finding 8, 2026-09-07): only the Browse button cleared the probe state —
        // TYPING or pasting a different path kept the previous file's rows, checked node indices, preview and
        // output path live: Split then ran the NEW file with the OLD file's node indices (splitting whatever
        // those happen to be there) and wrote over the OLD file's _split.glb. Deferred to the Layout pass like
        // the recount above (clearing `rows` mid-pass is the control-count exception this window documents).
        if (rows.Count > 0 && Event.current.type == EventType.Layout && GUIUtility.hotControl == 0 && !SamePath(srcFile, probedFile))
        {
            rows.Clear(); groupLabels.Clear(); outGlbAuto = true; selectedIdx = -1; selectedRow = ""; DestroyPreview();
            status = "Source file changed — press Probe parts to analyze the new file.";
        }
    }

    void DrawProbeButton()
    {
        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(srcFile) || !File.Exists(srcFile)))
            if (GUILayout.Button(new GUIContent("Probe parts", "List every mesh-carrying node with triangle and island counts (instant, pure C#), and build the turntable preview (headless Blender export) so a clicked row lights up in yellow."), GUILayout.Height(24)))
                Probe();
    }

    // The probed parts: marks, filters, the list with its keys, the preview, and the button that writes the output.
    void DrawParts()
    {
        DrawMarkTinyPartsButton();
        int splittable = rows.Count(r => r.islands > 1 && r.blocked == null);
        int chosen = rows.Count(r => r.split || r.tear);   // a Tear mark is a mark: it is saved, and it keeps the Save button live
        int deleted = rows.Count(r => r.delete);
        EditorGUILayout.LabelField(Fusing
            ? $"Parts ({rows.Count} node(s)) — click a row to highlight it below; give the parts of one shell the same ⊕ letter:"
            : $"Parts ({rows.Count} node(s), {splittable} with more than one island) — click a row to highlight it below; check the parts to split:", EditorStyles.boldLabel);
        if (!Fusing) DrawSplitMarksRow(chosen, deleted);
        // the sliders auto-fit the model's span, padded a hair past the outermost part (the Lab's finding 2026-08-01: an exact
        // clamp rounds slightly inside and hides the edge part at rest)
        var boxed = rows.Where(r => r.min != null).ToList();
        int sideAxis = 2;
        if (boxed.Count > 0)
        {
            float ex = boxed.Max(r => r.max[0]) - boxed.Min(r => r.min[0]), ez = boxed.Max(r => r.max[2]) - boxed.Min(r => r.min[2]);
            sideAxis = ex >= ez ? 2 : 0;   // the LONGER horizontal extent is the length; the side axis is the other one
        }
        DrawSizeFilters(boxed);
        if (boxed.Count > 0) DrawPlaceFilters(boxed, sideAxis);
        DrawFlatFilter();
        DrawViewMode();
        if (Fusing && !string.IsNullOrEmpty(showOnlyLetter)) DrawGroupSettings();
        var shown = rows.Where(r => PassesFilters(r, sideAxis)).ToList();
        int hiddenRows = rows.Count - shown.Count;
        if (hiddenRows > 0) EditorGUILayout.LabelField($"  {shown.Count} shown, {hiddenRows} hidden by the filters (marks on hidden rows are kept; {(Fusing ? "Fuse" : "Split")} acts on ALL marked rows)", EditorStyles.miniLabel);
        // KEYBOARD MARKING (2026-09-15, the Vehicle Lab's idiom): ↑/↓ move the highlight, A–Z put the highlighted row in
        // a fuse group, 0/Backspace clear it, Space toggles its Split checkbox — marking dozens of hull plates by mouse
        // was the complaint. The Workshop has no role hotkeys, so the letters are free here.
        EditorGUILayout.LabelField(Fusing
            ? "  Keys:  ↑/↓ = previous/next part   ·   A–Z = fuse group of the highlighted part (⊕ column)   ·   Delete = mark for deletion   ·   – / 0 / Backspace = no mark"
            : "  Keys:  ↑/↓ = previous/next part   ·   Insert = mark for split   ·   T = mark for tear   ·   Delete = mark for deletion   ·   Space = toggle split   ·   – / 0 / Backspace = no mark", EditorStyles.wordWrappedMiniLabel);
        HandleMarkKeys(shown, sideAxis);
        DrawPartList(shown, sideAxis);
        var selRowObj = rows.FirstOrDefault(r => r.nodeIndex == selectedIdx);
        if (selRowObj != null && selRowObj.min != null && !CutModeActive) DrawFindMirrorButton(selRowObj, shown, sideAxis);
        if (!Fusing && selRowObj != null && selRowObj.blocked == null) DrawPlaneCut(selRowObj);
        DrawPreview();
        if (!Fusing) DrawSplitButton(chosen, deleted);
        if (Fusing) DrawFuseSection(deleted);
    }

    void DrawMarkTinyPartsButton()
    {
        if (GUILayout.Button(new GUIContent("Mark 0–2 triangle parts for deletion",
            "Fresh probes mark these automatically. Apply to the current list too; existing groups and Split/Tear marks are kept. Clear a row's Delete mark to keep it. The source GLB is unchanged.")))
        {
            if (RowsDescribeTheFile("Mark tiny parts"))
                status = $"Marked {MarkTinyPartsForDeletion()} additional part(s) with 0–2 triangles for deletion. Clear any Delete mark to keep that part.";
        }
    }

    // The Cutter's buttons over the whole list, and its marks file.
    void DrawSplitMarksRow(int chosen, int deleted)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Check all splittable", GUILayout.Width(140))) foreach (var r in rows) { r.split = r.islands > 1 && r.blocked == null; if (r.split) r.tear = false; }   // a Split check replaces a Tear mark (review of PR #85, P2)
            if (GUILayout.Button("Uncheck all", GUILayout.Width(100))) foreach (var r in rows) { r.split = false; r.tear = false; }
            hideWhole = EditorGUILayout.ToggleLeft(new GUIContent("Hide already-whole parts",
                "Hide the rows with a single island — there is nothing to split in them, they only pad the list."), hideWhole, GUILayout.Width(180));
            if (GUILayout.Button(new GUIContent("Show all", "Reset the size, position, group and island filters and return to Normal (all parts). Deletion marks are kept and visible."), GUILayout.Width(70)))
                ResetFilters();
            bool marksOnDisk = File.Exists(MarksSidecarPath(srcFile) ?? "");
            using (new EditorGUI.DisabledScope(chosen == 0 && deleted == 0 && !marksOnDisk))   // with no marks AND a file on disk, saving means "clear it"
                if (GUILayout.Button(new GUIContent("Save marks", $"Writes the Split checks and deletion marks to {Path.GetFileName(srcFile)}.marks.txt next to the source (a Split writes it too); the first Probe of the file reads it back."), GUILayout.Width(90)))
                {
                    if (RowsDescribeTheFile("Save marks"))
                    {
                        WriteMarksSidecar(srcFile);
                        status = chosen == 0 && deleted == 0 ? $"Marks cleared: {MarksSidecarPath(srcFile)} removed" : $"Marks saved: {MarksSidecarPath(srcFile)}";
                    }
                }
            using (new EditorGUI.DisabledScope(!marksOnDisk))
                if (GUILayout.Button(new GUIContent("Load marks", "Reads the Split checks and deletion marks back from the sidecar next to the source, by part name and node index."), GUILayout.Width(90)))
                {
                    int n = ApplyMarksSidecar(rows, out int refused);
                    status = $"Marks loaded: {n} part(s) marked from {MarksSidecarPath(srcFile)}" + (refused > 0 ? $" — {refused} line(s) fit no single part (see the console)" : "");
                }
            // A 300-island rope part is a legitimate but LOUD choice — say what a check costs before Split.
            EditorGUILayout.LabelField(chosen > 0 ? $"{chosen} checked → +{rows.Where(r => r.split).Sum(r => r.islands) - chosen} new part(s) in the output" : " ", EditorStyles.miniLabel);
        }
    }

    static float Centre(Row r, int axis) => 0.5f * (r.min[axis] + r.max[axis]);

    void DrawSizeFilters(List<Row> boxed)
    {
        minVerts = EditorGUILayout.IntSlider(new GUIContent("Hide parts under (verts)", "Rows with fewer vertices than this are hidden from the list (they are still in the file and still fuse/split if marked)."), minVerts, 1, 2000);
        float biggestPart = boxed.Count > 0 ? boxed.Max(r => Mathf.Max(r.max[0] - r.min[0], r.max[1] - r.min[1], r.max[2] - r.min[2])) : 1f;
        minPartSize = EditorGUILayout.Slider(new GUIContent("Hide parts under (size)", "Rows whose largest bbox dimension is below this are hidden. Drop the verts slider and raise this to find LARGE parts with few vertices."), minPartSize, 0f, biggestPart);
        // LOGARITHMIC, unlike its neighbour (measured 2026-09-19): part sizes span four decades on a split model
        // (the Romanic's 1,796 parts run 0.017 to 173), so a linear slider spends 99 % of its travel doing nothing
        // and crosses "keeps 219 parts" to "keeps 1,361" inside one pixel. Even travel per decade instead, with the
        // number box for an exact threshold. The lower slider is left linear: it is dragged UP to find big parts,
        // where the range is not compressed.
        float smallestPart = boxed.Count > 0 ? boxed.Min(r => Mathf.Max(r.max[0] - r.min[0], r.max[1] - r.min[1], r.max[2] - r.min[2])) : 0f;
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(new GUIContent("Hide parts over (size)",
                "Rows whose largest bbox dimension is above this are hidden — drag it down and only the small clutter is left, ready for the Delete key. " +
                "The travel is logarithmic because part sizes span decades; the box takes an exact figure. Pair it with the slider above to keep one size band."));
            // a hair ABOVE the biggest part, so at rest the threshold cannot round just inside it and hide the
            // largest row (the Lab's 2026-08-01 finding, which is why the height sliders carry a pad too)
            float lo = Mathf.Max(1e-4f, smallestPart), hi = Mathf.Max(lo * 1.0001f, biggestPart * 1.001f);
            float cur = Mathf.Clamp(maxPartSize, lo, hi);
            float t = (Mathf.Log(cur) - Mathf.Log(lo)) / (Mathf.Log(hi) - Mathf.Log(lo));
            t = GUILayout.HorizontalSlider(t, 0f, 1f);
            maxPartSize = Mathf.Exp(Mathf.Lerp(Mathf.Log(lo), Mathf.Log(hi), t));
            maxPartSize = Mathf.Clamp(EditorGUILayout.FloatField(maxPartSize, GUILayout.Width(64)), 0f, hi);
        }
    }

    void DrawPlaceFilters(List<Row> boxed, int sideAxis)
    {
        float yLo = boxed.Min(r => Centre(r, 1)), yHi = boxed.Max(r => Centre(r, 1)), yPad = Mathf.Max(0.02f, (yHi - yLo) * 0.02f);
        minHeight = EditorGUILayout.Slider(new GUIContent("Hide parts below (height)", "Parts whose bbox centre is below this height are hidden. Slide up past the hull to isolate deck-level parts."), Mathf.Clamp(minHeight, yLo - yPad, yHi + yPad), yLo - yPad, yHi + yPad);
        maxHeight = EditorGUILayout.Slider(new GUIContent("Hide parts above (height)", "Parts whose bbox centre is above this height are hidden. Slide down to strip the superstructure."), Mathf.Clamp(maxHeight, yLo - yPad, yHi + yPad), yLo - yPad, yHi + yPad);
        float wLo = boxed.Min(r => Centre(r, sideAxis)), wHi = boxed.Max(r => Centre(r, sideAxis)), wPad = Mathf.Max(0.02f, (wHi - wLo) * 0.02f);
        minWidth = EditorGUILayout.Slider(new GUIContent("Hide parts left of (side)", "Parts whose bbox centre is on the far side of this across the beam are hidden — bracket with the next slider to keep one side (the starboard hull plates, say)."), Mathf.Clamp(minWidth, wLo - wPad, wHi + wPad), wLo - wPad, wHi + wPad);
        maxWidth = EditorGUILayout.Slider(new GUIContent("Hide parts right of (side)", "Parts whose bbox centre is beyond this across the beam are hidden."), Mathf.Clamp(maxWidth, wLo - wPad, wHi + wPad), wLo - wPad, wHi + wPad);
    }

    void DrawFlatFilter()
    {
        // THE DECK FINDER (2026-09-18, user: "group D in the Vehicle Lab still seems to be missing part of the deck"): the
        // Lab's flat-surface filter, measured on the preview meshes the Workshop builds from the GLB. Without a preview every
        // part passes — a filter never hides what it cannot measure.
        minFlatPct = EditorGUILayout.Slider(new GUIContent("Only flat parts (≥ % level)",
            "The deck finder: hide parts whose surface area is less than this % LEVEL (within 30° of horizontal, measured on the " +
            "preview meshes). Slide up to ~60 and the walking decks, platforms and hatch tops remain while masts, hull plating " +
            "and rigging vanish; combine with the height sliders to pick one deck level. 0 = off. Needs the preview (Probe parts " +
            "builds it); parts the preview can't measure stay visible."), minFlatPct, 0f, 100f);
    }

    void DrawViewMode()
    {
        var lettersInUse = rows.Where(r => !string.IsNullOrEmpty(r.fuse)).Select(r => r.fuse).Distinct().OrderBy(l => l).ToList();
        // each window lists its own kinds (the Splitter: checked / islands; the Fuser: groups / islands, then every letter in use)
        int[] kinds = Fusing ? new[] { 0, WorkshopRules.HideDeletedView, 2, 7, 3, 4, 5, 6 } : new[] { 0, WorkshopRules.HideDeletedView, 1, 7, 4, 5, 6 };
        if (Array.IndexOf(kinds, showOnly) < 0) showOnly = 0;
        var showOptions = kinds.Select(k => Fusing && k == 7 ? "Deleted Parts" : ShowOnlyOptions[k]).Concat(Fusing ? lettersInUse.Select(l => $"Group ⊕{l}{(GroupName(l).Length > 0 ? " — " + GroupName(l) : "")}  ({rows.Count(r => r.fuse == l)} part(s))") : Enumerable.Empty<string>()).ToArray();
        int showIdx = Fusing && !string.IsNullOrEmpty(showOnlyLetter) && lettersInUse.Contains(showOnlyLetter) ? kinds.Length + lettersInUse.IndexOf(showOnlyLetter) : Array.IndexOf(kinds, showOnly);
        int picked = EditorGUILayout.Popup(new GUIContent("View mode", Fusing ? "Normal shows deletion marks; 'Hide deleted parts' hides them from the list and preview. Other modes filter the list to one kind of row or ONE fuse group. Marks on hidden rows are kept."
                                                                              : "Normal shows deletion marks; 'Hide deleted parts' hides them from the list and preview. Other modes filter the list to one kind of row. Checks on hidden rows are kept."), showIdx, showOptions);
        if (picked >= kinds.Length) { showOnly = 0; showOnlyLetter = lettersInUse[picked - kinds.Length]; }
        else { showOnly = kinds[picked]; showOnlyLetter = ""; }
    }

    void DrawGroupSettings()
    {
        // THE GROUP'S NAME (2026-09-25, user: "when you have selected a group, it should be possible to name the group in
        // an additional field, which also gets visible in the combo list"): shown while "Show only" is one group; saved
        // with the groupings (Save groups, and every Fuse), shown in the combo, and it names the fused shell
        string was = GroupName(showOnlyLetter);
        string now = EditorGUILayout.TextField(new GUIContent($"Group ⊕{showOnlyLetter} name", "A name for this group: shown in the view-mode list, saved with the groupings, and the fused shell is named after it (Fused_" + showOnlyLetter + "_<name>). Leave empty for the first part's name."), was);
        if (now != was) SetGroupName(showOnlyLetter, now);
        // the group's opt-in to the unseen-faces pass (2026-11-27, user: "when filtered on group, there should be a check box for opt in")
        bool optedIn = unseenGroups.Contains(showOnlyLetter);
        bool optIn = EditorGUILayout.ToggleLeft(new GUIContent($"Leave out faces no camera can see (⊕{showOnlyLetter})", UnseenTooltip), optedIn);
        if (optIn != optedIn) { if (optIn) unseenGroups.Add(showOnlyLetter); else unseenGroups.RemoveAll(l => l == showOnlyLetter); }
        // ...and to the z-fighting pass (2026-12-05: per group, so a railing group is left alone while the hull's is lifted)
        bool liftWas = zfightGroups.Contains(showOnlyLetter);
        bool liftNow = EditorGUILayout.ToggleLeft(new GUIContent($"Fix z-fighting (⊕{showOnlyLetter}): lift surfaces lying on each other", ZfightTooltip), liftWas);
        if (liftNow != liftWas) { if (liftNow) zfightGroups.Add(showOnlyLetter); else zfightGroups.RemoveAll(l => l == showOnlyLetter); }
    }

    // Whether the list shows this row, by every filter above it.
    bool PassesFilters(Row r, int sideAxis)
    {
        if (PartHiddenByView(r)) return false;
        if (!Fusing && hideWhole && r.islands <= 1 && r.blocked == null) return false;   // the Splitter's toggle; the Fuser has no use for island counts
        if (Fusing && !string.IsNullOrEmpty(showOnlyLetter) && r.fuse != showOnlyLetter) return false;
        switch (showOnly)
        {
            case 1: if (!r.split && !r.tear) return false; break;
            case 2: if (string.IsNullOrEmpty(r.fuse)) return false; break;
            case 3: if (!string.IsNullOrEmpty(r.fuse) || r.delete) return false; break;
            case 4: if (r.islands <= 1 || r.blocked != null) return false; break;
            case 5: if (r.islands != 1 || r.blocked != null) return false; break;
            case 6: if (r.blocked == null) return false; break;
            case 7: if (!r.delete) return false; break;
        }
        if (r.verts > 0 && r.verts < minVerts) return false;
        if (!FlatOk(r)) return false;
        if (r.min == null) return true;   // unmeasured: a filter never hides what it cannot measure
        float span = Mathf.Max(r.max[0] - r.min[0], r.max[1] - r.min[1], r.max[2] - r.min[2]);
        if (span < minPartSize || span > maxPartSize) return false;
        float h = Centre(r, 1), w = Centre(r, sideAxis);
        return h >= minHeight && h <= maxHeight && w >= minWidth && w <= maxWidth;
    }

    // AUTO-ADVANCE (user 2026-09-18): a mark that takes the highlighted row OUT of the filtered list ("Show only:
    // Group Z", then the letter changes) left the highlight on a row no longer drawn, and the next ↓ started over at
    // the FIRST row. The Lab's sweep idiom instead: the highlight moves to the row after it (before it at the end).
    // The list keeps its place — the next row slides up into the vacated slot, so no scroll is needed.
    void AdvanceIfHidden(List<Row> shown, int at, int sideAxis)
    {
        if (at < 0 || at >= shown.Count || PassesFilters(shown[at], sideAxis)) return;
        int next = WorkshopRules.NextHighlight(at, shown.Count);
        ExitCutMode(); selectedIdx = next >= 0 ? shown[next].nodeIndex : -1; SelectRow(next >= 0 ? shown[next] : null);
    }

    // The keys of the help line above the list, for the highlighted row.
    void HandleMarkKeys(List<Row> shown, int sideAxis)
    {
        var ev = Event.current;
        if (ev.type == EventType.KeyDown && shown.Count > 0 && !EditorGUIUtility.editingTextField)
        {
            int idx = shown.FindIndex(x => x.nodeIndex == selectedIdx);
            if (ev.keyCode == KeyCode.UpArrow || ev.keyCode == KeyCode.DownArrow)
            {
                idx = ev.keyCode == KeyCode.DownArrow ? Mathf.Min(idx + 1, shown.Count - 1) : Mathf.Max(idx - 1, 0);
                ExitCutMode(); selectedIdx = shown[idx].nodeIndex; SelectRow(shown[idx]);
                RevealRow(idx);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            else if (Fusing && idx >= 0 && shown[idx].blocked == null && ev.keyCode >= KeyCode.A && ev.keyCode <= KeyCode.Z)
            {
                AssignFuseGroup(shown[idx], ((char)('A' + (ev.keyCode - KeyCode.A))).ToString()); shown[idx].delete = false;
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            // MARKS BY KEY (2026-09-18, user: "an easy way to mark a unit for removal with the Del key … Insert should mark it for
            // split-up … Delete should also be active in the Fuser"): Delete toggles the deletion mark in both windows and
            // clears the other marks (a deleted part is neither split nor fused); Insert marks for split in the Splitter
            else if (idx >= 0 && ev.keyCode == KeyCode.Delete)
            {
                Row d = shown[idx]; d.delete = !d.delete; if (d.delete) { d.split = false; d.tear = false; AssignFuseGroup(d, ""); }
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            else if (!Fusing && idx >= 0 && ev.keyCode == KeyCode.Insert && shown[idx].blocked == null && shown[idx].islands > 1)
            {
                shown[idx].split = true; shown[idx].tear = false; shown[idx].delete = false;
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            else if (!Fusing && idx >= 0 && ev.keyCode == KeyCode.T && shown[idx].blocked == null)   // TEAR (2026-09-25): the T key, any part
            {
                shown[idx].tear = true; shown[idx].split = false; shown[idx].delete = false;
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            else if (idx >= 0 && (ev.keyCode == KeyCode.Alpha0 || ev.keyCode == KeyCode.Keypad0 || ev.keyCode == KeyCode.Minus || ev.keyCode == KeyCode.KeypadMinus || ev.keyCode == KeyCode.Backspace))   // '-' too: it is what the popup shows for "no mark" (user 2026-09-16)
            {
                if (Fusing) AssignFuseGroup(shown[idx], ""); else shown[idx].split = false;
                shown[idx].tear = false;   // "no mark" means no Tear mark either (review of PR #85, second round)
                shown[idx].delete = false;
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
            else if (!Fusing && idx >= 0 && ev.keyCode == KeyCode.Space && shown[idx].blocked == null && shown[idx].islands > 1)
            {
                shown[idx].split = !shown[idx].split; if (shown[idx].split) { shown[idx].delete = false; shown[idx].tear = false; }
                AdvanceIfHidden(shown, idx, sideAxis);
                GUIUtility.keyboardControl = 0;
                ev.Use(); Repaint();
            }
        }
    }

    void DrawPartList(List<Row> shown, int sideAxis)
    {
        int advanceFrom = -1;   // a popup/checkbox change on the highlighted row inside the list loop: advanced after the loop
        listViewHeight = Mathf.Min(330, 22 * shown.Count + 8);
        if (Event.current.type == EventType.Repaint) rowRects.Clear();
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(listViewHeight));   // cap 220 -> 330 (2026-09-08 user request: +50% — a real ship's part list is dozens of rows)
        for (int ri = 0; ri < shown.Count; ri++)
            using (new EditorGUILayout.HorizontalScope())
                DrawPartRow(shown, ri, ref advanceFrom);
        EditorGUILayout.EndScrollView();
        // THE HIGHLIGHT STAYS IN VIEW WHEN THE LIST CHANGES (2026-09-25, user: a part selected under a filter should
        // remain selected AND in the window when the filter is dropped): the highlight did survive, but the scroll
        // offset was the old list's and the row landed anywhere. The shown list's identity is hashed at every Repaint,
        // after the rows' rects are measured; when it differs from the last one and the highlighted row is shown, the
        // list scrolls to it exactly as the ↑/↓ keys do. A mark that hides the highlighted row advances it to the
        // neighbour in the same slot (AdvanceIfHidden), which is already in view: a no-op here.
        if (Event.current.type == EventType.Repaint)
        {
            int sig = 17; foreach (Row r in shown) sig = unchecked(sig * 31 + r.nodeIndex);
            if (sig != shownSignature)
            {
                shownSignature = sig;
                int selShown = shown.FindIndex(x => x.nodeIndex == selectedIdx);
                if (selShown >= 0) { RevealRow(selShown); Repaint(); }
            }
        }
        if (advanceFrom >= 0) AdvanceIfHidden(shown, advanceFrom, sideAxis);
    }

    // One part: its mark, and its name, which is a button. `advanceFrom` is set when a mark changed on the highlighted row.
    void DrawPartRow(List<Row> shown, int ri, ref int advanceFrom)
    {
        Row r = shown[ri]; bool splitBefore = r.split, tearBefore = r.tear, deleteBefore = r.delete; string fuseBefore = r.fuse;
        if (!Fusing)
        {
            // the Splitter's mark: nothing, Split (a part with more than one island), or Delete — a popup, as the user asked
            // for the same reach by mouse as by key (2026-09-18); the analyzer's skipped parts can still be deleted
            bool canSplit = r.islands > 1 && r.blocked == null;
            string[] labels = canSplit ? SplitLabels : WholeLabels;
            int tearEntry = labels.Length - 2;   // "Tear" sits just before "Delete" in both label sets
            int si = r.delete ? labels.Length - 1 : r.tear && r.blocked == null ? tearEntry : r.split && canSplit ? 1 : 0;
            int sj = EditorGUILayout.Popup(si, labels, GUILayout.Width(64));
            if (sj != si) { r.delete = sj == labels.Length - 1; r.tear = r.blocked == null && sj == tearEntry; r.split = canSplit && sj == 1; }
        }
        // FUSE GROUP (2026-09-15): an independent per-row mark — rows sharing a letter fuse into one welded shell each; or Delete
        else
            using (new EditorGUI.DisabledScope(r.blocked != null))
            {
                int fi = r.delete ? DeleteEntry : string.IsNullOrEmpty(r.fuse) ? 0 : Mathf.Clamp(r.fuse[0] - 'A' + 1, 0, DeleteEntry - 1);
                int fj = EditorGUILayout.Popup(fi, FuseLabels, GUILayout.Width(62));
                if (fj != fi)
                {
                    r.delete = fj == DeleteEntry;
                    AssignFuseGroup(r, fj <= 0 || fj == DeleteEntry ? "" : ((char)('A' + fj - 1)).ToString());
                }
            }
        if (r.nodeIndex == selectedIdx && (r.split != splitBefore || r.tear != tearBefore || r.fuse != fuseBefore || r.delete != deleteBefore)) advanceFrom = ri;   // the mouse path of the A–Z / Space keys
        bool isSel = selectedIdx == r.nodeIndex;
        string label = r.blocked != null ? $"{(isSel ? "◉ " : "")}{r.node}   — skipped: {r.blocked}{(r.delete ? "   ✕ deleted in the output" : "")}"
                     : Fusing ? $"{(isSel ? "◉ " : "")}{r.node}   ({r.tris:N0} tris, {r.islands:N0} island{(r.islands == 1 ? "" : "s")}{SizeOf(r)}{LooseOf(r)}){(r.delete ? "   ✕ deleted in the output" : "")}"
                     : $"{(isSel ? "◉ " : "")}{r.node}   ({r.tris:N0} tris, {(r.islands == 1 ? "1 island — already whole" : r.islands.ToString("N0") + " islands")}{SizeOf(r)}{LooseOf(r)}){(r.delete ? "   ✕ deleted in the output" : "")}";
        // the row label is a BUTTON, exactly like the Vehicle Lab: click = highlight + frame in the preview
        if (GUILayout.Button(label, isSel ? EditorStyles.whiteLabel : (r.blocked == null && (Fusing || r.islands > 1) ? EditorStyles.label : EditorStyles.miniLabel)))   // the Splitter dims what it cannot split
        { ExitCutMode(); selectedIdx = isSel ? -1 : r.nodeIndex; SelectRow(isSel ? null : r); }
        if (Event.current.type == EventType.Repaint) rowRects.Add(GUILayoutUtility.GetLastRect());   // the row's real rect in scroll-content space (see the ↑/↓ handler)
    }

    void DrawFindMirrorButton(Row selRowObj, List<Row> shown, int sideAxis)
    {
        // FIND THE MIRROR (2026-09-18, user: "I want to find the mirror item of Object_6"): the part whose box is the
        // highlighted part's box reflected across the centreline (WorkshopRules.FindMirror) — highlighted and scrolled
        // into view; a letter key then marks it. Hidden by the filters? It is still highlighted in the preview.
        if (GUILayout.Button(new GUIContent($"Find the mirror of '{selRowObj.node}'  (the part on the other side of the centreline with the same box)",
                "Looks for the part whose world bounding box is this part's box reflected across the model's centreline (every bound within 3 % of the part's size; " +
                "triangle counts may differ — the two sides are often remodelled). The twin is highlighted and scrolled into view: press its letter to mark it."), GUILayout.Height(22)))
        {
            var mins = rows.Select(r => r.min).ToList(); var maxs = rows.Select(r => r.max).ToList(); var tri = rows.Select(r => r.tris).ToList();
            float centre = WorkshopRules.MirrorCentre(mins, maxs, sideAxis);
            int m = WorkshopRules.FindMirror(mins, maxs, tri, rows.IndexOf(selRowObj), sideAxis, centre, out bool selfSym);
            if (m < 0)
                status = selfSym ? $"'{selRowObj.node}' is symmetric about the centreline (side {centre:0.00}) — it is its own mirror."
                                 : $"No mirror of '{selRowObj.node}' found: no part's box is its reflection across the centreline (side {centre:0.00}).";
            else
            {
                Row mr = rows[m]; string from = selRowObj.node;
                ExitCutMode(); selectedIdx = mr.nodeIndex; SelectRow(mr);
                int si = shown.FindIndex(x => x.nodeIndex == mr.nodeIndex);
                if (si >= 0) RevealRow(si);
                status = $"Mirror of '{from}': '{mr.node}' ({mr.tris:N0} tris{(string.IsNullOrEmpty(mr.fuse) ? "" : $", group {mr.fuse}")}) — highlighted" +
                         (si < 0 ? "; its row is hidden by the filters (widen them to see it)." : Fusing ? "; press a letter to mark it." : mr.islands > 1 && mr.blocked == null ? "; press Space to check it." : ".");
                GUIUtility.keyboardControl = 0; Repaint();
            }
        }
    }

    // ---- plane cut: for the selected part, connected or not — the escape hatch when island
    // splitting has nothing to grab (hull welded to deck). Whole triangles, nothing sliced. ----
    void DrawPlaneCut(Row selRowObj)
    {
        if (!CutModeActive)
        {
            if (GUILayout.Button(new GUIContent($"Plane cut '{selRowObj.node}'…  (split a connected part in two along a flat cut)",
                    "For geometry the island split can't separate — a hull welded to its deck. Pick an axis and slide the plane; " +
                    "whole triangles go to one side or the other by centroid (nothing is sliced, vertex data stays byte-identical), " +
                    "and the two sides become _CutA/_CutB children in the output GLB."), GUILayout.Height(22)))
                EnterCutMode(selRowObj);
        }
        else
        {
            EditorGUILayout.LabelField($"Cut '{cutGeo.NodeName}' — yellow side becomes _CutA, grey side _CutB:", EditorStyles.miniBoldLabel);
            int newRule = EditorGUILayout.Popup(new GUIContent("Cut rule",
                "Flat plane: everything at or above the plane goes to _CutA — a straight geometric slice. " +
                "Horizontal surfaces: a triangle goes to _CutA when its FACE lies flatter than the tilt limit — the deck " +
                "separates from the bow plating by orientation, where no flat plane can trace the boundary."),
                cutRule, new[] { "Flat plane", "Horizontal surfaces (deck vs sides)" });
            int selectedAxis = newRule == 1 && cutAxis == 3 ? 1 : cutAxis;   // the facing rule judges against a world up axis
            int newAxis = EditorGUILayout.Popup(new GUIContent(newRule == 0 ? "Cut axis" : "Up axis",
                "World axis in the SOURCE file's own frame. On a standard glTF ship Y is up: for the plane rule that means a " +
                "horizontal cut (deck off hull), X/Z are vertical cuts (bow section, side); for the facing rule it defines " +
                "which way 'level' faces. 'Along the part' cuts straight across the part's own long axis — an angled " +
                "shaft, mast or gun barrel. Watch the preview — the colors are the actual partition."),
                selectedAxis, newRule == 0 && cutLongAxis != null
                    ? new[] { "X", "Y  (up, in most GLBs)", "Z", "Along the part  (across its long axis)" }
                    : new[] { "X", "Y  (up, in most GLBs)", "Z" });
            float newLeanA = cutLeanA, newLeanB = cutLeanB;
            if (newRule == 0)
            {
                WorkshopRules.LeanNormal(CutBaseDir(newAxis), 0, 0, out string leanA, out string leanB);
                const string leanTip = "Tips the plane away from square to the axis, so it can lie at any angle. 0 and 0 = square to the axis. Live: watch the colours.";
                using (new EditorGUILayout.HorizontalScope())
                {
                    newLeanA = EditorGUILayout.Slider(new GUIContent($"Lean {leanA} (°)", leanTip), cutLeanA, -90f, 90f);
                    if (GUILayout.Button(new GUIContent("0", "Back to square"), GUILayout.Width(22))) newLeanA = 0f;
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    newLeanB = EditorGUILayout.Slider(new GUIContent($"Lean {leanB} (°)", leanTip), cutLeanB, -90f, 90f);
                    if (GUILayout.Button(new GUIContent("0", "Back to square"), GUILayout.Width(22))) newLeanB = 0f;
                }
            }
            float newTilt = cutTiltDeg;
            if (newRule == 1)
                newTilt = EditorGUILayout.Slider(new GUIContent("Max tilt (°)",
                    "How far from level a face may lean and still count as horizontal (deck camber, sheer). Undersides count " +
                    "too — a deck's ceiling is as horizontal as its planking. 45 is a good start; lower = stricter deck. " +
                    "At 0 only mathematically perfect level faces pass — float noise can drop even those, so prefer 1-2 as the practical minimum."),
                    cutTiltDeg, 0f, 85f);
            float newPct = EditorGUILayout.Slider(new GUIContent(newRule == 0 ? "Position (%)" : "Only above (%)",
                newRule == 0 ? "Where the plane sits along its normal. Angled cuts use the lowest and highest triangle centroids. Yellow shows what _CutA gets."
                             : "Height floor: horizontal faces BELOW this stay in _CutB — keeps the equally-horizontal hull BOTTOM out of the deck piece. 0 = judge the whole part by facing alone."),
                cutPct, 0f, 100f);
            if (newRule != cutRule || newAxis != cutAxis || !Mathf.Approximately(newPct, cutPct) || !Mathf.Approximately(newTilt, cutTiltDeg)
                || newLeanA != cutLeanA || newLeanB != cutLeanB)
            { cutRule = newRule; cutAxis = newAxis; cutPct = newPct; cutTiltDeg = newTilt; cutLeanA = newLeanA; cutLeanB = newLeanB; UpdateCutPartition(); }
            EditorGUILayout.LabelField($"   _CutA (yellow): {cutTrisA:N0} tris  ·  _CutB (grey): {cutTrisB:N0} tris — the boundary follows the existing triangulation", EditorStyles.miniLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(cutTrisA == 0 || cutTrisB == 0 || string.IsNullOrEmpty(outGlb)))
                    if (GUILayout.Button(new GUIContent($"Cut  →  {(string.IsNullOrEmpty(outGlb) ? "(set the Output GLB)" : Path.GetFileName(outGlb))}",
                            "Writes the output GLB with this ONE part split into _CutA/_CutB children. The source file is never touched. " +
                            "To cut again (the bow off the deck piece, say), point Source GLB at the output and re-Probe."), GUILayout.Height(24)))
                        DoPlaneCut();
                if (GUILayout.Button("Close", GUILayout.Width(60), GUILayout.Height(24))) ExitCutMode();
            }
        }
    }

    void DrawPreview()
    {
        if (inst != null || CutModeActive)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(CutModeActive
                    ? "Cut preview   (drag = orbit · middle/right-drag = pan · scroll = zoom — yellow = _CutA, grey = _CutB)"
                    : "Preview   (drag = orbit · middle/right-drag = pan · scroll = zoom · click a part row to highlight)", EditorStyles.miniBoldLabel);
                bool wantUnmirror = EditorGUILayout.ToggleLeft(new GUIContent("Un-mirror",
                    "glTF and Unity disagree on handedness, so the preview shows the model MIRRORED — screen-left is the file's starboard. " +
                    "Tick this to see it the right way round (the geometry is flipped back so nothing turns see-through). The part list, the " +
                    "sliders, Find the mirror and every output always work in the file's own coordinates and are unaffected either way."),
                    unmirror, GUILayout.Width(90));
                if (wantUnmirror != unmirror) { unmirror = wantUnmirror; FlipPreviewX(); }
                using (new EditorGUI.DisabledScope(CutModeActive))
                {
                    bool wantIsolate = EditorGUILayout.ToggleLeft(new GUIContent("Selected part only",
                        "Temporarily hide other parts so you can inspect the selected part, including both sides of its surfaces. " +
                        "The source can contain coincident front/back material parts that otherwise cover one another. " +
                        "This changes only the preview; part numbers, marks and the output are unchanged."),
                        isolateSelected, GUILayout.Width(140));
                    if (wantIsolate != isolateSelected)
                    {
                        isolateSelected = wantIsolate;
                        bool hadBounds = boundsValid;
                        UpdatePreviewVisibility();
                        if (highlightedRenderers != null && highlightedRenderers.Count > 0) boundsValid = hadBounds;
                    }
                }
            }
            var rect = GUILayoutUtility.GetRect(200f, 4000f, 600f, 600f, GUILayout.ExpandWidth(true));
            HandlePreviewInput(rect);
            if (Event.current.type == EventType.Repaint) RenderPreview(rect);
        }
        else if (rows.Count > 0)
            EditorGUILayout.LabelField($"  (no preview — the preview could not be built from the file; the list and {(Fusing ? "Fuse" : "Split")} still work)", EditorStyles.miniLabel);
    }

    void DrawSplitButton(int chosen, int deleted)
    {
        using (new EditorGUI.DisabledScope((chosen == 0 && deleted == 0) || string.IsNullOrEmpty(outGlb)))
            if (GUILayout.Button(new GUIContent($"Split {chosen} checked part(s){(deleted > 0 ? $" and delete {deleted} marked" : "")}  →  {(string.IsNullOrEmpty(outGlb) ? "(set the Output GLB)" : Path.GetFileName(outGlb))}",
                    "Writes the output GLB with ONLY the checked parts exploded into _Part_NNN children, and every part marked for deletion stripped of its mesh (its transform and children stay). The source file is never touched."), GUILayout.Height(28)))
                SplitChecked();
    }

    // ---- FUSE (2026-09-15): the opposite of Split — every fuse GROUP (rows sharing a ⊕ letter) becomes ONE welded
    // shell with consistent winding, at the source, so the Lab, the Factory and the bake all see a whole hull. ----
    void DrawFuseSection(int deleted)
    {
        EditorGUILayout.Space(4);
        int fusedRows = rows.Count(r => !string.IsNullOrEmpty(r.fuse));
        var fuseGroups = rows.Where(r => !string.IsNullOrEmpty(r.fuse)).Select(r => r.fuse).Distinct().OrderBy(g => g).ToList();
        DrawWeldSlider();
        DrawFuseOptions();
        DrawFaceOptions();
        DrawGroupingsRow(fusedRows, fuseGroups, deleted);
        DrawFuseButton(fusedRows, fuseGroups, deleted);
    }

    void DrawWeldSlider()
    {
        weldPermille = EditorGUILayout.Slider(new GUIContent("Fuse — weld seams closer than (‰ of each group's length)",
            "When fusing, vertices of a ⊕ group closer than this (in thousandths of THAT GROUP's longest extent — a group of small parts " +
            "spread along the whole ship welds as widely as the hull does; for parts the Cutter's Split cut from one mesh it is that " +
            "whole mesh's extent, since the children share its vertices) become ONE vertex — " +
            "so plates that merely touch turn into one connected surface (a UV seam or a hard edge keeps its own vertex; connectivity is by " +
            "position regardless). START AT 0 = only exactly coincident positions merge — the Teutonic's plates already touch exactly, and " +
            "that alone found and fixed its hole. Raise it only for sources whose plates leave gaps, knowing that every triangle smaller " +
            "than the distance collapses (kept, zero-area, no longer connecting anything): at 0.5‰ the Teutonic lost 1,564 rivet-sized " +
            "faces AND its hull island broke apart. After a fuse the status names the groups a non-zero weld flattened faces in " +
            "(the result line's \"collapsed\" count is smaller: it counts a face whose three corners became one, and a face is gone when two do)."), weldPermille, 0f, 5f);
        // NOT 0, IN PLAIN SIGHT (2026-11-24, RSS Centurion). The dial sits under the preview, keeps its value from one
        // ship to the next, and stood at 2.288‰ after 23 fuses at 0: chains, davits and a whole group of deck parts came
        // out flattened ("Group U gets all messed up", "group K is missing"), and nothing on screen said the dial had moved.
        if (weldPermille > 0f)
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox($"The weld is at {WorkshopRules.WeldText(weldPermille)}‰, not 0. Every ⊕ group welds within that share of its own length, " +
                    "and parts whose vertices lie closer together than that distance (chains, davits, rails, small deck fittings) are flattened to nothing. 0 joins plates that touch, which is what every hull so far needed.", MessageType.Warning);
                if (GUILayout.Button(new GUIContent("Set to 0", "Back to the default: only coincident positions weld."), GUILayout.Width(70), GUILayout.Height(38))) { weldPermille = 0f; GUI.FocusControl(null); }
            }
    }

    void DrawFuseOptions()
    {
        // GROUPS AT ONCE (2026-10-27, user: "8 sounds right for an 8-core CPU, make this configurable"). 0 = the default,
        // half the logical processors; kept in EditorPrefs, so it survives the window and the session.
        int autoGroups = GlbDisconnectedParts.DefaultFuseGroupWorkers;
        int newGroupsAtOnce = EditorGUILayout.IntSlider(new GUIContent($"Fuse — groups at once (0 = auto: {autoGroups})",
            "How many ⊕ groups are planned at the same time, largest first. Measured on a 22-group ship with 16 logical processors: " +
            "4 at once 36-37 s, 8 at once 34-35 s, 16 or all 22 no faster — the largest group's weld slows as more groups compete " +
            "for memory bandwidth, and the fuse takes as long as that group. Lower it when the editor must stay responsive during a " +
            "fuse, or when memory is short (each group holds its own copy of the parts it fuses, and of the vertex buffers they point into)."), groupsAtOnce, 0, Math.Max(2, Environment.ProcessorCount));
        if (newGroupsAtOnce != groupsAtOnce) { groupsAtOnce = newGroupsAtOnce; EditorPrefs.SetInt(GroupsAtOncePref, groupsAtOnce); }
        checkMirrored = EditorGUILayout.ToggleLeft(new GUIContent("Check mirrored parts",
            "glTF says a mirrored part (a negative-scale node, typically one side of a symmetric hull) must have its winding reversed, and the " +
            "fuse does that. Some files store their mirrored parts ALREADY facing outward, and the reversal then turns that whole side " +
            "inward: see-through (the Confederate frigate's hull, 94.8 % back-facing from one side). Ticked, the fuse compares every mirrored " +
            "part with the plain parts it is welded to and undoes the reversal only when they clearly agree the file is stored that way; " +
            "mixed evidence changes nothing, and a file stored the standard way (the Teutonic) comes out byte-identical. A model mirrored as " +
            "a whole has no plain part to compare with (a T-28 whose 72 parts sit under one mirrored node): in such a file each part " +
            "answers by its own normals - normals that point the way its stored faces do mean it is stored facing outward - and the " +
            "mirrored parts in no group are turned the same way. Off by default. " +
            "The fuse warns you when a group would need it."), checkMirrored);
        cornerNormals = EditorGUILayout.ToggleLeft(new GUIContent("Fix corners lit from behind",
            "The fuse keeps one normal per vertex. Where a vertex is shared by faces that end up facing opposite ways - the corner of a " +
            "sail built as two skins that close on each other, a plate doubled on one set of vertices - the smaller side is written with " +
            "the far side's normal and is lit from behind: a bright triangle on the shadow side, a dark one on the lit side. Ticked, a " +
            "corner whose normal stands more than 120 degrees from its own face gets that normal turned over, on a vertex of its own. " +
            "No face moves and no winding changes; the fused part gains a few vertices. Short of 120 degrees a corner is left alone " +
            "(a smooth normal on a sharp crease). Off by default: unticked, the fuse writes what it always wrote. Either way the " +
            "report's 'normals:' line of a group counts the corners, so it tells you when the box would do something."), cornerNormals);
        turnDoubleWalls = EditorGUILayout.ToggleLeft(new GUIContent("Turn double walls stored inside out",
            "A surface with a second skin close to most of it, in front of some faces and behind others, is fused the way its author wound " +
            "it. In a download whose materials are all double-sided the author never saw a wrong side, and such a part can stay see-through " +
            "after a fuse that turned everything round it (the battleship Rodina's secondary turrets). Ticked, the fuse looks at each such " +
            "surface from the game's cameras, from below and from the four sides, and turns the ones that show their backs and next to no " +
            "fronts. Parts in no fuse group are not touched. Off by default: unticked, the fuse writes what it always wrote. Either way the " +
            "report's 'double walls wound inside out:' line of a group counts them, so it tells you when the box would do something."), turnDoubleWalls);
    }

    // Which groups have the two per-group ticks of DrawGroupSettings, and the lowest camera.
    void DrawFaceOptions()
    {
        var zfightOn = ZfightGroupsInUse();
        EditorGUILayout.LabelField(new GUIContent("Fix z-fighting: " + (zfightOn.Count == 0 ? "no group (tick it on a group: View mode → the group)" : string.Join(" ", zfightOn.Select(l => "⊕" + l))),
            "Ticked per group: View mode → one group, then the tick under the group's name. " + ZfightTooltip), EditorStyles.miniLabel);
        // UNSEEN FACES (2026-11-27, Saleg's Revenge: "most of the guns bodies are still inside that are not visible"): opted
        // in PER GROUP (user: "an opt in per group ... I can just opt in the G (guns) group and it will not try to mess with
        // other groups"; "when filtered on group, there should be a check box for opt in") - the tick sits under the
        // group's name when View mode shows one group; here, which groups have it, and the lowest camera
        var unseenOn = UnseenGroupsInUse();
        EditorGUILayout.LabelField(new GUIContent("Leave out faces no camera can see: " + (unseenOn.Count == 0 ? "no group (tick it on a group: View mode → the group)" : string.Join(" ", unseenOn.Select(l => "⊕" + l))),
            "Ticked per group: View mode → one group, then the tick under the group's name. " + UnseenTooltip), EditorStyles.miniLabel);
        using (new EditorGUI.DisabledScope(unseenOn.Count == 0))
            unseenLowestCamera = EditorGUILayout.Slider(new GUIContent("    Lowest camera (°)",
                "The lowest a camera looks down from, in degrees above the horizon: a face only a lower camera could see is left out. " +
                "The game tilts its camera from 28 (fully zoomed in) to 80 (zoomed out), 28 is the default. Higher leaves out more and " +
                "risks small see-through gaps when the player zooms in: on the Saleg's Revenge 28 left out 57 % and 45 left out 63 %, " +
                "looking the same from 47 degrees up, with about twice the changed pixels at 28 to 40 degrees and five times as many, " +
                "many of them sky, at the top edge of a fully zoomed-in screen."),
                unseenLowestCamera, (float)GlbDisconnectedParts.UnseenLowestCameraMin, (float)GlbDisconnectedParts.UnseenLowestCameraMax);
    }

    void DrawGroupingsRow(int fusedRows, List<string> fuseGroups, int deleted)
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            bool sidecarExists = File.Exists(FuseSidecarPath(srcFile) ?? "");
            using (new EditorGUI.DisabledScope(fusedRows == 0 && !sidecarExists))   // with no letters AND a sidecar on disk, saving means "clear it" (review of 0a8b56e)
                if (GUILayout.Button(new GUIContent("Save groups", $"Writes the ⊕ letters and their z-fighting and unseen-face settings to {Path.GetFileName(srcFile)}.fuse.txt. Fuse writes them too, and the first Probe restores them. With no letters marked this removes the file."), GUILayout.Width(100)))
                {
                    if (RowsDescribeTheFile("Save groups"))
                    {
                        WriteFuseSidecar(srcFile); WriteMarksSidecar(srcFile);   // the deletion marks ride along in their own sidecar
                        status = (fusedRows == 0 ? $"Groupings cleared: {FuseSidecarPath(srcFile)} removed" : $"Groupings saved: {FuseSidecarPath(srcFile)}") + (deleted > 0 ? $"; {deleted} deletion mark(s) saved: {MarksSidecarPath(srcFile)}" : "");
                    }
                }
            using (new EditorGUI.DisabledScope(!File.Exists(FuseSidecarPath(srcFile) ?? "")))
                if (GUILayout.Button(new GUIContent("Load groups", "Reads the ⊕ letters by part name and node index and restores their saved z-fighting and unseen-face settings."), GUILayout.Width(100))
                    && RowsDescribeTheFile("Load groups"))
                {
                    var (n, m, refused, refusedMarks) = LoadSavedGroups();
                    status = $"Groupings loaded: {n} part(s) marked from {FuseSidecarPath(srcFile)}" + (refused > 0 ? $" — {refused} line(s) fit no single part (see the console)" : "")
                           + (m > 0 ? $"; {m} mark(s) from {MarksSidecarPath(srcFile)}" : "") + (refusedMarks > 0 ? $" — {refusedMarks} mark line(s) fit no single part" : "");
                }
            EditorGUILayout.LabelField(fusedRows == 0 ? " " : $"{fusedRows} marked in {fuseGroups.Count} group(s): {string.Join("  ", fuseGroups.Select(g => "⊕" + g + "×" + rows.Count(r => r.fuse == g)))}", EditorStyles.miniLabel);
        }
    }

    void DrawFuseButton(int fusedRows, List<string> fuseGroups, int deleted)
    {
        using (new EditorGUI.DisabledScope((fusedRows == 0 && deleted == 0) || string.IsNullOrEmpty(outGlb)))
            if (GUILayout.Button(new GUIContent(fusedRows == 0 && deleted == 0
                        ? "Fuse — mark parts with a ⊕ letter first (popup per row, or keys A–Z on the highlighted row)"
                        : fusedRows == 0
                        ? $"Delete {deleted} marked part(s)  →  {(string.IsNullOrEmpty(outGlb) ? "(set the Output GLB)" : Path.GetFileName(outGlb))}"
                        : $"Fuse {fusedRows} marked part(s) in {fuseGroups.Count} group(s) ({string.Join(", ", fuseGroups.Select(g => "⊕" + g + "×" + rows.Count(r => r.fuse == g)))}) into one shell each{(weldPermille > 0f ? $", WELD {WorkshopRules.WeldText(weldPermille)}‰" : "")}{(deleted > 0 ? $" and delete {deleted} marked" : "")}  →  {(string.IsNullOrEmpty(outGlb) ? "(set the Output GLB)" : Path.GetFileName(outGlb))}",
                    "Joins the parts of each ⊕ group into ONE mesh in the output GLB, welds their seams, makes the winding consistent by MAJORITY across each " +
                    "welded island (the minority of faces reversed to agree with the rest), and judges direction once where it can be judged: a shell, " +
                    "a thin solid or a convex plating region by its signed volume about its own centroid (inside-out = reversed whole), a FLAT sheet " +
                    "(a deck, a bulwark) by the inside-out score. Mirrored instances (negative node scale) are read with the winding they render with. The cure for " +
                    "a hull authored as dozens of separate plates — see-through, a hole in its side, gaps under any reduction. Triangles are preserved " +
                    "exactly, except hidden twins (a face lying exactly on a visible one, wound the other way, that no camera above the horizon sees), which are left out; the source parts keep their transforms and children and lose only their mesh. The source file is never touched."), WrappedButton, GUILayout.Height(56)))   // twice the height, wrapped: 19 groups' letters and counts fit (user 2026-09-18)
                FuseMarked();
    }

    void Probe()
    {
        if (Analyze()) BuildPreviewFromGlb();
    }

    int MarkTinyPartsForDeletion(bool triangleFreeOnly = false)
    {
        int marked = 0;
        foreach (var r in rows)
            if (!r.delete && (!triangleFreeOnly || r.triangleFree) && WorkshopRules.ShouldMarkTinyPartForDeletion(r.tris, r.blocked,
                r.split || r.tear || !string.IsNullOrEmpty(r.fuse), r.triangleFree))
            { r.delete = true; marked++; }
        return marked;
    }

    // Visibility only: keep every row, name, node index and mark. Normal view includes deleted parts;
    // the user explicitly chooses the separate cleanup view to hide them.
    bool PartHiddenByView(Row row) => WorkshopRules.DeletedPartHiddenByView(row.delete, showOnly);

    void UpdatePreviewVisibility()
    {
        bool isolated = isolateSelected && highlightedRenderers != null && highlightedRenderers.Count > 0;
        foreach (var row in rows)
            if (previewByNode.TryGetValue(row.nodeIndex, out Renderer renderer) && renderer != null)
            {
                bool visible = !CutModeActive && !PartHiddenByView(row)
                    && (!isolated || highlightedRenderers.Contains(renderer));
                if (renderer.enabled != visible) { renderer.enabled = visible; boundsValid = false; }
            }
    }

    // Path identity for the source-switch hygiene: separator- and case-insensitive (Windows paths), so retyping
    // the same file with the other slash style is not read as a switch.
    static bool SamePath(string a, string b) => WorkshopRules.SamePath(a, b);

    // A missing sidecar still has a version in this window. The empty field denotes a window saved before tracking it.
    static string FbxPicksStamp(string sidecar)
    {
        string stamp = StampOf(sidecar);
        return stamp.Length > 0 ? stamp : "-";
    }

    void SyncFbxPicks()
    {
        string copyNow = StampOf(srcFile);
        if (copyNow.Length == 0) return;
        string sidecar = FbxConvert.SidecarPath(srcFile);
        string picksNow = FbxPicksStamp(sidecar);
        if (string.IsNullOrEmpty(fbxCopyStamp)) fbxCopyStamp = copyNow;
        if (string.IsNullOrEmpty(fbxPicksStamp)) fbxPicksStamp = picksNow;
        if (copyNow == fbxCopyStamp && picksNow == fbxPicksStamp) return;
        fbxCopyStamp = copyNow;
        fbxPicksStamp = picksNow;
        if (fbxRowsOutOfDate)
        {
            fbxSyncNote = "The saved FBX texture picks changed. Your pending picks are still here. Re-convert replaces the saved picks with yours.";
            return;
        }
        foreach (var row in fbxRows) { row.Picked = ""; row.PickedNone = false; }
        FbxConvert.LoadPicks(sidecar, fbxRows);
        fbxSyncNote = "The saved FBX texture picks changed and are shown here.";
    }

    /// <summary>An .fbx converted (picked, typed, or written again with new textures): the tool goes on with its copy, a new
    /// pick as for any other source (the list, the marks and the preview of the old one are dropped) - unless the copy this
    /// tool already works on was left untouched (`unchanged`: the same bytes), when the part list, marks and preview stay.</summary>
    void TookFbx(string fbx, string glb, List<FbxTextureRow> converted, bool unchanged)
    {
        bool same = unchanged && SamePath(srcFile, glb);
        fbxCopyStamp = StampOf(glb); fbxPicksStamp = FbxPicksStamp(FbxConvert.SidecarPath(glb)); fbxSyncNote = "";
        // another .fbx: its texture list starts closed (it opens by itself when a texture is missing); the same one written
        // again keeps the list as the user left it
        if (!SamePath(fbxSource, fbx)) fbxRowsExpanded = false;
        srcFile = glb; fbxSource = fbx.Replace('\\', '/'); fbxRows = converted ?? new List<FbxTextureRow>(); fbxRowsOutOfDate = false;
        if (!same) { outGlbAuto = true; rows.Clear(); groupLabels.Clear(); DestroyPreview(); }
        Repaint();
    }

    // The merge-distance row: a square-root slider plus a box that takes decimals (rules in WorkshopRules). True when
    // the user changed the value this pass, by dragging or by committing a typed number (Enter or focus loss).
    // THE BOX'S TEXT IS THE WINDOW'S, NOT UNITY'S (review of PR #324): a DelayedTextField keeps its own edit buffer
    // while it has keyboard focus, and neither the slider nor a button takes that focus - so 0.3 typed without Enter,
    // then a drag to 0.6, recounted at 0.6 while the box still showed 0.3, and the next click-away committed 0.3 over
    // the drag; a Split pressed in between ran at the old value under the new text. Here the typed text is held in
    // `mergeTyped` until Enter (or the box losing focus) commits it; Esc or a drag discards it and drops the focus; and
    // Split, Cut and Fuse refuse while a typed value is pending (MergeTypingPending), naming what to do.
    const string MergeBoxName = "HafMergePctBox";
    [NonSerialized] string mergeTyped;   // null = the box shows mergePct
    bool MergeTypingPending => mergeTyped != null;
    bool MergePctField(GUIContent label)
    {
        bool changed = false;
        bool focused = GUI.GetNameOfFocusedControl() == MergeBoxName;
        var ev = Event.current;
        bool commit = false;
        if (focused && ev.type == EventType.KeyDown && mergeTyped != null)
        {
            if (ev.keyCode == KeyCode.Return || ev.keyCode == KeyCode.KeypadEnter) { commit = true; ev.Use(); }
            else if (ev.keyCode == KeyCode.Escape) { mergeTyped = null; GUIUtility.keyboardControl = 0; ev.Use(); }
        }
        if (!focused && mergeTyped != null && ev.type == EventType.Layout) commit = true;   // the box lost focus with text in it: applied, as a click-away always did
        if (commit)
        {
            float? v = WorkshopRules.ParseMergePct(mergeTyped);
            mergeTyped = null;
            if (v.HasValue && v.Value != mergePct) { mergePct = v.Value; changed = true; }
            Repaint();   // the deferred recount runs on the next Layout pass
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel(label);
            EditorGUI.BeginChangeCheck();
            float s = GUILayout.HorizontalSlider(WorkshopRules.MergePctToSlider(mergePct), 0f, WorkshopRules.MergePctToSlider(WorkshopRules.MergePctMax));
            if (EditorGUI.EndChangeCheck())
            {
                mergeTyped = null; GUIUtility.keyboardControl = 0;   // a drag wins over unfinished typing
                float v = WorkshopRules.MergePctFromSlider(s);
                if (v != mergePct) { mergePct = v; changed = true; }
            }
            string shown = mergeTyped ?? WorkshopRules.MergePctText(mergePct);
            GUI.SetNextControlName(MergeBoxName);
            string typed = EditorGUILayout.TextField(shown, GUILayout.Width(50));
            if (typed != shown) mergeTyped = typed;
        }
        return changed;
    }
    // the file's length and write time: enough to tell a file rewritten in place from the one the rows were built
    // from, and it costs a directory entry rather than a read of the whole GLB
    static string StampOf(string path)
    {
        try { var fi = new FileInfo(path ?? ""); return fi.Exists ? fi.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) + "@" + fi.LastWriteTimeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture) : ""; }
        catch { return ""; }
    }

    // The list half of Probe: pure C#, fast enough to re-run live when the merge slider moves. Checked state
    // survives a recount by part name (island counts change; the chosen parts don't). NATURAL name order:
    // Object_2 follows Object_1 and Object_10 comes after Object_9 — trailing digits compare as numbers.
    bool Analyze()
    {
        // kept-state keyed by NODE INDEX (review round 2): keying by name re-checked every duplicate namesake.
        // …AND ONLY WHILE THE FILE AT THE PATH IS STILL THE ONE THEY WERE READ FROM (2026-09-27 — the report and the
        // reason are on WorkshopRules.RowsStillDescribe). A file rewritten in place under the window is a new file:
        // its nodes are not the nodes these indices named, so nothing carries over and the sidecars beside it are
        // read as they are for any other file newly opened here.
        string stamp = StampOf(srcFile);
        bool sameSource = WorkshopRules.RowsStillDescribe(probedFile, probedStamp, srcFile, stamp);
        bool sameFile = rows.Count > 0 && sameSource;
        bool rewritten = rows.Count > 0 && SamePath(probedFile, srcFile) && !sameFile;   // …and say so: the marks did not vanish, the file did
        // P2 OF THE REVIEW OF PR #97: the ⊕ letters go on a fresh load, and their NAMES must go with them. They are
        // the file's groups' names, read from its sidecar; ApplyFuseSidecar below adds the ones it finds and removes
        // none, so a group the new file leaves unnamed kept the old file's name — on the fused shell and in the
        // sidecar the next Fuse writes.
        if (!sameFile) groupLabels.Clear();
        var kept = new HashSet<int>(sameFile ? rows.Where(r => r.split).Select(r => r.nodeIndex) : Enumerable.Empty<int>());
        var keptDelete = new HashSet<int>(sameFile ? rows.Where(r => r.delete).Select(r => r.nodeIndex) : Enumerable.Empty<int>());   // the deletion marks survive a re-Probe as the checks do
        var keptTear = new HashSet<int>(sameFile ? rows.Where(r => r.tear).Select(r => r.nodeIndex) : Enumerable.Empty<int>());       // and the Tear marks (2026-09-25, user: "it appears Tear is not saved" - a re-Probe dropped them)
        bool firstLoad = !sameFile;   // the marks sidecar is read once, when a file comes into the window
        // FUSE LETTERS survive too (2026-09-15, user: "it doesn't seem to be able to save the groupings, only the
        // checkboxes"): the merge slider re-analyzes and used to rebuild every row blank. Same key. And a re-Probe of a
        // file with NO letters in memory restores them from the sidecar the last Fuse wrote (<source>.fuse.txt).
        // …in the FUSER, where the letters are the user's edits. The SPLITTER never edits a letter: its letters are the
        // sidecar's, and a re-Probe there re-reads the sidecar so groups saved in the Fuser meanwhile reach the next cut
        // (review of PR #63: a re-Probe kept the Splitter's stale letters while the docs told the user to re-Probe)
        var keptFuse = Fusing && sameFile ? rows.Where(r => !string.IsNullOrEmpty(r.fuse)).ToDictionary(r => r.nodeIndex, r => r.fuse) : new Dictionary<int, string>();
        // The sidecar is consulted only when this file is being loaded INTO the window (no rows yet, or rows of another
        // file) — a re-Probe or a slider move of a file whose letters the user cleared keeps them cleared (review of
        // 0a8b56e: the old rule "no letters in memory" reloaded the sidecar over a deliberate clear). "Load groups" is
        // the explicit way back.
        bool initialLoad = !sameFile || !Fusing;
        if (firstLoad) ResetFilters();   // fresh model: normal view, no geometric filters
        try
        {
            var fileNames = GlbDisconnectedParts.NodeNames(File.ReadAllBytes(srcFile)).ToDictionary(kv => kv.Key, kv => kv.Value);
            rows = GlbDisconnectedParts.Analyze(UniqueBytes(srcFile), mergePct / 100.0)
                .Select(p => new Row { nodeIndex = p.NodeIndex, node = p.NodeName, fileName = fileNames.TryGetValue(p.NodeIndex, out string fn) ? fn : p.NodeName, mesh = p.MeshName, tris = p.Triangles, islands = p.Islands, blocked = WorkshopRules.AnalyzerReason(p.Blocked), triangleFree = p.TriangleFree, loose = p.LoosePrimitives, split = kept.Contains(p.NodeIndex), tear = keptTear.Contains(p.NodeIndex), delete = keptDelete.Contains(p.NodeIndex),
                                       fuse = keptFuse.TryGetValue(p.NodeIndex, out string kf) ? kf : "",
                                       verts = p.Vertices, min = p.Min?.Select(d => (float)d).ToArray(), max = p.Max?.Select(d => (float)d).ToArray() })
                .OrderBy(r => NaturalPrefix(r.node), StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => NaturalNumber(r.node))
                .ThenBy(r => r.node, StringComparer.OrdinalIgnoreCase).ToList();
            if (initialLoad)
            {
                // The Splitter follows the source sidecar on each Probe, including when Save groups removed it.
                zfightGroups.Clear();
                unseenGroups.Clear();
                ApplyFuseSidecar(rows, out _);
            }
            if (firstLoad && kept.Count == 0 && keptTear.Count == 0 && keptDelete.Count == 0) ApplyMarksSidecar(rows, out _);
            foreach (var r in rows) if (r.islands <= 1 || r.blocked != null) r.split = false;   // no longer splittable at this distance
            // Apply the default once per loaded file, after restoring explicit assignments. Re-probes and merge
            // slider recounts preserve a Delete mark the user cleared; they must not silently select it again.
            int tinyMarked = firstLoad ? MarkTinyPartsForDeletion() : triangleFreeCleanupVersion < 1 ? MarkTinyPartsForDeletion(true) : 0;
            triangleFreeCleanupVersion = 2;   // 1: the line cleanup ran once (the test above); 2: the rows were probed with lines beside triangles read (OnEnable)
            int multi = rows.Count(r => r.islands > 1 && r.blocked == null);
            probedFile = srcFile; probedStamp = stamp;   // the rows now describe THIS file, this version of it (the source-switch hygiene above keys on both)
            // …AND SAY SO WHEN THERE ARE GROUPS ON DISK AND NONE IN THE WINDOW (2026-09-27, user: "my work is back, I
            // still see no groups when I do a probe"). A re-Probe deliberately keeps what the window holds, so a
            // deliberate clear stays cleared (review of 0a8b56e) — which also means a sidecar that appeared since,
            // or was restored, is not read. "Load groups" is the way back, and nothing said so.
            int onDisk = Fusing && rows.All(r => string.IsNullOrEmpty(r.fuse)) ? SidecarEntries(FuseSidecarPath(srcFile)) : 0;
            status = (rewritten ? "This file was rewritten since it was last probed, so the checks and letters in the window were dropped — they named nodes of the old file — and the marks saved beside the new one were read instead. " : "")
                   + (onDisk > 0 ? $"{onDisk} group letter(s) are saved beside this file and no row in the window carries one — press 'Load groups' to read them back (a re-Probe keeps what the window holds, so a deliberate clear stays cleared). " : "")
                   + (multi == 0 ? "Every part is a single attached island (at this merge distance) — nothing to split."
                   : $"{rows.Count} part(s); {multi} hold more than one island at merge distance {mergePct.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)}%. Check the ones hiding junk; raise the slider if a part still shreds into fragments.")
                   + (tinyMarked > 0 ? $" Automatically marked {tinyMarked} unassigned part(s) with 0–2 triangles for deletion; clear a Delete mark to keep a part." : "");
            Repaint();
            return true;
        }
        // the exception goes to the console with its stack trace: "Probe failed: Specified cast is not valid" said nothing of where
        // (2026-10-27, a Mono ConditionalWeakTable inside Parse), and the window was the only place that saw it
        catch (Exception e) { UnityEngine.Debug.LogException(e); rows.Clear(); status = "Probe failed: " + e.Message; return false; }
    }

    // "Object_12" -> ("Object_", 12): sort names by prefix, then by the trailing number as a NUMBER.
    // The logic lives in the pure NaturalOrder kernel (EditorRules.cs) so NaturalOrderTests can lock it.
    static string NaturalPrefix(string s) => NaturalOrder.Prefix(s);
    static long NaturalNumber(string s) => NaturalOrder.Number(s);

    // MIRRORED IMAGE, NOT MIRRORED FACING (measured 2026-09-19, drill_unity_facing.py on the Romanic split: 856
    // mirrored nodes, 425,632 triangles, rays from the beam): the winding below is handed to Unity UNCHANGED and
    // 1.0 % of the struck surface renders back-facing; adding the swap glTF's negative-determinant rule seems to ask
    // for takes that to 97.6 % — the whole port side inside-out, which is what a user reported. Unity reads these
    // numbers in a left-handed frame AND calls a clockwise triangle front-facing, and the two conventions cancel, so
    // facing survives the copy. The IMAGE does not: the preview is a mirror of the model, so screen-left is the
    // file's starboard. The sliders and the mirror finder work in FILE coordinates and stay correct.
    // Previously repaired loose parts use the glTF-facing order recorded with their rewritten indices.
    // ---- preview build (2026-09-19): straight from the GLB, one object per mesh-carrying NODE. Until now the Vehicle
    // Lab's Blender probe exported an FBX that Unity imported (24 s of a 214 MB ship's probe) and the rows found their
    // renderers by NAME — a file that names all 113 of its nodes "Material2" (the Salegs Revenge) lit the whole ship for
    // any row. Rows and preview objects now meet on the node index. Same coordinates and winding as the cut preview
    // (world-space glTF, as ExtractPart reports them), so the turntable and the cut mode agree; a submesh per primitive
    // carries its material's base colour, which is what the FBX trip showed too. ----
    void BuildPreviewFromGlb()
    {
        DestroyPreview();
        try
        {
            // MEMORY CEILING (2026-09-19, user: "1GB should be a good limit"; raised to 2 GB 2026-09-30 when a split of the
            // Salegs Revenge crossed it): the preview holds the whole model as
            // managed arrays AND as Unity meshes — positions, the Vector3 copy, recalculated normals and the index
            // arrays. Analyze has already counted this file's vertices and triangles, so the cost is known BEFORE a
            // byte is read; past the ceiling the window says so and keeps the list, which is what the Splitter and
            // Fuser actually act on. (Your 214 MB ship: 5.2 M vertices, 6.2 M triangles, about 0.4 GB — it still builds.)
            long need = PreviewBytes();
            if (need > PreviewByteCeiling)
            {
                status += $"\n(no preview: this model would need about {need / (1024f * 1024f * 1024f):0.0} GB of mesh memory, over the {PreviewByteCeiling / (1024 * 1024 * 1024)} GB ceiling — the list, the filters and {(Fusing ? "Fuse" : "Split")} work as usual)";
                return;
            }
            EditorUtility.DisplayProgressBar("Model Workshop", "Building the preview…", 0.4f);
            byte[] glb = File.ReadAllBytes(srcFile);
            var parts = GlbDisconnectedParts.ExtractAll(glb, previewMaterials: true);
            var look = ModelPreview.LookOnly(glb);
            var lookTextures = new Dictionary<int, Texture2D>(); var lookMaterials = new Dictionary<int, Material>();
            var untexturedMaterials = new Dictionary<int, Material>();
            inst = new GameObject("__workshopPreview") { hideFlags = HideFlags.HideAndDontSave };
            var sh = Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
            foreach (var g in parts)
            {
                var mesh = new Mesh { name = g.NodeName, hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                var verts = new Vector3[g.Positions.Length / 3];
                float sx = unmirror ? -1f : 1f;
                for (int i = 0; i < verts.Length; i++) verts[i] = new Vector3(sx * g.Positions[i * 3], g.Positions[i * 3 + 1], g.Positions[i * 3 + 2]);
                mesh.vertices = verts;
                if (g.Uvs != null && g.Uvs.Length == verts.Length * 2)
                {
                    var uv = new Vector2[verts.Length];
                    for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(g.Uvs[i * 2], 1f - g.Uvs[i * 2 + 1]);   // glTF's V runs down (ModelPreview.Build)
                    mesh.uv = uv;
                }
                int subs = Math.Max(1, g.PrimitiveStart.Length);
                mesh.subMeshCount = subs;
                var mats = new Material[subs];
                for (int s = 0; s < subs; s++)
                {
                    int start = s < g.PrimitiveStart.Length ? g.PrimitiveStart[s] : 0, end = s + 1 < g.PrimitiveStart.Length ? g.PrimitiveStart[s + 1] : g.Triangles.Length;
                    var tri = new int[Math.Max(0, end - start)]; Array.Copy(g.Triangles, start, tri, 0, tri.Length);
                    if (unmirror ^ g.PreviewReversesWinding)
                        for (int t = 0; t + 2 < tri.Length; t += 3) { int tmp = tri[t + 1]; tri[t + 1] = tri[t + 2]; tri[t + 2] = tmp; }
                    mesh.SetTriangles(tri, s, false);
                    int mi = g.PrimitiveMaterial != null && s < g.PrimitiveMaterial.Length ? g.PrimitiveMaterial[s] : -1;
                    bool textured = g.PrimitiveHasUv != null && s < g.PrimitiveHasUv.Length && g.PrimitiveHasUv[s];
                    mats[s] = mi >= 0 && mi < look.Materials.Count
                        ? ModelPreview.MaterialFor(look, mi, textured, sh, lookTextures, textured ? lookMaterials : untexturedMaterials, previewLookAssets)
                        : PreviewMaterial(sh, s < g.PrimitiveColour.Length ? g.PrimitiveColour[s] : null);
                }
                mesh.RecalculateNormals(); mesh.RecalculateBounds();
                previewAssets.Add(mesh);
                var go = new GameObject(g.NodeName) { hideFlags = HideFlags.HideAndDontSave };
                go.transform.SetParent(inst.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var mr = go.AddComponent<MeshRenderer>(); mr.sharedMaterials = mats;
                previewByNode[g.NodeIndex] = mr;
            }
            if (pru == null) pru = new PreviewRenderUtility();
            pru.AddSingleGO(inst);
            UpdatePreviewVisibility();
            boundsValid = false; previewPan = Vector2.zero; zoom = 1.5f;
            int missing = rows.Count(r => !previewByNode.ContainsKey(r.nodeIndex));
            if (missing > 0) status += $"\n(preview: {missing} part(s) the extractor refused are not drawn — their rows say why)";
        }
        catch (Exception e) { status += "\n(no preview: " + e.Message + ")"; }
        finally { EditorUtility.ClearProgressBar(); }
    }

    // What the preview will cost, from the counts Analyze already has: per vertex the float positions, the Vector3
    // copy and the recalculated normals (3 x 12 bytes) with the same again for Unity's own copy of the mesh, and per
    // index the managed array plus Unity's (2 x 4 bytes). Deliberately an over-estimate — the ceiling is a guard, and
    // refusing a preview costs the user a picture, while running out of memory costs the editor.
    const long PreviewByteCeiling = 2L << 30;   // 2 GB
    long PreviewBytes()
    {
        long verts = 0, idx = 0;
        // r.verts counted the whole POSITION accessor, which a split fragment SHARES with its parent — 13x too high on
        // a real Khalandion split (PR 66 review). Since 2026-12-02 it is the vertices the part's primitives reference
        // (Analyze), which is what the extractor compacts to; the three-per-triangle bound stays for a blocked row,
        // which still carries its accessors' counts.
        foreach (var r in rows) { verts += Math.Min(r.verts, 3L * r.tris); idx += 3L * r.tris; }
        return verts * 72L + idx * 8L;
    }

    // Flip every built mesh in place when the checkbox moves: negate X and reverse each submesh's winding (the two
    // together are what the drill measured as solid). Cheaper and steadier than re-reading a 214 MB file, and the cut
    // preview follows through UpdateCutPartition, which re-emits its triangles anyway.
    void FlipPreviewX()
    {
        foreach (var m in previewAssets)
        {
            if (m == null) continue;
            var v = m.vertices;
            for (int i = 0; i < v.Length; i++) v[i].x = -v[i].x;
            m.vertices = v;
            for (int s = 0; s < m.subMeshCount; s++)
            {
                var tri = m.GetTriangles(s);
                for (int t = 0; t + 2 < tri.Length; t += 3) { int tmp = tri[t + 1]; tri[t + 1] = tri[t + 2]; tri[t + 2] = tmp; }
                m.SetTriangles(tri, s, false);
            }
            m.RecalculateNormals(); m.RecalculateBounds();
        }
        if (cutMesh != null)
        {
            var v = cutMesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i].x = -v[i].x;
            cutMesh.vertices = v;
            UpdateCutPartition();   // re-emits both sides, winding included
            cutMesh.RecalculateNormals();
        }
        flatShare = null; flatShareFor = null;   // measured on the preview meshes, which just moved
        boundsValid = false;
        Repaint();
    }

    // The FALLBACK look, for a primitive without a material (every other primitive takes the file's own material through
    // ModelPreview.MaterialFor since 2026-11-28): one material per distinct base colour, shared across the preview.
    // COLOUR SPACE: this used to be every part's look, the linear factor shown unconverted, on a 2026-09-19 reading of the
    // Blender/FBX preview FILES. That was the wrong layer: on 2026-10-03 Unity's own import of those files was measured to
    // convert them to sRGB (ModelPreview.MaterialFor's note), so the unconverted look was darker and more saturated than
    // every other preview (the Schnellboot's pale hull showed as a deep blue). Only white reaches this fallback now.
    Material PreviewMaterial(Shader sh, float[] rgb)
    {
        var c = rgb != null && rgb.Length >= 3 ? new Color(rgb[0], rgb[1], rgb[2]) : Color.white;
        if (!previewMats.TryGetValue(c, out Material m) || m == null)
        {
            m = new Material(sh) { color = c, hideFlags = HideFlags.HideAndDontSave };
            previewMats[c] = m;
        }
        return m;
    }

    void DestroyPreview()
    {
        ExitCutMode();
        selectedIdx = -1;
        SelectRow(null);
        if (inst != null) DestroyImmediate(inst);
        inst = null;
        previewByNode.Clear();
        foreach (var a in previewAssets) if (a != null) DestroyImmediate(a);
        previewAssets.Clear();
        foreach (var m in previewMats.Values) if (m != null) DestroyImmediate(m);
        previewMats.Clear();
        foreach (var a in previewLookAssets) if (a != null) DestroyImmediate(a);
        previewLookAssets.Clear();
        flatShare = null; flatShareFor = null;
        if (pru != null) { pru.Cleanup(); pru = null; }
    }

    // ---- plane-cut mode: preview mesh built from the SOURCE bytes (ExtractPart), so what's yellow IS what
    // the cut writes to _CutA. The turntable model hides while the cut preview is up. ----
    void EnterCutMode(Row row)
    {
        ExitCutMode();
        try { cutGeo = GlbDisconnectedParts.ExtractPart(File.ReadAllBytes(srcFile), row.nodeIndex); }
        catch (Exception e) { status = $"Plane cut unavailable for '{row.node}': {e.Message}"; cutGeo = null; return; }
        cutLongAxis = GlbDisconnectedParts.LongAxis(cutGeo.Positions, cutGeo.Triangles);
        if (cutAxis == 3 && cutLongAxis == null) cutAxis = 1;   // a part with no area has no long axis
        cutMesh = new Mesh { hideFlags = HideFlags.HideAndDontSave, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        var verts = new Vector3[cutGeo.Positions.Length / 3];
        float csx = unmirror ? -1f : 1f;
        for (int i = 0; i < verts.Length; i++)
            verts[i] = new Vector3(csx * cutGeo.Positions[i * 3], cutGeo.Positions[i * 3 + 1], cutGeo.Positions[i * 3 + 2]);
        cutMesh.vertices = verts;
        cutMesh.subMeshCount = 2;
        if (cutMatA == null)
        {
            var sh = Shader.Find("Standard") ?? Shader.Find("Unlit/Color");
            cutMatA = new Material(sh) { color = new Color(1f, 0.85f, 0.1f), hideFlags = HideFlags.HideAndDontSave };
            cutMatB = new Material(sh) { color = new Color(0.55f, 0.55f, 0.6f), hideFlags = HideFlags.HideAndDontSave };
        }
        cutGO = new GameObject("__cutPreview") { hideFlags = HideFlags.HideAndDontSave };
        cutGO.AddComponent<MeshFilter>().sharedMesh = cutMesh;
        cutGO.AddComponent<MeshRenderer>().sharedMaterials = new[] { cutMatA, cutMatB };
        if (pru == null) pru = new PreviewRenderUtility();
        pru.AddSingleGO(cutGO);
        SetInstVisible(false);
        cutNormalsDone = false;
        UpdateCutPartition();
        boundsValid = false; previewPan = Vector2.zero;
        status = $"Plane cut mode on '{cutGeo.NodeName}': pick the axis, slide the plane, then Cut. Yellow → _CutA, grey → _CutB.";
    }

    // SIZE ON THE ROW (2026-09-20, user: "it would really help if this list also included the dimensions"): the same
    // figure the Vehicle Lab prints, from the box Analyze already read out of the accessors. Blank for a part the file
    // does not measure.
    // lines beside the triangles (rigging a converter kept as loose edges): said on the row, because the preview does not draw them
    static string LooseOf(Row r) => r.loose <= 0 ? "" : ", + " + r.loose + " point/line primitive" + (r.loose == 1 ? "" : "s") + " not drawn";

    static string SizeOf(Row r) =>
        r.min == null || r.max == null ? "" :
        string.Format(System.Globalization.CultureInfo.InvariantCulture, ", size {0:0.##}×{1:0.##}×{2:0.##}",
                      r.max[0] - r.min[0], r.max[1] - r.min[1], r.max[2] - r.min[2]);

    // keep a shown row in view by its MEASURED rect (rows are not one height: "already whole" rows draw in the mini font and
    // are shorter, and an assumed 22 px per row drifted the highlight out of view past ~100 rows — user 2026-09-16)
    void RevealRow(int idx)
    {
        if (idx < rowRects.Count) { Rect rr = rowRects[idx]; scroll.y = WorkshopRules.RevealScroll(rr.yMin, rr.yMax, scroll.y, listViewHeight); }
        else scroll.y = Mathf.Max(0f, idx * 22f - 120f);   // no rects measured yet (first frame): the old estimate
    }

    void ExitCutMode()
    {
        if (cutGO != null) DestroyImmediate(cutGO);
        cutGO = null;
        if (cutMesh != null) DestroyImmediate(cutMesh);
        cutMesh = null;
        cutGeo = null; cutLongAxis = null; cutNormalsDone = false;
        SetInstVisible(true);
        boundsValid = false;
    }

    void SetInstVisible(bool on)
    {
        if (inst == null) return;
        foreach (var r in inst.GetComponentsInChildren<Renderer>(true)) if (r != null) r.enabled = on;
        if (on) UpdatePreviewVisibility();
    }

    double[] CutBaseDir(int axis) => axis == 3 && cutLongAxis != null ? cutLongAxis : new[] { axis == 0 ? 1.0 : 0.0, axis == 1 ? 1.0 : 0.0, axis == 2 ? 1.0 : 0.0 };

    // the flat plane's normal when it is NOT a plain world axis (the long axis, or any lean); null = the axis cut as it
    // always was, whose writer, preview rule and settings identity stay untouched
    double[] CutTiltedNormal() =>
        cutRule != 0 || (cutAxis < 3 && cutLeanA == 0f && cutLeanB == 0f) ? null
        : WorkshopRules.LeanNormal(CutBaseDir(cutAxis), cutLeanA, cutLeanB, out _, out _);

    double CutPlaneValue(double[] n)
    {
        if (n == null) return cutGeo.Min[cutAxis] + (cutGeo.Max[cutAxis] - cutGeo.Min[cutAxis]) * Mathf.Clamp(cutPct, 0f, 100f) / 100.0;
        GlbDisconnectedParts.ProjectedRange(cutGeo.Positions, cutGeo.Triangles, n, out double lo, out double hi);
        if (cutPct >= 100f) return hi;
        return lo + (hi - lo) * Mathf.Clamp(cutPct, 0f, 100f) / 100.0;
    }

    void UpdateCutPartition()
    {
        if (cutGeo == null || cutMesh == null) return;
        double[] tilted = CutTiltedNormal();
        double v = CutPlaneValue(tilted);
        double cosLimit = Math.Cos(Mathf.Clamp(cutTiltDeg, 0f, 90f) * Math.PI / 180.0);
        var a = new List<int>(); var b = new List<int>();
        int[] t = cutGeo.Triangles; float[] p = cutGeo.Positions;
        for (int i = 0; i < t.Length; i += 3)
        {
            // the same rules as GlbDisconnectedParts.CutNodeByPlane/ByFacing, on the same world-space data
            int i0 = t[i] * 3, i1 = t[i + 1] * 3, i2 = t[i + 2] * 3;
            bool sideA;
            if (tilted != null) sideA = GlbDisconnectedParts.PlaneSideA(p[i0], p[i0 + 1], p[i0 + 2], p[i1], p[i1 + 1], p[i1 + 2], p[i2], p[i2 + 1], p[i2 + 2], tilted, v);
            else if (cutRule == 0) sideA = (p[i0 + cutAxis] + p[i1 + cutAxis] + p[i2 + cutAxis]) / 3.0 >= v;
            else
            {
                double ux = p[i1] - p[i0], uy = p[i1 + 1] - p[i0 + 1], uz = p[i1 + 2] - p[i0 + 2];
                double wx = p[i2] - p[i0], wy = p[i2 + 1] - p[i0 + 1], wz = p[i2 + 2] - p[i0 + 2];
                double nx = uy * wz - uz * wy, ny = uz * wx - ux * wz, nz = ux * wy - uy * wx;
                double len = Math.Sqrt(nx * nx + ny * ny + nz * nz);
                double up = len < 1e-30 ? 0 : (cutAxis == 0 ? nx : cutAxis == 1 ? ny : nz) / len;
                double c = (p[i0 + cutAxis] + p[i1 + cutAxis] + p[i2 + cutAxis]) / 3.0;
                sideA = Math.Abs(up) >= cosLimit && c >= v;
            }
            var side = sideA ? a : b;
            if (unmirror) { side.Add(t[i]); side.Add(t[i + 2]); side.Add(t[i + 1]); }   // the mirrored mesh needs the reversed winding
            else { side.Add(t[i]); side.Add(t[i + 1]); side.Add(t[i + 2]); }
        }
        cutTrisA = a.Count / 3; cutTrisB = b.Count / 3;
        cutMesh.SetTriangles(a, 0);
        cutMesh.SetTriangles(b, 1);
        if (!cutNormalsDone) { cutMesh.RecalculateNormals(); cutNormalsDone = true; }   // normals depend on the full set, not the partition — once is enough
        Repaint();
    }

    void DoPlaneCut()
    {
        if (!RowsDescribeTheFile("Cut")) return;
        if (File.Exists(outGlb) && !EditorUtility.DisplayDialog("Overwrite existing file?", OverwriteWarning(outGlb), "Overwrite", "Cancel")) return;
        try
        {
            EditorUtility.DisplayProgressBar("Model Workshop", "Cutting…", 0.4f);
            GlbDisconnectedParts.GuardPaths(srcFile, outGlb);   // the file entry points used to guard; this path writes the bytes itself
            double[] tilted = CutTiltedNormal();
            double plane = CutPlaneValue(tilted);
            byte[] original = File.ReadAllBytes(srcFile);
            var unseenWarning = GlbDisconnectedParts.ReadUnseenWarning(srcFile, original);
            var result = tilted != null ? GlbDisconnectedParts.CutNodeByPlane(original, cutGeo.NodeIndex, tilted, plane)
                : cutRule == 0 ? GlbDisconnectedParts.CutNodeByPlane(original, cutGeo.NodeIndex, cutAxis, plane)
                : GlbDisconnectedParts.CutNodeByFacing(original, cutGeo.NodeIndex, cutAxis, cutTiltDeg, plane);
            if (unseenWarning == null) original = null;
            if (!result.Changed) { status = "Nothing changed — the cut leaves every triangle on one side."; return; }
            foreach (var w in result.Warnings) Debug.LogWarning("[Workshop] " + w);
            byte[] bytes = result.Bytes;
            string deletedLine = null;
            var toDelete = new HashSet<int>(rows.Where(r => r.delete).Select(r => r.nodeIndex));   // the marks for deletion, on the output (the cut only appends)
            if (toDelete.Count > 0)
            {
                var rr = GlbDisconnectedParts.RemoveMeshes(bytes, toDelete);
                foreach (var w in rr.Warnings) Debug.LogWarning("[Workshop] delete: " + w);
                if (rr.Changed) { bytes = rr.Bytes; deletedLine = rr.Details[0]; }
            }
            // the ⊕ letters and the marks travel with the output, passed down to the _CutA/_CutB children (users 2026-09-16 and 2026-09-26; review of 0097bd5) — agreed BEFORE anything is written
            var plan = PlanOutputSidecars(bytes, outGlb, WorkshopRules.CutSettings(cutGeo.NodeIndex, cutRule, cutAxis, plane, cutTiltDeg, tilted));
            if (plan == null) { status = "Plane cut cancelled — nothing was written; the output on disk and the work beside it are as they were."; return; }
            if (plan.Error != null) { status = "Plane cut stopped before writing: the letters and marks for the output could not be planned (" + plan.Error + "). Nothing was written — writing the output without them would have left the old sidecars beside a file they no longer describe."; return; }
            string staged = StageOutputSidecars(plan);
            if (staged != null) { status = "Plane cut stopped before writing: the letters and marks could not be written beside the output (" + staged + "). Nothing was written."; return; }
            PublishWorkshopOutput(original, bytes, unseenWarning, plan);
            WriteMarksSidecar(srcFile);
            string keptNote = CommitOutputSidecars(plan, out string sidecarFailure);
            if (sidecarFailure != null) { status = "Plane cut wrote the output, but " + sidecarFailure + "\n" + outGlb; return; }
            status = $"Plane cut done: {result.Details.FirstOrDefault()}{(deletedLine != null ? " " + deletedLine + "." : "")}{keptNote}\n{outGlb}\nNext: open it in the Vehicle Lab — or cut again by pointing Source GLB at this output and re-Probing (your ⊕ letters travel with it).";
        }
        catch (Exception e) { status = "Plane cut failed (source untouched): " + e.Message; Debug.LogException(e); }
        finally { EditorUtility.ClearProgressBar(); }
    }

    // Click a row → tint that part's renderer yellow and frame it with context (the Vehicle Lab mechanism, matched by
    // node index since the preview is built per node).
    // FLAT-SURFACE FILTER (the Vehicle Lab's, verbatim in spirit): the share of a part's surface area lying within 30° of
    // level, measured on the PREVIEW meshes (glTF +Y is up, so world +Y is 'level'; the geometric triangle normal is
    // used — no reliance on authored normals). Cached once per preview instance; a part the preview doesn't carry (or
    // any state before a probe) PASSES the filter — a filter never hides what it cannot measure.
    bool FlatOk(Row x)
    {
        if (minFlatPct <= 0f) return true;
        BuildFlatShareIFN();
        if (flatShare == null || !flatShare.TryGetValue(x.nodeIndex, out float s)) return true;
        return s * 100f >= minFlatPct;
    }
    void BuildFlatShareIFN()
    {
        if (inst == null) { flatShare = null; flatShareFor = null; return; }
        if (flatShare != null && flatShareFor == inst) return;
        flatShare = new Dictionary<int, float>();
        foreach (var kv in previewByNode)
        {
            var mf = kv.Value != null ? kv.Value.GetComponent<MeshFilter>() : null;
            if (mf == null || mf.sharedMesh == null) continue;
            var m = mf.sharedMesh; var l2w = mf.transform.localToWorldMatrix;
            var v = m.vertices; var t = m.triangles;
            double a0 = 0, af = 0;
            for (int i = 0; i < t.Length; i += 3)
            {
                Vector3 p0 = l2w.MultiplyPoint3x4(v[t[i]]), p1 = l2w.MultiplyPoint3x4(v[t[i + 1]]), p2 = l2w.MultiplyPoint3x4(v[t[i + 2]]);
                Vector3 c = Vector3.Cross(p1 - p0, p2 - p0);
                float a2 = c.magnitude;
                if (a2 <= 0f) continue;
                a0 += a2;
                if (Mathf.Abs(c.y) / a2 >= 0.866f) af += a2;   // cos 30° — the facing cut's default tilt
            }
            if (a0 > 0) flatShare[kv.Key] = (float)(af / a0);
        }
        flatShareFor = inst;
    }

    void SelectRow(Row row)
    {
        if (highlightedRenderers != null)
            for (int i = 0; i < highlightedRenderers.Count; i++)
                try { if (highlightedRenderers[i] != null) highlightedRenderers[i].sharedMaterials = highlightedOriginals[i]; } catch { }
        highlightedRenderers = null; highlightedOriginals = null;
        selectedRow = row?.node ?? "";
        boundsValid = false;
        previewPan = Vector2.zero;
        if (inst == null || row == null) { UpdatePreviewVisibility(); return; }
        // by NODE INDEX (2026-09-19): the preview is built from the GLB one object per node, so a row lights exactly its
        // own part — the old name match lit every namesake, all 113 of them on a file that names every node "Material2"
        if (!previewByNode.TryGetValue(row.nodeIndex, out Renderer hit) || hit == null)
        { UpdatePreviewVisibility(); return; }   // a part the extractor refused: nothing to light
        var hits = new List<Renderer> { hit };
        if (highlightMat == null)
        {
            // Selection must reveal inward-facing source plates too: fusion may repair their winding,
            // but the user needs to identify them before fusing. Keep ordinary preview materials unchanged.
            var sh = Shader.Find("Hidden/HAF/WorkshopHighlight") ?? Shader.Find("Unlit/Color") ?? Shader.Find("Standard");
            highlightMat = new Material(sh) { color = new Color(1f, 0.85f, 0.1f), hideFlags = HideFlags.HideAndDontSave };
        }
        highlightedRenderers = hits;
        highlightedOriginals = hits.Select(r => r.sharedMaterials).ToList();
        Bounds b = hits[0].bounds;
        foreach (var r in hits)
        {
            r.sharedMaterials = Enumerable.Repeat(highlightMat, r.sharedMaterials.Length).ToArray();
            b.Encapsulate(r.bounds);
        }
        UpdatePreviewVisibility();
        bounds = b; bounds.Expand(bounds.size.magnitude * 0.6f + 0.1f); boundsValid = true;
        Repaint();
    }

    void HandlePreviewInput(Rect rect)
    {
        var e = Event.current;
        if (!rect.Contains(e.mousePosition)) return;
        if (e.type == EventType.ScrollWheel) { zoom = Mathf.Clamp(zoom * Mathf.Pow(1.12f, e.delta.y > 0 ? 1f : -1f), 0.1f, 50f); e.Use(); Repaint(); }   // 0.1 = camera at a fifth of the radius (was 0.2; user 2026-09-16: "double the maximum zoom-in" to judge plating up close)
        else if (e.type == EventType.MouseDrag && e.button == 0) { orbit += new Vector2(e.delta.x, -e.delta.y) * 0.7f; orbit.y = Mathf.Clamp(orbit.y, -89f, 89f); e.Use(); Repaint(); }
        else if (e.type == EventType.MouseDrag && (e.button == 1 || e.button == 2)) { previewPan += new Vector2(-e.delta.x, e.delta.y) * 0.0035f; e.Use(); Repaint(); }
    }

    void RenderPreview(Rect rect)
    {
        if (pru == null || (inst == null && !CutModeActive)) return;
        UpdatePreviewVisibility();
        if (!boundsValid)
        {
            if (CutModeActive)
            {
                bounds = cutMesh.bounds;   // cutGO sits at the identity, so mesh bounds ARE world bounds
                boundsValid = true;
                fullRadius = bounds.extents.magnitude;
            }
            else
            {
                bool first = true;
                foreach (var r in inst.GetComponentsInChildren<Renderer>())
                { if (r == null || !r.enabled) continue; if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds); }
                boundsValid = !first;
                if (boundsValid) fullRadius = bounds.extents.magnitude;
            }
        }
        if (!boundsValid) return;
        pru.BeginPreview(rect, GUIStyle.none);
        var cam = pru.camera;
        float radius = Mathf.Max(bounds.extents.magnitude, 0.1f);
        float dist = radius * 2f * zoom;
        var rot = Quaternion.Euler(-orbit.y, orbit.x, 0f);
        var lookAt = bounds.center + rot * new Vector3(previewPan.x, previewPan.y, 0f) * dist;
        cam.transform.position = lookAt + rot * (Vector3.back * dist);
        cam.transform.rotation = Quaternion.LookRotation(lookAt - cam.transform.position);
        cam.nearClipPlane = 0.01f; cam.farClipPlane = dist + Mathf.Max(radius, fullRadius) * 4f; cam.fieldOfView = 30f;
        pru.lights[0].intensity = 1.3f;
        pru.lights[0].transform.rotation = Quaternion.Euler(45f, 45f, 0f);
        if (pru.lights.Length > 1) pru.lights[1].intensity = 0.6f;
        pru.ambientColor = new Color(0.3f, 0.3f, 0.3f);
        cam.Render();
        GUI.DrawTexture(rect, pru.EndPreview(), ScaleMode.StretchToFill, false);
    }

    // THE GROUPINGS PERSIST beside the source GLB as `<source>.fuse.txt` — a header line, then `<letter>|<node
    // index>|<part name>` per line in row order (the first name of a group names the fused part). Written by every
    // successful Fuse, read when a file is first loaded into the window. Name AND index: the file stays
    // human-editable and survives a re-export that keeps names, while two parts with one name are told apart
    // (WorkshopRules.ResolveFuseSidecar — a name alone marked every namesake, review of 82088d4; the name is LAST
    // since 2026-09-16 so a '|' inside it is never mistaken for a field). Also written on demand by "Save groups".
    static string FuseSidecarPath(string glb) => string.IsNullOrEmpty(glb) ? null : glb + ".fuse.txt";
    // THE MARKS SIDECAR (2026-09-18, user: "how is the delete state persisted?" after marking 144 chain links): the Split
    // checks and the deletion marks, next to the source as <glb>.marks.txt — the fuse sidecar's format with S (split) and
    // X (delete) for letters, so the same resolver reads it by node index and name. Written by Save marks and by every
    // Split, Plane cut and Fuse; read at the first Probe of a file (a re-Probe keeps the marks in memory, as the Fuser
    // keeps its letters). Both windows read and write it: a deletion marked in the Fuser reaches the Splitter.
    // UNIQUE NAMES FIRST (2026-09-25, user: "give all parts that are not unique a unique name so that any part split up
    // or torn up will remain unique"): the file is read with every duplicate part name made unique - Material2,
    // Material2_2, Material2_3 ... in node order - so the list shows those names, the marks and letters are kept
    // under them, and every child a Split, Tear or Fuse makes takes its name from them. The source file on disk is
    // never touched; node indices do not change.
    static byte[] UniqueBytes(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        var un = GlbDisconnectedParts.UniqueNodeNames(bytes);
        return un.Changed ? un.Bytes : bytes;
    }
    static string MarksSidecarPath(string glb) => string.IsNullOrEmpty(glb) ? null : glb + ".marks.txt";
    // The head of a sidecar being rewritten in place: the version line, and the "#from" the file already carried.
    // Neither window knows what produced the file it has open, and dropping the line on an ordinary Save would leave
    // the next re-cut to judge the sidecar on name overlap alone (outside review of PR #99, second round).
    static IEnumerable<string> SidecarHead(string path)
    {
        string from = "";
        try { if (File.Exists(path)) from = WorkshopRules.SidecarFromKept(File.ReadAllLines(path)); } catch { }
        return from.Length > 0 ? new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromPrefix + from } : new[] { WorkshopRules.SidecarHeader };
    }
    // …and what an overwrite of it would take with it (WorkshopRules.OverwriteWarning): the sidecars beside a file
    // belong to THAT file's parts, so a new output at the same path cannot keep them
    // how many entries a sidecar holds (its comment lines are not entries) — for the hints above, a few KB read
    static int SidecarEntries(string path)
    {
        try { return path != null && File.Exists(path) ? File.ReadAllLines(path).Count(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal)) : 0; }
        catch { return 0; }
    }
    static string OverwriteWarning(string glb, bool fuse = false)
    {
        int Lines(string p) { try { return p != null && File.Exists(p) ? File.ReadAllLines(p).Count(l => !string.IsNullOrWhiteSpace(l) && !l.StartsWith("#", StringComparison.Ordinal)) : 0; } catch { return 0; } }
        return WorkshopRules.OverwriteWarning(glb, fuse ? 0 : Lines(MarksSidecarPath(glb)), Lines(FuseSidecarPath(glb)), fuse);
    }
    void WriteMarksSidecar(string glb)
    {
        try
        {
            string path = MarksSidecarPath(glb); if (path == null) return;
            var lines = rows.Where(r => (r.split || r.tear || r.delete) && !string.IsNullOrEmpty(r.node)).Select(r => WorkshopRules.SidecarLine(r.delete ? "X" : r.tear ? "T" : "S", r.node, r.nodeIndex)).ToArray();
            if (lines.Length == 0) { if (File.Exists(path)) File.Delete(path); return; }
            File.WriteAllLines(path, SidecarHead(path).Concat(lines));
        }
        catch (Exception e) { Debug.LogWarning("[Workshop] could not write the marks sidecar: " + e.Message); }
    }
    int ApplyMarksSidecar(List<Row> target, out int refused)
    {
        refused = 0;
        try
        {
            string path = MarksSidecarPath(srcFile);
            if (path == null || !File.Exists(path)) return 0;
            var problems = new List<string>();
            var marks = WorkshopRules.ResolveFuseSidecar(WorkshopRules.MigrateSidecarNames(File.ReadAllLines(path), target.Select(r => (r.nodeIndex, r.fileName, r.node)).ToList(), problems), target.Select(r => new KeyValuePair<int, string>(r.nodeIndex, r.node)).ToList(), problems);
            int applied = 0;
            foreach (var r in target)
            {
                if (!marks.TryGetValue(r.nodeIndex, out string mark)) continue;
                if (mark == "X") { r.delete = true; r.split = false; r.tear = false; r.fuse = ""; applied++; }
                else if (mark == "S" && r.islands > 1 && r.blocked == null) { r.split = true; r.tear = false; r.delete = false; applied++; }
                else if (mark == "T" && r.blocked == null) { r.tear = true; r.split = false; r.delete = false; applied++; }
            }
            if (applied > 0)
            {
                // A saved Delete mark can remove the last member of a group loaded from the grouping sidecar.
                var lettersInUse = new HashSet<string>(target.Select(r => r.fuse), StringComparer.Ordinal);
                zfightGroups.RemoveAll(letter => !lettersInUse.Contains(letter));
                unseenGroups.RemoveAll(letter => !lettersInUse.Contains(letter));
            }
            foreach (string q in problems) Debug.LogWarning("[Workshop] marks sidecar: " + q);
            refused = problems.Count;
            return applied;
        }
        catch (Exception e) { Debug.LogWarning("[Workshop] could not read the marks sidecar: " + e.Message); return 0; }
    }
    void WriteFuseSidecar(string glb)
    {
        try
        {
            string path = FuseSidecarPath(glb); if (path == null) return;
            var lines = rows.Where(r => !string.IsNullOrEmpty(r.fuse) && !string.IsNullOrEmpty(r.node)).Select(r => WorkshopRules.SidecarLine(r.fuse, r.node, r.nodeIndex)).ToArray();
            if (lines.Length == 0) { if (File.Exists(path)) File.Delete(path); return; }
            // v2: header, then #name|letter|name for the named groups in use, #opt lines, then letter|index|name (the name last, so a '|' in it is nothing to guess)
            File.WriteAllLines(path, WorkshopRules.GroupsSidecarLines(SidecarHead(path), lines, GroupName, zfightGroups.Contains, unseenGroups.Contains));
        }
        catch (Exception e) { Debug.LogWarning("[Workshop] could not write the fuse groupings sidecar: " + e.Message); }
    }
    // THE SIDECARS FOR A SPLIT OR CUT OUTPUT, from ONE parse: the ⊕ letters and the Split/Tear/Delete checks of the
    // rows in memory, each passed down to the new _Part_NNN / _CutA children (the split parent is meshless there and
    // would resolve to nothing — review of 0097bd5). The marks joined the letters on 2026-09-26 (user: "when I cut up
    // a part I end up losing all configurations on it"); they were written by a second method that re-read the output
    // and re-analysed its geometry a few lines after this one had (review of PR #94 — seconds on a 36 MB ship, and
    // every byte of it read twice). The output is read once here and the source once, and both files come out of the
    // same tables.
    // PLANNED BEFORE THE OUTPUT IS WRITTEN, COMMITTED AFTER (outside review of PR #99, fourth round): the question
    // "keep what fits, or replace?" used to arrive after the new GLB had already overwritten the old one, with no way
    // to say "neither, stop" - so a user facing uncertain matches could neither stop the overwrite nor get the old
    // output back. Both cuts now hold their result in memory, ask first, and write nothing at all on Cancel.
    sealed class SidecarPlan { public string LettersPath, MarksPath; public string[] Letters, Marks; public int Kept, Orphans; public readonly HashSet<int> UnsettledNodes = new HashSet<int>(); public bool ByGeometry; public string Error; }   // Error set = the plan could not be made, and the caller must write NOTHING

    // null = the user cancelled: the caller writes NOTHING. `settings` is what decided the pieces (WorkshopRules.SplitSettings /
    // CutSettings) - part of the identity, because the same source cut differently makes different pieces under the same names.
    SidecarPlan PlanOutputSidecars(byte[] outBytes, string outputGlb, string settings)
    {
        var plan = new SidecarPlan();
        try
        {
            string lettersPath = FuseSidecarPath(outputGlb), marksPath = MarksSidecarPath(outputGlb);
            var letters = rows.Where(r => !string.IsNullOrEmpty(r.fuse)).ToDictionary(r => r.nodeIndex, r => r.fuse);
            var codes = rows.Where(r => r.split || r.tear || r.delete).ToDictionary(r => r.nodeIndex, r => r.delete ? "X" : r.tear ? "T" : "S");
            plan.LettersPath = lettersPath; plan.MarksPath = marksPath;
            var parts = GlbDisconnectedParts.Analyze(outBytes);
            // every node's parent (the split parent is meshless, so the analyzer does not list it — read the hierarchy directly)
            var table = GlbDisconnectedParts.NodeParents(outBytes);
            byte[] srcBytes = File.ReadAllBytes(srcFile);
            int firstNewNode = GlbDisconnectedParts.NodeParents(srcBytes).Count;   // the operation only appends: nodes past the source's count are the ones it created
            var meshNodes = new HashSet<int>(parts.Select(q => q.NodeIndex));
            var nameOf = parts.ToDictionary(q => q.NodeIndex, q => q.NodeName);
            // the output's own parts, for reading a sidecar that is already lying beside it (below)
            var outTriples = parts.Select(q => (q.NodeIndex, q.NodeName, q.NodeName)).ToList();
            var outPairs = parts.Select(q => new KeyValuePair<int, string>(q.NodeIndex, q.NodeName)).ToList();
            int keptTotal = 0;
            // WHAT IS ALREADY THERE WINS (2026-09-27, user: "when I split salegs_revenge.glb and then probe it in the
            // fusion, none of my previous configuration seem to have survived"). The sidecars handed DOWN from the
            // source were written over the ones already beside the output, and a source with none of its own deleted
            // them outright: re-splitting the original over an existing split wiped 345 group letters and 564 deletion
            // marks made on that split, because the original carries no groups at all. The two are not the same work.
            // A Splitter's marks say WHICH PARTS TO CUT; the letters and marks beside the output are what was decided
            // about the PIECES, in the Fuser, afterwards. A re-cut of the same source reproduces the same pieces under
            // the same names, so that work still fits: it is read back against the new output (by name, the resolver
            // the Probe uses) and kept, and what comes down from the source only fills the parts it does not name.
            string sourceName = Path.GetFileName(srcFile ?? "");
            string sourceIdentity = WorkshopRules.SourceIdentity(srcBytes, settings);   // the bytes are the model, the settings are the pieces (WorkshopRules.SourceIdentity)
            // WHAT ALREADY LIES BESIDE THE OUTPUT, read and judged before anything is written: proven this source's
            // (kept), nothing that names a part (ignored), or neither — and "neither" is a question, asked ONCE for
            // both files with the real counts in front of the user, never a threshold guessed for them (review of PR
            // #99, third round: a 50 % rule threw out four valid decisions of ten one way and let generic names
            // through the other).
            // BY GEOMETRY, WHILE THE OLD OUTPUT IS STILL ON DISK (2026-11-26, user: after lowering "Merge closer than"
            // and splitting again, the kept groups "often classified parts that just had the same name wrong"). The
            // pieces are numbered in island order, so another merge distance - or one more part checked - hands every
            // _Part_NNN name to different geometry, and "keep what fits" by name put the old letters on it. The old
            // output is still there when this runs (nothing is written before the plan), and its sidecars describe
            // ITS nodes: they are resolved against it, and each new piece takes what its own triangles had there
            // (GlbDisconnectedParts.TraceOrigins / Carry), and nothing is asked. What the trace cannot settle is said,
            // never dropped in silence (review of PR #324): a node it cannot read as triangles (lines, Draco) is handed
            // on by index and name; a saved value whose geometry reached no new piece is counted in the status; and
            // when NO saved value of a file found its geometry (a model moved or re-exported), that file goes back to
            // the by-name reading below and its Keep/Replace question. Only the X (Delete) marks travel:
            // Split and Tear are the source's checks handed down, and carrying them would re-check a part the user
            // had just unchecked in the source.
            GlbDisconnectedParts.Trace trace = null;
            List<(int, string, string)> oldTriples = null; List<KeyValuePair<int, string>> oldPairs = null;
            if (new[] { lettersPath, marksPath }.Any(p => p != null && File.Exists(p)) && File.Exists(outputGlb))
                try
                {
                    byte[] oldBytes = File.ReadAllBytes(outputGlb);
                    var oldParts = GlbDisconnectedParts.Analyze(oldBytes);
                    var traced = GlbDisconnectedParts.TraceOrigins(oldBytes, outBytes);
                    oldTriples = oldParts.Select(q => (q.NodeIndex, q.NodeName, q.NodeName)).ToList();
                    oldPairs = oldParts.Select(q => new KeyValuePair<int, string>(q.NodeIndex, q.NodeName)).ToList();
                    trace = traced;
                }
                catch (Exception e) { Debug.LogWarning("[Workshop] the output being replaced could not be read (" + e.Message + "): what is saved beside it is matched by part name instead."); trace = null; }
            var found = new Dictionary<string, (string[] had, Dictionary<int, string> was, int entries, WorkshopRules.SidecarFit fit)>();
            foreach (string path in new[] { lettersPath, marksPath })
            {
                if (path == null || !File.Exists(path)) continue;
                var problems = new List<string>();
                string[] had = File.ReadAllLines(path);
                bool marks = path == marksPath;
                int entries = WorkshopRules.CountSavedOutputEntries(had, marks);
                string which = marks ? "Delete marks" : "groupings";
                bool byGeometry = false;
                bool geometryUnmatched = false;
                if (trace != null)
                {
                    var geoProblems = new List<string>();
                    var wasOld = WorkshopRules.ResolveFuseSidecar(WorkshopRules.MigrateSidecarNames(had, oldTriples, geoProblems), oldPairs, geoProblems);
                    if (marks)
                    {
                        int all = wasOld.Count;
                        wasOld = WorkshopRules.OnlyDeleteMarks(wasOld);
                        int checksLeft = all - wasOld.Count;
                        if (checksLeft > 0) Debug.Log($"[Workshop] {checksLeft} Split/Tear mark(s) beside the old output were not carried: the source's checks decide those.");
                    }
                    var carry = GlbDisconnectedParts.Carry(trace, wasOld, oldPairs.ToDictionary(kv => kv.Key, kv => kv.Value), outPairs.ToDictionary(kv => kv.Key, kv => kv.Value));
                    geometryUnmatched = carry.FoundNothing || (entries > 0 && wasOld.Count == 0);
                    if (geometryUnmatched)
                        Debug.LogWarning($"[Workshop] could not trace the saved {which} beside '{Path.GetFileName(path)}' to the new output. Review the part name matches before replacing it.");
                    else
                    {
                        byGeometry = true;
                        found[path] = (had, carry.Values, entries, WorkshopRules.SidecarFit.Same);
                        plan.UnsettledNodes.UnionWith(carry.ConflictNodes);
                        plan.Orphans += carry.Orphans;
                        foreach (string q in carry.Conflicts) Debug.LogWarning("[Workshop] the output's own " + which + ": " + q);
                        if (carry.Orphans > 0) Debug.LogWarning($"[Workshop] {carry.Orphans} saved {which} beside '{Path.GetFileName(path)}' named geometry the new output no longer has: not carried.");
                        if (carry.ByName > 0) Debug.Log($"[Workshop] {carry.ByName} saved {which} on parts that are not triangles (lines, points) carried by index and name.");
                    }
                    problems.AddRange(geoProblems);
                }
                if (!byGeometry)
                {
                    var was = WorkshopRules.ResolveFuseSidecar(WorkshopRules.MigrateSidecarNames(had, outTriples, problems), outPairs, problems);
                    if (marks) was = WorkshopRules.OnlyDeleteMarks(was);
                    found[path] = (had, was, entries, WorkshopRules.JudgeSidecar(WorkshopRules.ParseSidecarFrom(had), sourceIdentity, entries, was.Count, geometryUnmatched));
                }
                else plan.ByGeometry = true;
                foreach (string q in problems) Debug.LogWarning("[Workshop] the output's own " + which + " sidecar: " + q);
            }
            bool keepUnknown = false;
            if (found.Values.Any(f => f.fit == WorkshopRules.SidecarFit.Unknown))
            {
                found.TryGetValue(lettersPath ?? "", out var L); found.TryGetValue(marksPath ?? "", out var K);
                if (L.fit != WorkshopRules.SidecarFit.Unknown) L = default;
                if (K.fit != WorkshopRules.SidecarFit.Unknown) K = default;
                string stated = L.had != null ? WorkshopRules.ParseSidecarFrom(L.had) : K.had != null ? WorkshopRules.ParseSidecarFrom(K.had) : "";
                EditorUtility.ClearProgressBar();   // a question under a progress bar reads as a hang
                int choice = EditorUtility.DisplayDialogComplex("Saved work beside the output",
                    WorkshopRules.KeepOrReplaceQuestion(stated, sourceName, L.entries, L.was?.Count ?? 0, K.entries, K.was?.Count ?? 0) + "\n\nCancel writes nothing: the output on disk and the work beside it stay as they are.",
                    "Keep what fits", "Cancel", "Replace");   // 0 keep, 1 cancel, 2 replace
                if (choice == 1) return null;
                keepUnknown = choice == 0;
            }
            string[] Compose(string path, IDictionary<int, string> source, bool withGroupNames)   // null = nothing to write (the file goes)
            {
                if (path == null) return null;
                var merged = new Dictionary<int, string>();
                var oldNames = new Dictionary<string, string>(StringComparer.Ordinal);
                Dictionary<string, HashSet<string>> oldOptions = null;   // the ticks the old output sidecar held, for the letters it carries over
                var keptLetters = new HashSet<string>(StringComparer.Ordinal);   // the letters this sidecar actually carried over
                if (found.TryGetValue(path, out var f))
                {
                    if (f.fit == WorkshopRules.SidecarFit.Same || (f.fit == WorkshopRules.SidecarFit.Unknown && keepUnknown))
                    {
                        foreach (var kv in f.was) merged[kv.Key] = kv.Value;
                        foreach (string l in f.was.Values) if (!string.IsNullOrEmpty(l)) keptLetters.Add(l);
                        if (withGroupNames) { oldNames = WorkshopRules.ParseGroupNames(f.had); oldOptions = WorkshopRules.ParseGroupOptions(f.had); }
                        keptTotal += merged.Count;
                    }
                    else if (f.entries > 0)
                        Debug.LogWarning($"[Workshop] the {(withGroupNames ? "groupings" : "marks")} beside '{Path.GetFileName(path)}' ({f.entries} entr(ies), {f.was.Count} naming a part of this output) were replaced by what the source hands down" + (f.fit == WorkshopRules.SidecarFit.Unknown ? " — your call in the dialog." : "."));
                }
                foreach (var kv in WorkshopRules.TransferLetters(source, table, meshNodes, firstNewNode))
                    if (!merged.ContainsKey(kv.Key)) merged[kv.Key] = kv.Value;   // the source's, only where the output had nothing to say
                var lines = merged.OrderBy(kv => kv.Key).Where(kv => nameOf.ContainsKey(kv.Key)).Select(kv => WorkshopRules.SidecarLine(kv.Value, nameOf[kv.Key], kv.Key)).ToArray();
                if (lines.Length == 0) return null;
                // the KEPT group's own name stands (outside review of PR #99, P2): the window's name is the SOURCE's
                // name for that letter, and the output's group A is not the source's group A — a group renamed after
                // the split would have had that renaming replaced on every re-cut. Only the letters that actually
                // SURVIVED keep the old name, too: loading every old #name line meant an old A with no surviving part
                // handed its name to a brand-new A the source had just contributed (same review, second round).
                string NameFor(string letter) => keptLetters.Contains(letter) && oldNames.TryGetValue(letter, out string nm) && nm.Length > 0 ? nm : GroupName(letter);
                // the ticks follow the same rule as the names: a kept letter keeps the old output's tick, a letter the
                // source hands down takes the window's
                bool Ticked(string letter, string option, List<string> window) => keptLetters.Contains(letter) && oldOptions != null ? oldOptions[option].Contains(letter) : window.Contains(letter);
                var head = new[] { WorkshopRules.SidecarHeader, WorkshopRules.SidecarFromLine(sourceName, sourceIdentity) }.Concat(withGroupNames
                    ? merged.Values.Where(l => !string.IsNullOrEmpty(l)).Distinct().OrderBy(l => l).Where(l => NameFor(l).Length > 0).Select(l => WorkshopRules.GroupNameLine(l, NameFor(l)))
                        .Concat(WorkshopRules.GroupOptionLines(merged.Values, l => Ticked(l, WorkshopRules.OptZfight, zfightGroups), l => Ticked(l, WorkshopRules.OptUnseen, unseenGroups)))
                    : Enumerable.Empty<string>());
                return head.Concat(lines).ToArray();
            }
            plan.Letters = Compose(lettersPath, letters, true);
            plan.Marks = Compose(marksPath, codes, false);
            plan.Kept = keptTotal;
        }
        catch (Exception e)
        {
            // NOT a success (outside review of PR #99, fifth round): writing the output anyway would leave the OLD
            // sidecars beside a NEW file, whose node indices they no longer describe - the very bug this PR opened
            // with. The caller stops before the write, and says why.
            Debug.LogException(e); plan.Error = e.Message;
        }
        return plan;
    }

    // STAGED BEFORE THE OUTPUT, MOVED INTO PLACE AFTER (outside review of PR #99, sixth round): a sidecar that could
    // not be written after the GLB had been - read-only, say - left the OLD sidecar beside the NEW file and the
    // caller reporting success. So every sidecar is first written to <path>.new, which proves the folder writable and
    // catches a read-only target before a byte of the output is on disk; the output is written; then each staged
    // file takes its place. Should that last step still fail, the stale sidecar is removed so nothing describes the
    // replaced file's nodes, and the caller reports a FAILURE, never "Kept …".
    static string Staged(string path) => path + ".new";

    void PublishWorkshopOutput(byte[] original, byte[] bytes, GlbDisconnectedParts.UnseenWarning prior,
        SidecarPlan plan = null, GlbDisconnectedParts.UnseenResult pruned = null, IReadOnlyDictionary<int, int> fusedInto = null)
    {
        try
        {
            var warning = GlbDisconnectedParts.CarryUnseenWarning(original, bytes, prior, pruned, fusedInto);
            if (warning != null)
            {
                GlbDisconnectedParts.WriteUnseenOutput(outGlb, bytes, warning);
                return;
            }
            File.WriteAllBytes(outGlb, bytes);
            try { File.Delete(GlbDisconnectedParts.UnseenSidecarPath(outGlb)); }
            catch (Exception e) { Debug.LogWarning("[Workshop] could not remove the old unseen-faces list: " + e.Message); }
        }
        catch
        {
            if (plan != null)
                foreach (var staged in new[] { (plan.LettersPath, plan.Letters), (plan.MarksPath, plan.Marks) })
                    if (staged.Item1 != null && staged.Item2 != null)
                        try { File.Delete(Staged(staged.Item1)); } catch { }
            throw;
        }
    }

    string StageOutputSidecars(SidecarPlan plan)   // null = staged; else why not, with nothing written
    {
        if (plan == null || plan.Error != null) return plan?.Error ?? "no plan";
        var done = new List<string>();
        try
        {
            foreach (var pair in new[] { (plan.LettersPath, plan.Letters), (plan.MarksPath, plan.Marks) })
            {
                if (pair.Item1 == null) continue;
                if (File.Exists(pair.Item1) && (File.GetAttributes(pair.Item1) & FileAttributes.ReadOnly) != 0)
                    throw new IOException(Path.GetFileName(pair.Item1) + " is read-only and could be neither replaced nor removed");
                if (pair.Item2 == null) continue;   // nothing to write: the file goes at commit, and it is writable
                File.WriteAllLines(Staged(pair.Item1), pair.Item2); done.Add(Staged(pair.Item1));
            }
            return null;
        }
        catch (Exception e)
        {
            foreach (string t in done) try { File.Delete(t); } catch { }
            return e.Message;
        }
    }

    // the staged plan, moved into place once the output itself is on disk; returns the caller's status note, and a
    // failure the caller MUST report as one
    string CommitOutputSidecars(SidecarPlan plan, out string failure)
    {
        failure = null;
        if (plan == null || plan.Error != null) return "";
        var stale = new List<string>();
        foreach (var pair in new[] { (plan.LettersPath, plan.Letters), (plan.MarksPath, plan.Marks) })
        {
            if (pair.Item1 == null) continue;
            try
            {
                if (pair.Item2 == null) { if (File.Exists(pair.Item1)) File.Delete(pair.Item1); }
                else { File.Copy(Staged(pair.Item1), pair.Item1, true); File.Delete(Staged(pair.Item1)); }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                try { File.Delete(Staged(pair.Item1)); } catch { }
                bool removed = true; try { if (File.Exists(pair.Item1)) File.Delete(pair.Item1); } catch { removed = false; }
                stale.Add(Path.GetFileName(pair.Item1) + " (" + e.Message + (removed ? "; the old one was removed, so nothing stale describes the new file" : "; the OLD one is still there and describes the REPLACED file - do not trust its marks") + ")");
            }
        }
        if (stale.Count > 0) { failure = "its sidecars could not be written: " + string.Join("; ", stale) + ". Mark the output again before fusing it."; return ""; }
        if (plan.ByGeometry)
            return (plan.Kept > 0 ? $" Carried saved letters/marks to {plan.Kept} piece(s), matched by geometry: each piece took what its own triangles had in the output this replaced, whatever it is called now." : "")
                 + (plan.UnsettledNodes.Count > 0 ? $" {plan.UnsettledNodes.Count} piece(s) mix old pieces marked differently (or old and new geometry): their old value was not carried, they have only what the source hands down — the console names them." : "")
                 + (plan.Orphans > 0 ? $" {plan.Orphans} saved letter(s)/mark(s) named geometry the new output no longer has and were dropped." : "");
        return plan.Kept > 0 ? $" Kept {plan.Kept} letter(s)/mark(s) already saved beside the output — the same source cut the same way makes the same pieces, so what was decided about them still fits." : "";
    }
    // Marks `target` from the sidecar; returns how many rows got a letter, `refused` = lines that fit no single row
    // (each already logged as a warning). Rows the file does not mention are left as they are.
    int ApplyFuseSidecar(List<Row> target, out int refused)
    {
        refused = 0;
        try
        {
            string path = FuseSidecarPath(srcFile);
            if (path == null || !File.Exists(path)) return 0;
            var problems = new List<string>();
            string[] had = File.ReadAllLines(path);
            var letters = WorkshopRules.ResolveFuseSidecar(WorkshopRules.MigrateSidecarNames(had, target.Select(r => (r.nodeIndex, r.fileName, r.node)).ToList(), problems), target.Select(r => new KeyValuePair<int, string>(r.nodeIndex, r.node)).ToList(), problems);
            var options = WorkshopRules.ParseGroupOptions(had);
            foreach (var kv in WorkshopRules.ParseGroupNames(had)) SetGroupName(kv.Key, kv.Value);
            foreach (var r in target)
            {
                if (!letters.TryGetValue(r.nodeIndex, out string letter)) continue;
                r.fuse = letter;
                if (Fusing) r.delete = false;   // the restored letter replaces the row's unsaved Delete mark
            }
            // Only a group that restored a saved row can restore its options. Load groups leaves other row
            // assignments in place, and one of those groups might reuse the letter of an unmatched saved group.
            var restored = new HashSet<string>(letters.Values, StringComparer.Ordinal);
            zfightGroups = options[WorkshopRules.OptZfight].Where(restored.Contains).OrderBy(l => l, StringComparer.Ordinal).ToList();
            unseenGroups = options[WorkshopRules.OptUnseen].Where(restored.Contains).OrderBy(l => l, StringComparer.Ordinal).ToList();
            foreach (string p in problems) Debug.LogWarning("[Workshop] fuse groupings sidecar: " + p);
            refused = problems.Count;
            return letters.Count;
        }
        catch (Exception e) { Debug.LogWarning("[Workshop] could not read the fuse groupings sidecar: " + e.Message); return 0; }
    }

    void AssignFuseGroup(Row row, string letter)
    {
        string previous = row.fuse;
        row.fuse = letter;
        // An emptied letter can be reused for a different group, which must start with repair off.
        // Both ticks: the unseen one is saved with the groups now, so a stale one would reach the sidecar.
        if (previous != letter && !string.IsNullOrEmpty(previous) && !rows.Any(part => part.fuse == previous))
        {
            zfightGroups.Remove(previous);
            unseenGroups.Remove(previous);
        }
    }

    (int groups, int marks, int refusedGroups, int refusedMarks) LoadSavedGroups()
    {
        int groups = ApplyFuseSidecar(rows, out int refusedGroups);
        int marks = ApplyMarksSidecar(rows, out int refusedMarks);
        return (groups, marks, refusedGroups, refusedMarks);
    }

    // Every ⊕ group becomes its own shell, chained through one in-memory GLB: FuseNodes never removes or reorders
    // nodes (fused sources only lose their mesh; the fused part is appended), so group B's node indices stay valid
    // in group A's output. One write at the end; the source file is never touched.
    // (The 2026-09-16 Generate — fuse AND split in one output — went with the two-window split of 2026-09-18: the
    // Splitter's checks and the Fuser's letters no longer live in one window. Chain the outputs; the letters travel.)
    void FuseMarked()
    {
        const string verb = "Fuse";
        if (!RowsDescribeTheFile(verb)) return;
        try { GlbDisconnectedParts.GuardPaths(srcFile, outGlb); }   // the file entry points refuse output == source; this path writes the bytes itself, so it asks the same guard
        catch (Exception e) { status = verb + " refused (source untouched): " + e.Message; return; }
        if (File.Exists(outGlb) && !EditorUtility.DisplayDialog("Overwrite existing file?", OverwriteWarning(outGlb, fuse: true), "Overwrite", "Cancel")) return;
        try
        {
            var groups = rows.Where(r => !string.IsNullOrEmpty(r.fuse)).GroupBy(r => r.fuse).OrderBy(g => g.Key).ToList();
            byte[] original = File.ReadAllBytes(srcFile);
            var priorWarning = GlbDisconnectedParts.ReadUnseenWarning(srcFile, original);
            var renamed = GlbDisconnectedParts.UniqueNodeNames(original);
            byte[] bytes = renamed.Changed ? renamed.Bytes : original;   // the names the rows were probed with
            if (priorWarning == null) original = null;
            var fusedInto = new Dictionary<int, int>();
            var lines = new List<string>(); int done = 0;
            var report = new List<WorkshopRules.FuseGroupReport>();   // the evidence goes to a file, not the status box (711 parts in six groups made the status unreadable — user 2026-09-16)
            List<GlbDisconnectedParts.Result> results = null;   // one per group, in letter order; the output sidecar below names each shell from them
            if (groups.Count > 0)
            {
                // every group planned AT ONCE on the thread pool against the same source, applied in letter order into one
                // output (2026-09-18, user: "can't we process it in parallel?" — 19 groups took 3½ minutes chained); the
                // fused parts are appended in the same order chaining would, so node indices and names come out the same
                // the group letter leads the fused part's name — "Fused_B_Object_54" — so the Lab's list shows at a glance which
                // group a shell came from and the fused parts sort together (user 2026-09-17)
                var jobs = groups.Select(g => new GlbDisconnectedParts.FuseJob { NodeIndices = g.Select(r => r.nodeIndex).ToList(), Name = WorkshopRules.ShellName(g.Key, GroupName(g.Key), g.First().node), CheckMirrored = checkMirrored, LiftLayers = zfightGroups.Contains(g.Key), CornerNormals = cornerNormals, TurnDoubleWalls = turnDoubleWalls }).ToList();   // the group's name when it has one, else the first row's
                int total = jobs.Count; string letters = string.Join(" ", groups.Select(g => "⊕" + g.Key));
                EditorUtility.DisplayProgressBar("Model Workshop", $"Fusing {total} group(s) in parallel: {letters}…", 0.2f);
                GlbDisconnectedParts.FuseGroupWorkers = groupsAtOnce;   // the window's setting (0 = the default); the bytes do not depend on it
                byte[] fused = GlbDisconnectedParts.FuseGroups(bytes, jobs, weldPermille / 1000.0, out results,
                    planned => EditorUtility.DisplayProgressBar("Model Workshop", $"Fusing {total} group(s) in parallel — {planned} of {total} planned…", 0.2f + 0.6f * planned / Math.Max(1, total)));
                for (int gi = 0; gi < groups.Count; gi++)
                {
                    var g = groups[gi]; var result = results[gi];
                    report.Add(new WorkshopRules.FuseGroupReport { Letter = g.Key, PartNames = g.Select(r => r.node).ToList(), Details = result.Details, Warnings = result.Warnings, Changed = result.Changed, Islands = result.IslandLines });
                    if (!result.Changed) { lines.Add($"⊕{g.Key}: nothing fused ({string.Join("; ", result.Warnings)})"); continue; }
                    foreach (var row in g) fusedInto[row.nodeIndex] = result.FusedNodeIndex;
                    done++;
                    lines.Add($"⊕{g.Key}: {result.Details.FirstOrDefault()}" + (result.Warnings.Count > 0 ? $"   ⚠ {result.Warnings.Count} warning(s)" : ""));
                }
                if (done > 0) bytes = fused;
            }
            // …then every part marked for deletion loses its mesh (the fuse never renumbers nodes, so the marks' indices hold)
            var toDelete = new HashSet<int>(rows.Where(r => r.delete).Select(r => r.nodeIndex));
            if (toDelete.Count > 0)
            {
                var rr = GlbDisconnectedParts.RemoveMeshes(bytes, toDelete);
                foreach (var w in rr.Warnings) Debug.LogWarning("[Workshop] delete: " + w);
                if (rr.Changed) { bytes = rr.Bytes; done++; lines.Add(rr.Details[0]); }
            }
            // …and last, when asked, every face no camera sees from either side leaves the parts that stand still
            // (GlbDisconnectedParts.Unseen.cs): after the fuse, so the windings it judges are the output's own
            GlbDisconnectedParts.UnseenResult unseen = null;
            string unseenLine = null;   // leads the status (review round 3: after a deletion line of 40,902 characters it was not drawn) and goes into the report
            // only the shells of the groups opted in lose faces; every other part that stands still hides and keeps its faces
            var optedShells = new HashSet<string>(StringComparer.Ordinal); var optedLetters = new List<string>();
            if (results != null) for (int gi = 0; gi < groups.Count; gi++)
                if (unseenGroups.Contains(groups[gi].Key) && results[gi].Changed && !string.IsNullOrEmpty(results[gi].FusedNodeName)) { optedShells.Add(results[gi].FusedNodeName); optedLetters.Add("⊕" + groups[gi].Key); }
            if (optedShells.Count > 0 && done > 0)
            {
                EditorUtility.DisplayProgressBar("Model Workshop", "Leaving out the faces no camera can see…", 0.9f);
                var lab = LabRecordsFor(outGlb, out string labNote, out string refusal);
                // ...and the records of the file being fused, carried to the shells its groups became (review round 3: fusing
                // a fused output again renames every shell - Fused_Q_Fused_Q_... - no recipe named the new file yet, and the
                // ignored part, the sail and the boat all stood still on the name guess)
                if (refusal == null && !SamePath(srcFile, outGlb))
                {
                    var fromSource = LabRecordsFor(srcFile, out string sourceNote, out string sourceRefusal);
                    if (sourceRefusal != null) refusal = sourceRefusal;
                    else if (fromSource.Count > 0)
                    {
                        bool ownNone = lab.Count == 0;
                        var shellOf = new Dictionary<string, string>(StringComparer.Ordinal);
                        if (results != null) for (int gi = 0; gi < groups.Count; gi++)
                            if (results[gi].Changed && !string.IsNullOrEmpty(results[gi].FusedNodeName)) foreach (var r in groups[gi]) shellOf[r.node] = results[gi].FusedNodeName;
                        foreach (var rec in fromSource)
                        {
                            lab.Add(rec);
                            if (shellOf.TryGetValue(rec.name, out string shell)) lab.Add((shell, rec.role, rec.placed));
                        }
                        labNote = (ownNone ? "no Vehicle Lab recipe reads this output yet" : labNote) + "; the records of the file fused, carried through its groups: " + sourceNote;
                    }
                }
                if (refusal != null)
                {
                    unseenLine = "unseen faces: not looked for - " + refusal + ". Nothing was left out.";
                    Debug.LogWarning("[Workshop] " + unseenLine);
                }
                else
                {
                    unseen = GlbDisconnectedParts.LeaveOutUnseenFaces(bytes, (i, name) =>
                        {
                            var role = GlbDisconnectedParts.UnseenRoleFromLabRecords(name, lab, VehicleLabWindow.GuessRoleFromName);
                            return role == GlbDisconnectedParts.UnseenRole.Still && !optedShells.Contains(name) ? GlbDisconnectedParts.UnseenRole.Kept : role;
                        },
                        progress: p => !EditorUtility.DisplayCancelableProgressBar("Model Workshop", $"Leaving out the faces no camera can see… {p:P0} asked (Cancel leaves every face in)", 0.9f + 0.1f * (float)p),
                        lowestCamera: Mathf.Clamp(unseenLowestCamera, (float)GlbDisconnectedParts.UnseenLowestCameraMin, (float)GlbDisconnectedParts.UnseenLowestCameraMax));
                    foreach (var w in unseen.Warnings) Debug.LogWarning("[Workshop] " + w);
                    if (unseen.Changed) bytes = unseen.Bytes;
                    unseenLine = string.Join(" ", optedLetters) + " " + unseen.Details[0] + " — " + labNote;
                }
            }
            else if (UnseenGroupsInUse().Count > 0 && done > 0)
                unseenLine = "unseen faces: " + string.Join(" ", UnseenGroupsInUse().Select(l => "⊕" + l)) + " opted in, but no such group fused a shell - nothing was left out.";
            if (done == 0) { status = "Nothing changed — no group produced a fused mesh and nothing was deleted (see warnings in the console)."; return; }
            // the parts that hid faces, beside the output: the Vehicle Lab asks before it generates when one of them is no
            // longer a still, drawn part (it is ignored, moves or is placed now, and what it hid may show as a hole)
            PublishWorkshopOutput(original, bytes, priorWarning, pruned: unseen, fusedInto: fusedInto);
            // the groupings and the marks, next to the source: a later Probe of this file restores them. An empty write
            // CLEARS the file (Save groups' documented "clear"), so a delete-only run — no letters at all — must not
            // touch it: it would silently drop the groups saved earlier (self-review of PR #63).
            if (groups.Count > 0) WriteFuseSidecar(srcFile);
            WriteMarksSidecar(srcFile);
            // ...and next to the OUTPUT: each shell under its group's letter, so the Splitter (or the Fuser again) opens it knowing its groups
            if (results != null) try
            {
                string outSidecar = FuseSidecarPath(outGlb);
                var byLetter = new Dictionary<string, KeyValuePair<int, string>>();
                for (int gi = 0; gi < groups.Count; gi++) byLetter[groups[gi].Key] = new KeyValuePair<int, string>(results[gi].FusedNodeIndex, results[gi].FusedNodeName);
                var outLines = WorkshopRules.FusedOutputSidecarLines(groups.Select(g => new KeyValuePair<string, IList<KeyValuePair<int, string>>>(g.Key, g.Select(r => new KeyValuePair<int, string>(r.nodeIndex, r.node)).ToList())), byLetter);
                if (outSidecar != null) { if (outLines.Count > 0) File.WriteAllLines(outSidecar, WorkshopRules.GroupsSidecarLines(new[] { WorkshopRules.SidecarHeader }, outLines, GroupName,
                    zfightGroups.Contains, unseenGroups.Contains)); else if (File.Exists(outSidecar)) File.Delete(outSidecar); }   // the groups' names (review of PR #87) and ticks ride along
            }
            catch (Exception e) { Debug.LogWarning("[Workshop] could not write the output's fuse groupings sidecar: " + e.Message); }
            string reportPath = outGlb + ".fuse-report.txt";
            string unseenReport = unseen != null ? "\n" + string.Join("\n", new[] { unseenLine }.Concat(unseen.Details.Skip(1)).Concat(unseen.Warnings)) + "\n"
                                : unseenLine != null ? "\n" + unseenLine + "\n" : "";   // a refusal too (review round 3)
            try { File.WriteAllText(reportPath, WorkshopRules.FuseReport(srcFile, outGlb, weldPermille, report) + unseenReport); }
            catch (Exception e) { Debug.LogWarning("[Workshop] could not write the fuse report: " + e.Message); reportPath = "(not written: " + e.Message + ")"; }
            foreach (var g in report) foreach (var w in g.Warnings) Debug.LogWarning($"[Workshop] ⊕{g.Letter}: " + w);
            Debug.Log($"[Workshop] fuse report: {reportPath}");
            // a weld that took the detail out of a group leads the status: it is the one line that says "fuse again" (2026-11-24)
            var weldDamaged = new List<(string letter, int flattened, int faces, double before, double after, int partsGone, int parts)>();
            if (results != null) for (int gi = 0; gi < groups.Count; gi++)
                if (results[gi].WeldDamaged) weldDamaged.Add((groups[gi].Key, results[gi].FacesFlattened, results[gi].FacesMeasured, results[gi].SurfaceBefore, results[gi].SurfaceAfter, results[gi].PartsFlattened.Count, results[gi].PartsMeasured));
            string weldLead = WorkshopRules.WeldDamageSummary(weldPermille, weldDamaged);
            // ...and so do mirrored parts the fuse turned inward with "Check mirrored parts" off (2026-11-24)
            var mirroredInward = new List<(string letter, int parts, int faces)>();
            if (results != null) for (int gi = 0; gi < groups.Count; gi++)
                if (results[gi].MirroredStillReversedFaces > 0) mirroredInward.Add((groups[gi].Key, results[gi].MirroredStillReversedParts, results[gi].MirroredStillReversedFaces));
            weldLead += WorkshopRules.MirroredCheckSummary(mirroredInward);
            // ...and, after the groups' lines, that shells made of skinned parts are static now (2026-12-27; not a warning)
            var skinnedGroups = new List<(string letter, int parts, double moved)>();
            if (results != null) for (int gi = 0; gi < groups.Count; gi++)
                if (results[gi].Changed && results[gi].SkinnedPartsFused > 0) skinnedGroups.Add((groups[gi].Key, results[gi].SkinnedPartsFused, results[gi].SkinnedMoved));
            string skinnedNote = WorkshopRules.SkinnedFuseSummary(skinnedGroups);
            status = $"{weldLead}{(unseenLine != null ? unseenLine + "\n" : "")}{verb} done ({done} step(s)):\n{string.Join("\n", lines)}\n{skinnedNote}{outGlb}\nReport (every group's islands, warnings and stitched-part numbers): {reportPath}\nNext: point Source GLB at this output and re-Probe to see each fused shell as one part, or open it in the Vehicle Lab.";
        }
        catch (Exception e) { status = verb + " failed (source untouched): " + e.Message; Debug.LogException(e); }
        finally { EditorUtility.ClearProgressBar(); }
    }

    // THE VEHICLE LAB'S RECORDS OF A FUSED OUTPUT (for the unseen-faces pass): EVERY recipe whose source is this file (a
    // recipe is named after the session it was saved from, not after its source: the Khelandion's khelandion_2.json reads
    // khelandion_2_split_fused.glb - review of the first cut), each with its roles and whether a part is placed, and the
    // role lists that recipe's Generate wrote under its output's name. They can disagree - a recipe saved before the last role
    // change - and the pass is then careful both ways (GlbDisconnectedParts.UnseenRoleOfLab). A recipe that merges this
    // file as its SECOND model counts too, under the names without the Lab's "B_" (review of the first cut: sms_wespe.json
    // reads ship_ff_split_fused.glb so, its paddle wheel a Wheel). A part with no record takes a marked role of a parent
    // name, else the Lab's guess from its name (GlbDisconnectedParts.UnseenRoleFromLabRecords). `refusal` is set when the
    // records cannot be trusted - a recipe that cannot be read, a fast-path (bone) recipe, a model the Lab turns - and the
    // pass does not run.
    static List<(string name, int role, bool placed)> LabRecordsFor(string fusedOutput, out string note, out string refusal)
    {
        var found = new List<(string name, int role, bool placed)>();
        refusal = null; note = "";
        string projRoot = Directory.GetParent(Application.dataPath).FullName;
        string labDir = Path.Combine(projRoot, "Assets/FactorySource/VehicleLab");
        string recipesDir = Path.Combine(labDir, "Recipes");
        var recipes = new List<string>(); int fromLists = 0;
        var gunsStill = new List<string>(); string packText = null;   // the pack (the game's gun settings), read once
        foreach (string path in Directory.Exists(recipesDir) ? Directory.GetFiles(recipesDir, "*.json") : new string[0])
        {
            string recipeName = Path.GetFileName(path), text = null;
            try
            {
                text = File.ReadAllText(path);
                var recipe = Newtonsoft.Json.Linq.JObject.Parse(text);
                bool first = SamePath((string)recipe["srcFile"] ?? "", fusedOutput), second = SamePath((string)recipe["srcFile2"] ?? "", fusedOutput);
                if (!first && !second) continue;
                recipes.Add(recipeName + (second && !first ? " (as its second model)" : ""));
                // the Lab takes the fast path only with bone rows (VehicleLabWindow: useSourceRig && boneParts.Count > 0; review round 3)
                if ((bool?)recipe["useSourceRig"] == true && recipe["boneParts"] is Newtonsoft.Json.Linq.JArray bones && bones.Count > 0) { refusal = $"the Vehicle Lab recipe {recipeName} rigs this file on its own skeleton (the fast path): its roles name bones, not parts"; return found; }
                bool Turned(Newtonsoft.Json.Linq.JToken r) => r is Newtonsoft.Json.Linq.JObject o && new[] { "x", "y", "z" }.Any(k => Math.Abs((float?)o[k] ?? 0f) > 0.01f);
                if (Turned(recipe["modelRot"]) || (second && Turned(recipe["model2Rot"])))
                { refusal = $"the Vehicle Lab recipe {recipeName} turns this model (Orientation{(second ? " or the second model's Rotation" : "")}): the game's cameras would look at it from other directions"; return found; }
                if (second && recipe["model2ScaleXYZ"] is Newtonsoft.Json.Linq.JObject xyz)
                {
                    var scale = VehicleLabRules.Model2ScaleOnLoad((float?)recipe["model2Scale"] ?? 1f,
                        (float?)xyz["x"] ?? 1f, (float?)xyz["y"] ?? 1f, (float?)xyz["z"] ?? 1f);
                    if (GlbDisconnectedParts.UnseenScaleChangesViews(scale[0], scale[1], scale[2]))
                    { refusal = $"the Vehicle Lab recipe {recipeName} scales this second model differently by axis, changing the camera angles"; return found; }
                }
                bool Off(Newtonsoft.Json.Linq.JToken v, float neutral) => v is Newtonsoft.Json.Linq.JObject o && new[] { "x", "y", "z" }.Any(k => Math.Abs(((float?)o[k] ?? neutral) - neutral) > 1e-5f);
                // a name as this file has it: the first model's as the Lab lists it, the second model's without its "B_"
                IEnumerable<string> Own(string labName)
                {
                    if (first) yield return labName;
                    if (second && GlbDisconnectedParts.LabSecondModelName(labName) is string s) yield return s;
                }
                var mine = new List<(string name, int role, bool placed)>(); int mineFromLists = 0;
                var recipeRoles = new HashSet<int>();
                foreach (var p in (recipe["parts"] as Newtonsoft.Json.Linq.JArray ?? new Newtonsoft.Json.Linq.JArray()).OfType<Newtonsoft.Json.Linq.JObject>())
                {
                    int role = (int?)p["role"] ?? 4;
                    recipeRoles.Add(role);
                    foreach (string n in Own((string)p["name"] ?? ""))
                        mine.Add((n, role, Off(p["offset"], 0f) || Off(p["scale"], 1f)));
                }
                string labOut = (string)recipe["outGlb"];
                if (!string.IsNullOrEmpty(labOut))
                    foreach (var kv in VehicleRigArgLine.RoleOfNamesFile)
                    {
                        string list = Path.Combine(labDir, Path.GetFileNameWithoutExtension(labOut) + "_" + kv.Key + ".txt");
                        if (!File.Exists(list)) continue;
                        foreach (string l in File.ReadAllLines(list).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("#", StringComparison.Ordinal)))
                        {
                            recipeRoles.Add(kv.Value);
                            foreach (string n in Own(l)) { mine.Add((n, kv.Value, false)); mineFromLists++; }
                        }
                    }
                // a gun nothing moves stands still (GlbDisconnectedParts.LabGunStands): no turret, no deploy raise or recoil
                // here, and in the pack no gun elevation or turret bone on the model built from this recipe's output
                if (packText == null) { packText = ""; try { if (File.Exists(ModelRegistry.SourcePath)) packText = File.ReadAllText(ModelRegistry.SourcePath); } catch (Exception e) { Debug.LogWarning("[Workshop] unseen faces: could not read the pack for the guns' settings (guns count as moving): " + e.Message); } }
                bool gunStands = mine.Any(x => GlbDisconnectedParts.UnseenLabRole(x.role, true) != x.role)
                    && GlbDisconnectedParts.LabGunStands(recipeRoles, (float?)recipe["gunDeployElev"] ?? 0f, (float?)recipe["recoilDist"] ?? 0f,
                        GlbDisconnectedParts.PackGunSettings(packText, labOut, SamePath));
                if (gunStands) gunsStill.Add(recipeName);
                found.AddRange(mine.Select(x => (x.name, GlbDisconnectedParts.UnseenLabRole(x.role, gunStands), x.placed)));
                fromLists += mineFromLists;
            }
            catch (Exception e)
            {
                // unreadable (or a value of the wrong kind): it may be this file's recipe, and counting its parts still could
                // leave out what they move past. A recipe that does not mention the file's name is passed by; one that does
                // may name a file of that name elsewhere, and says so.
                if (text == null || text.IndexOf(Path.GetFileName(fusedOutput), StringComparison.OrdinalIgnoreCase) >= 0)
                { refusal = $"the Vehicle Lab recipe {recipeName} {(text == null ? "cannot be read" : $"mentions a file named {Path.GetFileName(fusedOutput)} and cannot be read")} ({e.Message}): mend or move it"; return found; }
            }
        }
        note = recipes.Count == 0
            ? "no Vehicle Lab recipe reads this output yet: each part takes the role the Lab would guess from its name"
            : $"the Vehicle Lab's roles read from {string.Join(", ", recipes)} ({found.Count - fromLists} part(s)) and the role lists of their Generate ({fromLists} name(s)); a part with no record takes a marked role of its parent name, else the Lab's guess from its name"
              + (gunsStill.Count > 0 ? $"; the guns of {string.Join(", ", gunsStill)} stand still (no turret, recoil, deploy raise or gun elevation)" : "");
        return found;
    }

    // the parts marked for deletion, stripped from a file already written (the plane cut writes its own output)
    string ApplyDeletionsTo(string glb)
    {
        var toDelete = new HashSet<int>(rows.Where(r => r.delete).Select(r => r.nodeIndex));
        if (toDelete.Count == 0) return null;
        var rr = GlbDisconnectedParts.RemoveMeshes(File.ReadAllBytes(glb), toDelete);
        foreach (var w in rr.Warnings) Debug.LogWarning("[Workshop] delete: " + w);
        if (!rr.Changed) return null;
        File.WriteAllBytes(glb, rr.Bytes);
        return rr.Details[0];
    }

    void SplitChecked()
    {
        if (!RowsDescribeTheFile("Split")) return;
        if (File.Exists(outGlb) && !EditorUtility.DisplayDialog("Overwrite existing file?", OverwriteWarning(outGlb), "Overwrite", "Cancel")) return;
        try
        {
            EditorUtility.DisplayProgressBar("Model Workshop", "Splitting checked parts…", 0.4f);
            GlbDisconnectedParts.GuardPaths(srcFile, outGlb);   // SplitFile used to guard; this path writes the bytes itself
            var picked = new HashSet<int>(rows.Where(r => r.split).Select(r => r.nodeIndex));
            var toTear = new HashSet<int>(rows.Where(r => r.tear && !r.split).Select(r => r.nodeIndex));   // Split runs first and takes the mesh: a row checked for Split is never torn as well
            var toDelete = new HashSet<int>(rows.Where(r => r.delete).Select(r => r.nodeIndex));
            byte[] original = File.ReadAllBytes(srcFile);
            var unseenWarning = GlbDisconnectedParts.ReadUnseenWarning(srcFile, original);
            byte[] bytes = original;
            if (unseenWarning == null) original = null;
            string renamedLine = null;   // unique names FIRST: the rows were probed with them, and the children take theirs from them
            { var un = GlbDisconnectedParts.UniqueNodeNames(bytes); if (un.Changed) { bytes = un.Bytes; renamedLine = un.Details[0]; } }
            GlbDisconnectedParts.Result result = picked.Count > 0 ? GlbDisconnectedParts.Split(bytes, picked, mergePct / 100.0) : null;
            if (result != null && result.Changed) bytes = result.Bytes;
            // TEAR (2026-09-25), after the split: both only append nodes, so the marked indices still name their parts
            GlbDisconnectedParts.Result torn = toTear.Count > 0 ? GlbDisconnectedParts.Tear(bytes, toTear, mergePct / 100.0) : null;
            if (torn != null && torn.Changed) bytes = torn.Bytes;
            string deletedLine = null;
            // Split and Tear only append nodes, so the deletion marks still name their original nodes.
            var deleted = toDelete.Count > 0 ? GlbDisconnectedParts.RemoveMeshes(bytes, toDelete) : null;
            if (deleted != null)
            {
                foreach (var w in deleted.Warnings) Debug.LogWarning("[Workshop] delete: " + w);
                if (deleted.Changed) { bytes = deleted.Bytes; deletedLine = deleted.Details[0]; }
            }
            if ((result == null || !result.Changed) && (torn == null || !torn.Changed) && deletedLine == null && renamedLine == null)
            {
                bool reported = deleted?.Warnings.Count > 0;
                foreach (var (operation, report) in new[] { ("split", result), ("tear", torn) })
                {
                    if (report == null) continue;
                    foreach (var warning in report.Warnings) Debug.LogWarning($"[Workshop] {operation}: {warning}");
                    if (report.Details.Count > 0)
                        Debug.Log($"[Workshop] {operation}, nothing written: {string.Join(" | ", report.Details)}");
                    reported |= report.Warnings.Count > 0 || report.Details.Count > 0;
                }
                status = "Nothing written."
                       + (result != null ? " Split produced no pieces." : "")
                       + (torn != null ? " Tear produced no pieces." : "")
                       + (deleted != null ? " No parts were deleted." : "")
                       + (reported ? " See the Console for details." : "")
                       + (torn != null && torn.Warnings.Count == 0 && torn.Details.Count > 0
                           ? "\nTear looks for separate islands across the model's centreline. If the part needs a flat cut, select it and use Plane cut."
                           : "");
                return;
            }
            // the ⊕ letters and the marks travel with the output, passed down to the _Part_NNN children — agreed BEFORE anything is written
            var plan = PlanOutputSidecars(bytes, outGlb, WorkshopRules.SplitSettings(mergePct, picked, toTear));
            if (plan == null) { status = "Split cancelled — nothing was written; the output on disk and the work beside it are as they were."; return; }
            if (plan.Error != null) { status = "Split stopped before writing: the letters and marks for the output could not be planned (" + plan.Error + "). Nothing was written — writing the output without them would have left the old sidecars beside a file they no longer describe."; return; }
            string staged = StageOutputSidecars(plan);
            if (staged != null) { status = "Split stopped before writing: the letters and marks could not be written beside the output (" + staged + "). Nothing was written."; return; }
            PublishWorkshopOutput(original, bytes, unseenWarning, plan);
            WriteMarksSidecar(srcFile);   // the checks and deletion marks, next to the source: the first Probe of it restores them
            if (result != null) foreach (var w in result.Warnings) Debug.LogWarning("[Workshop] " + w);
            string keptNote = CommitOutputSidecars(plan, out string sidecarFailure);
            if (sidecarFailure != null) { status = "Split wrote the output, but " + sidecarFailure + "\n" + outGlb; return; }
            status = (result != null && result.Changed ? $"Split done: {result.NodesSplit} part(s) → {result.ChildPartsCreated} sub-parts, {result.SourceTriangles:N0} triangles preserved." : "Split: nothing checked.")
                   + (torn != null && torn.Changed ? $" Tear: {torn.NodesSplit} part(s) → {torn.ChildPartsCreated} pieces." : torn != null ? " Tear: nothing came apart (the mirror side has no separate island where this part is welded)." : "")
                   + (deletedLine != null ? " " + deletedLine + "." : "") + (renamedLine != null ? " " + renamedLine + "." : "") + keptNote + $"\n{outGlb}\nNext: open it in the Vehicle Lab, Probe parts, and mark the junk islands Ignore.";
            if (result != null) Debug.Log($"[Workshop] {string.Join(" | ", result.Details)}");
            if (torn != null) { foreach (var w in torn.Warnings) Debug.LogWarning("[Workshop] tear: " + w); Debug.Log($"[Workshop] tear: {string.Join(" | ", torn.Details)}"); }
        }
        catch (Exception e) { status = "Split failed (source untouched): " + e.Message; Debug.LogException(e); }
        finally { EditorUtility.ClearProgressBar(); }
    }
}
