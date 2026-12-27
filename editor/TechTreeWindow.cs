using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using ArtRules = HumankindAssetFramework.TechCardArtRules;

/// <summary>
/// Tech-tree viewer/editor. Edit mode adds position drag (snap to grid) and prereq
/// removal, staged in an in-memory overlay and committed on Save. Save materializes
/// each change: edit-in-place when the asset is under Databases/, copy-on-write into
/// New Additions when it's reference-only (TechTreeData.EnsureWritable). New-tech
/// creation (step 5) is the remaining piece.
///
/// LOCAL CHANGES to this file (it came from another modder's tool, see the note at TechPickerDropdown), 2026-11-21.
/// The list names what a user or a maintainer meets; the full set is the file's diff since 2026-08-24.
///  - The prerequisite RULE per technology. The game unlocks a technology on ANY ONE prerequisite (OR); HAF's Tech
///    Requires All list (TechRequireAllRegistry, applied by the plugin) names the ones that wait for ALL (AND). The
///    side strip shows which rule the selected technology has and switches it; the switch is staged like every other
///    edit and written to that list on Save. A card under the AND rule carries "AND" under its title.
///  - Scroll bars under and beside the canvas. They move the same pan as the middle-mouse drag.
///  - X and Y fields in the side strip: the selected node's position as numbers, staged like a drag.
///  - The selection is kept by name across a reload (it was the node object from before it).
///  - In the game / Switched off (TechnologyDefinition.Visibility), as a switch and a note in the side strip. Never
///    switches a technology OFF in the game (see TechTreeData.Node.BaseVisibility); its card is faint and marked OFF.
///  - Staged edits, the selection and the view survive a script reload (they were lost without a word), and a reload
///    that does not find a technology keeps its staged edits.
///  - The canvas looks like the game's tech screen (asked for by the user, 2026-11-21): cards in the game's
///    proportions and spacing, and links routed as the game draws them with HAF's plugin (the game's own rule,
///    and an elbow or a vertical line where the game alone draws a slanted one). See the GEOMETRY block and LinkPath.
///    A card shows its artwork: the project's own image file, or one of the game's own out of the game's UI bundle
///    (TechTreeData.ArtPathOf, TechTreeVanillaArt, ArtRect).
///  - Editing is ON when the window opens and the choice is remembered (EditorPrefs "TechTree.EditMode").
///  - The "Vanilla links" box draws the links as the game ALONE draws them (a slanted line between close cards);
///    unticked, as the game draws them with HAF's plugin. Remembered (EditorPrefs "TechTree.VanillaLinks").
///  - Save writes part by part (CommitChanges), says what each outcome guarantees (RuleNote), never writes a
///    technology that is not in the tree, and is NOT registered with Undo; an undo that changes technology assets
///    in memory is said (OnUndoRedo).
///  - Frame All may zoom below the wheel's floor (MIN_ZOOM); a drag starts after a few pixels and not on a card
///    that is only a pixel or two high.
///  - Seams and hooks for the list's window and the drill: BuildTreeImpl, RepaintOpenWindows.
///  - What a technology unlocks (asked for by the user, 2026-11-22): a row of icons along the bottom of its card,
///    where the game's card has it, in the game's order, and the list with titles in the side strip. Read by
///    TechTreeUnlocks.cs from the definition's own effects; shown only, not edited here. For it the internal name
///    moved from the card's bottom row to the row of era and tier.
///  - The era (asked for by the user, 2026-11-22): a technology's era is a choice in the side strip, staged and
///    saved like the rest (TechnologyDefinition.EraReference), and the canvas draws the game's era separators: the
///    slanted line with a Roman numeral on each side, where the game's TechnologyScreen.BindAllSeparators puts it
///    (EraSeparators); its numerals are pinned to the top of the view, the user's choice. The side strip warns where an era change would make a technology free, and says when an
///    era-exclusive technology can be researched. A card's artwork is drawn after EVERY card, so nothing of a card
///    crosses it: the user's choice. In the game the artwork is the last child of its own card (over its title, the
///    title's line and its unlock row), but a later card can cover an earlier card's artwork.
///  - The title, the description and the image of a technology (asked for by the user, 2026-11-22), staged and
///    saved into its UI mapper like a position: Title and Description as the text the game shows, the image into
///    the card's and the popup's entries (TechTreeData.TechnologyImageKeys). A project picture, or the image of
///    another technology (which covers the game's own).
///  - Shift: every card right of the selected one moved by a number of columns, as one staged edit per card
///    (ShiftRightOf; asked for by the user, 2026-11-21, to make room in the tree without moving cards one by one).
///    To the left it stops only where a moving card would run into a card that stays (ShiftLimit; 2026-12-12, when
///    cards could stand closer together), and the last shift has a Take it back button.
///  - Where a card's image stands (asked for by the user, 2026-12-20: an image lay over the card beside it): an
///    offset per technology, X to the right and Y down in the game's own units, so it is the same part of a card
///    at every zoom here and at every screen resolution in the game. Typed in the side strip's Offset row or
///    dragged with Shift held, staged like a position, and saved into HAF's card image list
///    (TechCardArtRegistry), which the plugin applies to the game's card (Patches/TechCardArtPatch.cs). One rule
///    for both: editor/TechCardArtRules.cs. The Mirror box under it (asked for by the user, 2026-12-21) shows the
///    picture left for right, here (the texture read right to left, MirroredUv) and in the game (the images' texture
///    scale turned over); it is part of the same list entry, staged and saved with the offset.
///    The Scale row between them (asked for by the user, 2026-12-28) shows the image at 50 to 150 percent of the
///    game's size, about its centre: the third part of that entry.
///  - What a technology unlocks can be MOVED to another technology (asked for by the user, 2026-12-20: "drag and drop
///    any visible item inside a tech from one tech to another"). With Edit ON an icon of a card's unlock row, or a row
///    of the side strip's Unlocks list, is dragged onto another card (Esc cancels). The move is the game's own unit:
///    ONE effect of TechnologyDefinition.SimulationEventEffects, which leaves the one definition and is added to the
///    other, so the entries one effect makes (several resources, the constructibles other cultures get instead) move
///    together. Staged as "effect i of A goes to B" with the effect's text (TechTreeUnlocks.EffectKey), kept across a
///    script reload and checked again on every reload and on Save; the side strip lists a card's staged moves with a
///    button that takes each back. Save writes both definitions (a reference-only one is copied first, as for any
///    edit); the game keeps that list through Odin, see TechTreeData.SaveEffects.
/// </summary>
public class TechTreeWindow : EditorWindow, ISerializationCallbackReceiver
{
    // ── Pending overlay: staged, not-yet-saved edits per tech name ────────────
    class Pending
    {
        public int? X, Y;                // staged position (null = unchanged)
        public List<string> Prereqs;     // staged prereq list (null = unchanged)
        public bool? RequireAll;         // staged rule: true = ALL prerequisites (AND), false = any one (OR); null = unchanged
        public int? Visibility;          // staged TechnologyDefinition.Visibility (null = unchanged)
        public string Era;               // staged era name, TechnologyDefinition.EraReference (null = unchanged)
        public string Title, Description;   // staged mapper texts (null = unchanged)
        public string Image;             // staged image as a Unity GUID text (null = unchanged)
        public ArtRules.Offset? ArtBase; // the saved entry (offset, scale and mirror) this image edit began from
        public int? ArtX, ArtY;          // staged offset of the card's image, in the game's units
        public bool? ArtMirror;          // staged mirror of the card's image
        public int? ArtScale;            // staged scale of the card's image, percent. ArtX, ArtY, ArtMirror and ArtScale are ONE entry: all four set, or all null (= unchanged)
        public void SetArt(ArtRules.Offset? entry) { ArtX = entry?.X; ArtY = entry?.Y; ArtMirror = entry?.Mirror; ArtScale = entry?.Scale; if (entry == null) ArtBase = null; }
        public bool IsEmpty => X == null && Y == null && Prereqs == null && RequireAll == null && Visibility == null && Era == null
                               && Title == null && Description == null && Image == null && ArtX == null && ArtY == null && ArtMirror == null && ArtScale == null;
    }
    readonly Dictionary<string, Pending> _pending = new();

    // The overlay as Unity can carry it across a script reload (a recompile, entering Play mode): a Dictionary of
    // nullables is not serialized, so every staged edit was lost without a word (review 2026-11-21).
    [Serializable]
    struct PendingRecord
    {
        public string name;
        public bool hasX, hasY, hasPrereqs, hasRule, hasVisibility, hasEra, hasTitle, hasDescription, hasImage, hasArtX, hasArtY;
        public int x, y, visibility, artX, artY;
        public bool hasArtBase, hasArtMirror, artMirror, artBaseMirror, hasArtScale;
        public int artScale, artBaseScale;
        public Vector2Int artBase;
        public string era, title, description, image;
        public bool requireAll;
        public List<string> prereqs;
    }
    [SerializeField] List<PendingRecord> _pendingRecords = new List<PendingRecord>();
    [SerializeField] string _selectedName;   // the selection across a script reload
    [SerializeField] string _stagedSession;  // the editor session the staged edits belong to (see OnEnable)
    // The side strip's Shift field: columns, negative = to the left. 6 to start with (the user, 2026-11-21): the
    // step between two neighbouring cards in ENC's tree, so one shift makes room for one card.
    [SerializeField] int _shiftBy = DefaultShift;
    internal const int DefaultShift = 6;
    string _shiftNote = "";                  // what the last Shift did, shown under its row until the selection changes
    string _shiftNoteFor;                    // the technology that note belongs to
    // The last Shift that moved something, for its "Take it back" button: the card it was made from, the cards it
    // moved with the column it found each in, and the columns it moved them by. Kept as long as the staged positions
    // are - across a script reload, a Reload, an undo and a Save (taking back a saved shift stages the way back) -
    // and dropped with them by Revert. (The first form kept it in plain fields and cleared it in Reload: any Ctrl+Z,
    // recompile or Reload left the shift staged with no way back but Revert; review of PR #368.)
    [Serializable] struct ShiftedCard { public string name; public int fromX, fromY; }
    [SerializeField] List<ShiftedCard> _lastShift = new List<ShiftedCard>();
    [SerializeField] int _lastShiftBy;
    [SerializeField] string _lastShiftAnchor;
    void ClearLastShift() { _lastShift.Clear(); _lastShiftBy = 0; _lastShiftAnchor = null; }

    // Staged moves of what a technology unlocks: the effect at `index` of `from`'s SAVED effects goes to `to`. An effect
    // is named by where it is on disk, so a move of an effect that was moved before only changes `to` (and a move back
    // to where it is saved is no move). `key` is the effect as text when it was staged (TechTreeUnlocks.EffectKey): a
    // definition that changed meanwhile has another effect there, and that move is dropped, not applied to it.
    // `title` is what the effect shows (for the side strip). `group` names the move a person made: the shown effect's
    // place ("from#index"); its hidden twin, which moves with it (TechTreeUnlocks.IsHiddenTwin), has the same group.
    // Kept across a script reload, with the other staged edits.
    [Serializable] internal struct UnlockMove { public string from, to, key, title, group; public int index; }
    [SerializeField] List<UnlockMove> _unlockMoves = new List<UnlockMove>();
    internal IReadOnlyList<UnlockMove> UnlockMoves => _unlockMoves;
    // one effect of a technology's list as staged moves make it: where it is saved, and the game's object
    internal struct EffectAt { public string Origin; public int Index; public object Effect; }
    // per technology a staged move touches: its effects and its unlocks as the moves make them (dropped on any change)
    readonly Dictionary<string, List<EffectAt>> _effEffects = new Dictionary<string, List<EffectAt>>(StringComparer.Ordinal);
    readonly Dictionary<string, List<TechTreeUnlocks.Unlock>> _effUnlocks = new Dictionary<string, List<TechTreeUnlocks.Unlock>>(StringComparer.Ordinal);
    string _unlockNote = "";   // what the last drop did, in the side strip
    // an unlock being dragged (not kept across a script reload: the button is up by then)
    TechTreeData.Node _unlockFrom;
    TechTreeUnlocks.Unlock _unlockDragged;
    Vector2 _unlockDragStart;          // where it began, in SCREEN points (it can begin in the side strip's own coordinates)
    bool _unlockMoved, _unlockMouseKnown;
    Vector2 _unlockMouse;              // the mouse in the window's coordinates, from the first drag event on
    TechTreeData.Node _unlockTarget;   // the card under the mouse while dragging

    void ISerializationCallbackReceiver.OnBeforeSerialize()
    {
        _pendingRecords.Clear();
        foreach (var kv in _pending)
        {
            var p = kv.Value;
            _pendingRecords.Add(new PendingRecord
            {
                name = kv.Key,
                hasX = p.X.HasValue, x = p.X ?? 0, hasY = p.Y.HasValue, y = p.Y ?? 0,
                hasPrereqs = p.Prereqs != null, prereqs = p.Prereqs != null ? new List<string>(p.Prereqs) : new List<string>(),
                hasRule = p.RequireAll.HasValue, requireAll = p.RequireAll ?? false,
                hasVisibility = p.Visibility.HasValue, visibility = p.Visibility ?? 0,
                hasEra = p.Era != null, era = p.Era ?? "",
                hasTitle = p.Title != null, title = p.Title ?? "",
                hasDescription = p.Description != null, description = p.Description ?? "",
                hasImage = p.Image != null, image = p.Image ?? "",
                hasArtX = p.ArtX.HasValue, artX = p.ArtX ?? 0, hasArtY = p.ArtY.HasValue, artY = p.ArtY ?? 0,
                hasArtMirror = p.ArtMirror.HasValue, artMirror = p.ArtMirror ?? false,
                hasArtBase = p.ArtBase.HasValue, artBase = new Vector2Int(p.ArtBase.GetValueOrDefault().X, p.ArtBase.GetValueOrDefault().Y),
                artBaseMirror = p.ArtBase.GetValueOrDefault().Mirror,
                hasArtScale = p.ArtScale.HasValue, artScale = p.ArtScale ?? ArtRules.PlainScale, artBaseScale = p.ArtBase.GetValueOrDefault().Scale,
            });
        }
        if (_selected != null) _selectedName = _selected.Name;
    }

    void ISerializationCallbackReceiver.OnAfterDeserialize()
    {
        _pending.Clear();
        foreach (var r in _pendingRecords)
        {
            if (string.IsNullOrEmpty(r.name)) continue;
            int baseScale = r.artBaseScale == 0 ? ArtRules.PlainScale : r.artBaseScale;   // 0: a record from before the scale, when every image had the game's size
            var p = new Pending
            {
                X = r.hasX ? r.x : (int?)null, Y = r.hasY ? r.y : (int?)null,
                Prereqs = r.hasPrereqs ? new List<string>(r.prereqs ?? new List<string>()) : null,
                RequireAll = r.hasRule ? r.requireAll : (bool?)null,
                Visibility = r.hasVisibility ? r.visibility : (int?)null,
                Era = r.hasEra ? (r.era ?? "") : null,
                Title = r.hasTitle ? (r.title ?? "") : null,
                Description = r.hasDescription ? (r.description ?? "") : null,
                Image = r.hasImage ? (r.image ?? "") : null,
                ArtX = r.hasArtX ? r.artX : (int?)null, ArtY = r.hasArtY ? r.artY : (int?)null,
                // a record from before the mirror (no hasArtMirror) with a staged offset: the mirror the list had then
                ArtMirror = r.hasArtMirror ? r.artMirror : r.hasArtX ? r.artBaseMirror : (bool?)null,
                ArtScale = r.hasArtScale ? r.artScale : r.hasArtX ? baseScale : (int?)null,
                ArtBase = r.hasArtBase ? new ArtRules.Offset(r.artBase.x, r.artBase.y, r.artBaseMirror, baseScale) : (ArtRules.Offset?)null,
            };
            if (!p.IsEmpty) _pending[r.name] = p;
        }
    }

    List<TechTreeData.Node> _nodes;
    Dictionary<string, TechTreeData.Node> _byName;
    List<TechTreeData.Era> _eras = new List<TechTreeData.Era>();   // the project's eras, by index
    TechTreeData.Node _selected;

    // The Tech Requires All list as this window last read it: the technologies under the AND rule.
    HashSet<string> _requireAll = new(StringComparer.Ordinal);
    bool _rulesUnreadable;    // the list could not be read: the rule is not shown and cannot be switched
    bool _rulesStoreFailed;   // TechRequireAllRegistry.LastLoadFailed when _requireAll was read
    bool _rulesStale;         // the list changed outside the editor and the game still reads an older copy of it
    bool _rulesStoreStale;    // TechRequireAllRegistry.LastLoadStale when _requireAll was read
    bool _dropFocus;          // a reload changed values under a possibly focused field: drop the focus at the next draw
    string _rulesVersion;     // TechRequireAllRegistry.LoadedVersion when _requireAll was read (null after a failed read)

    // HAF's card image list as this window last read it: the technologies whose image is moved, and what that read
    // found. Not kept across a script reload (OnEnable reads again): a dictionary would come back empty.
    [NonSerialized] Dictionary<string, ArtRules.Offset> _artOffsets = new Dictionary<string, ArtRules.Offset>(StringComparer.Ordinal);
    [NonSerialized] RegistryLoadVerdict _artVerdict = new RegistryLoadVerdict();
    [SerializeField] string _artConflictNote = "";
    bool ArtUnreadable => _artVerdict != null && _artVerdict.Failed;   // the list could not be read: no saved offset is shown, none can be set
    [NonSerialized] bool _artReadBefore;   // _artOffsets is what an earlier read of THIS window found (a later read can be compared with it)

    // mod path (editable, persisted)
    string _modPath = TechTreeData.DefaultModPath;
    string ModPathKey => "TechTree.ModPath";

    // reference path mirror (lives in the shared Index EditorPrefs key); set in OnEnable
    string _refPath = "";

    // Editing is ON when the window opens (the user, 2026-11-21: moving cards is what this window is for) and the choice
    // is remembered. OFF is for looking only: a click on the canvas then never moves a card.
    bool _editMode = true;
    const string EditModeKey = "TechTree.EditMode";
    const string VanillaLinksKey = "TechTree.VanillaLinks";
    bool _vanillaLinks;   // the links as the game alone draws them; off = as it draws them with HAF's plugin
    const string SessionKey = "TechTree.StagedInThisSession";

    // position-drag state (edit mode)
    bool _dragMoved;          // the mouse has moved far enough for this click to be a drag
    TechTreeData.Node _dragNode;
    Vector2 _dragStartMouse;
    int _dragStartX, _dragStartY;
    bool _dragArt;            // this drag moves the card's image (Shift was held when it began), not the card

    // view transform (kept across a script reload)
    [SerializeField] Vector2 _pan;
    [SerializeField] float   _zoom = 1f;
    [SerializeField] bool    _framed;
    bool    _panning;
    bool    _fitWholeTree;   // the next framing shows the whole tree (the Frame All button); otherwise its height, as the game does

    // ── GEOMETRY of the game's tech screen ────────────────────────────────────
    // The game puts a card at (TechTreeX * columnsSize, TechTreeY * rowsSize) (TechnologyScreen) and routes the links
    // between the cards' rectangles (TechnologyScreen_Links). The numbers are the game's own, READ from its prefabs
    // (AssetBundles/UI_Textures, with UnityPy, 2026-11-21), in the game's own units:
    //   TechnologyScreen        columnsSize 74, rowsSize 22 (the code's defaults, 148 / 66, are overridden there)
    //   TechnologyItem          310 x 116
    //   TechnologyScreen_Links  curviness 40, thickness 1, availableColor = completedColor = (1, 0.8745, 0.5843)
    //   the card's "Artwork"    200 x 200, from 200 right of the card's left edge and 60 above its top
    // A first version measured the ratios from a screenshot of the game (six columns 720 px, 26 rows 927 px, a card
    // 502 x 187 px): 4.18 columns and 5.25 rows per card against the prefab's 4.19 and 5.27.
    const float COL = 74f, ROW = 22f;              // one step of TechTreeX / TechTreeY
    const float NODE_W = 310f, NODE_H = 116f;      // a card
    const float LINK_CURVE = 40f;                  // radius of a link's elbow
    const int   CORNER_STEPS = 6;                  // line pieces an elbow is drawn with
    const float LABEL_MIN_ZOOM = 0.25f;
    // How far out the WHEEL goes. 0.05 was the floor of the old, narrower geometry and Frame All stopped there too:
    // with the game's column width the ENC tree (TechTreeX up to 411) needs about 0.02 to fit a 1000 px window, so
    // both its ends were cut off. Frame All is not floored at this (FIT_MIN_ZOOM): at the window's minimum width it
    // needs less still.
    const float MIN_ZOOM = 0.01f;
    const float FIT_MIN_ZOOM = 0.001f;
    const float DRAG_START = 4f;        // pixels the mouse must move before a click on a card becomes a drag
    const float DRAG_MIN_ROW = 2f;      // no card drag while a row is fewer pixels than this: a one-pixel slip would move a card rows
    const float SIDE_W = 300f;
    const float BAR = 15f;             // thickness of the canvas scroll bars
    const float SCROLL_MARGIN = 60f;   // empty space the bars allow around the tree, in pixels

    static readonly Color EDIT_DOT = new Color(1f, 0.65f, 0.1f);     // amber: unsaved
    static readonly Color MOD_BADGE = new Color(0.4f, 0.7f, 1f);     // blue: modded on disk
    static readonly Color AND_MARK = new Color(1f, 0.85f, 0.45f);    // the "AND" on a card
    // The game's look for a technology that is not researched yet: a dark card with a thin gold edge on dark indigo.
    // The card's and the canvas's colours are read off a screenshot by eye; GOLD is the game's own link colour
    // (TechnologyScreen_Links.availableColor, as its prefab holds it).
    static readonly Color CANVAS = new Color(0.075f, 0.065f, 0.19f);
    static readonly Color CARD = new Color(0.25f, 0.24f, 0.38f);
    static readonly Color CARD_SELECTED = new Color(0.36f, 0.35f, 0.52f);
    static readonly Color CARD_EDGE = new Color(0.72f, 0.62f, 0.42f);
    static readonly Color GOLD = new Color(1f, 0.8745f, 0.5843f);
    static readonly Color LINK = new Color(1f, 0.8745f, 0.5843f, 0.8f);

    const float VANILLA_LINKS_W = 100f;
    static readonly GUIContent VanillaLinksLabel = new GUIContent("Vanilla links",
        "Unticked: the links as the game draws them WITH HAF's plugin. Two cards fewer than five columns apart keep a rounded elbow, or get one vertical line where one sits above the other.\n" +
        "Ticked: the links as the game ALONE draws them (no plugin, or [Technologies] TechLinkElbows = false). Such cards get one slanted line from the middle of one to the middle of the other.\n" +
        "A link to a technology five columns or more to the RIGHT of its prerequisite is the same in both; one to a technology left of its prerequisite differs at any distance. This box only changes what is drawn here: nothing is saved with the tree.");
    static readonly GUIContent[] RuleChoices =
    {
        new GUIContent("OR — any one", "The game's own rule: the technology unlocks when ANY ONE of its prerequisites is researched."),
        new GUIContent("AND — all", "The technology unlocks only when ALL its prerequisites are researched. HAF's plugin applies this to the technologies in the Tech Requires All list; Save writes the switch to that list. Relaunch the game to apply."),
    };
    static readonly GUIContent[] VisibilityChoices =
    {
        new GUIContent("In the game", "The game creates this technology (Visibility = Always, or the value its definition already had)."),
        new GUIContent("Switched off", "Visibility = Never. The game does not create this technology for any empire: it is not on the tech screen and, by the game's own rules, cannot be researched, traded or granted. Scenarios use this to disable a technology. Save writes it to the technology's definition."),
    };
    static readonly Color HIDDEN_MARK = new Color(0.75f, 0.78f, 0.9f);   // the "OFF" / "HIDDEN" on a card
    static readonly Color DROP = new Color(0.35f, 0.95f, 0.45f);        // the card a dragged unlock goes to
    static readonly Color DROP_SAME = new Color(0.6f, 0.6f, 0.6f);      // ... the card it comes from: no move
    // The frames of the icons in a card's unlock row, one colour per kind (the game uses differently shaped frames;
    // the colours are this window's own).
    static readonly Color UNLOCK_UNIT = new Color(0.13f, 0.24f, 0.42f);
    static readonly Color UNLOCK_EXTENSION = new Color(0.13f, 0.32f, 0.30f);
    static readonly Color UNLOCK_INFRASTRUCTURE = new Color(0.34f, 0.27f, 0.17f);
    static readonly Color UNLOCK_OTHER = new Color(0.27f, 0.22f, 0.36f);
    // The game's card (310 x 116) keeps a table 50 high along its bottom for these icons, 4 from the bottom edge.
    const float UNLOCK_SIDE = 46f, UNLOCK_GAP = 3f, UNLOCK_LEFT = 6f, UNLOCK_BOTTOM = 4f;
    const float NAME_MIN_ZOOM = 0.6f;     // the internal name is small print: not drawn below this zoom
    const float HIDDEN_ALPHA = 0.4f;                                    // how faint the card and links of a technology without a card in the game are
    // The game's era separator (the prefab "_SeparatorSample" of its tech screen, read with UnityPy 2026-11-22): a
    // group 428 wide centred on the separator's X, a label 150 x 130 at each end, font size 100, colour (0.47, 0.42,
    // 0.53, 0.15). The group is stretched over the screen's content, 920 high at the game's reference resolution
    // (1080 lines); the labels sit at half of that, and the cards start 24 below the content's top (verticalPadding).
    // In this window's units (a card's top at TechTreeY * 22) the labels are therefore at a fixed 460 - 24 = 436, not
    // at half the tree's height (the review of 2026-11-22; on the user's screenshot the "VI" sits at 437). The line
    // is an image 984 high from 32 above the content to 32 below it: -56 to 928 here.
    // The SLANT is the line's own texture (a 64 x 128 distance field whose edge runs 47 px across over 120 px down,
    // drawn at its own aspect; derived by the review, 0.394 measured on the screenshot). That the line crosses the
    // labels' height 13 units right of the separator's place is measured on the screenshot only.
    const float ERA_LABEL_OFFSET = 139f;   // from the separator's X to the middle of each numeral: 428 / 2 - 150 / 2
    const float ERA_LABEL_SIZE = 100f;
    const float ERA_LABEL_Y = 436f;        // the numerals' height, and where the line crosses it
    const float ERA_LINE_TOP = -56f, ERA_LINE_BOTTOM = 928f;
    const float ERA_SLANT = 47f / 120f;    // units to the right per unit up
    const float ERA_LINE_SHIFT = 13f;      // the line at the numerals' height, right of the separator's place
    // The numerals are PINNED to the top of the view (asked for by the user, 2026-11-22: "so I can always see it"),
    // where the game has them at ERA_LABEL_Y: they stand beside the line where it crosses the view's top, at the
    // game's size and faintness when zoomed in, never smaller than ERA_LABEL_MIN pixels and less faint when small.
    const int   ERA_LABEL_MIN = 14;
    const float ERA_LABEL_TOP_GAP = 4f;    // pixels between the view's top and the numerals' box
    const float ERA_NUMBER_SMALL_ALPHA = 0.55f;
    static readonly Color ERA_NUMBER = new Color(0.4706f, 0.4196f, 0.5294f, 0.149f);
    // The prefab's line colour is (0.30, 0.30, 0.54, 0.56) under a stroke material this window does not have; drawn
    // as a plain line that is all but invisible on the canvas, so it is the colour the line HAS on the screenshot.
    static readonly Color ERA_LINE = new Color(0.40f, 0.38f, 0.72f, 0.85f);

    [MenuItem("Tools/HAF/Tech Tree/Open Viewer")]
    static void Open()
    {
        var w = GetWindow<TechTreeWindow>("Tech Tree");
        w.minSize = new Vector2(500, 300);
        w.maxSize = new Vector2(4000, 4000);   // large max so it stays freely resizable
        w.Show();
        w.Focus();
    }

    void OnEnable()
    {
        _modPath = EditorPrefs.GetString(ModPathKey, TechTreeData.DefaultModPath);
        _editMode = EditorPrefs.GetBool(EditModeKey, true);
        _vanillaLinks = EditorPrefs.GetBool(VanillaLinksKey, false);
        _refPath = TechTreeData.ReferenceFolder;   // pick up whatever the Index set
        Undo.undoRedoPerformed += OnUndoRedo;
        // Staged edits survive a SCRIPT reload, not an editor restart or a layout from another day: Unity also writes
        // a window's serialized state into the layout, and an old staged prerequisite list would go over whatever the
        // project holds by then. SessionState lives exactly as long as the editor process.
        // The edits carry the id of the session they were staged in. Only a DIFFERENT id drops them: edits without one
        // come from the window as it was before this id existed, in this same session, and are kept.
        string session = SessionState.GetString(SessionKey, "");
        if (session == "") { session = Guid.NewGuid().ToString("N"); SessionState.SetString(SessionKey, session); }
        if (!string.IsNullOrEmpty(_stagedSession) && _stagedSession != session)
        {
            if (_pending.Count > 0 || _unlockMoves.Count > 0)
                Debug.LogWarning($"[TechTree] {_pending.Count + _unlockMoves.Count} staged edit(s) from an earlier editor session were dropped (staged edits are kept across script reloads, not across a restart).");
            _pending.Clear();
            _unlockMoves.Clear();
            ClearLastShift();
            _shiftNote = "";
        }
        _stagedSession = session;
        try { Reload(keepView: _framed); }   // after a script reload the view is still the one the user had
        catch (Exception e) { Debug.LogError($"[TechTree] Build failed on open: {e}"); _nodes = new(); _byName = new(); }
    }

    internal static string SaveLabel(int live, int missing) =>
        "Save" + (live > 0 ? $" ({live})" : "") + (missing > 0 ? $" · {missing} missing" : "");

    /// <summary>The Tech Requires All window saved or reloaded the list: draw again, the rules are re-read then.</summary>
    internal static void RepaintOpenWindows()
    {
        RepaintRequests++;
        foreach (var w in Resources.FindObjectsOfTypeAll<TechTreeWindow>()) w.Repaint();
    }
    internal static int RepaintRequests;   // counted so that a drill, which draws the windows itself, can see the request

    void OnDisable()
    {
        Undo.undoRedoPerformed -= OnUndoRedo;
    }

    void OnLostFocus() { if (_unlockDragged != null) { EndUnlockDrag(); Repaint(); } }

    void OnUndoRedo()
    {
        // Undo is not this window's: a Save here is not registered with it (see CommitChanges) and staged edits never
        // were. But an undo anywhere in the editor can still change technology assets IN MEMORY (an Inspector edit, a
        // Save by an older version of this window in the same session). The window shows that state and SAYS so: it is
        // not on disk yet, and the project's next save writes it. Not the rules: the list is not under Undo, and this
        // fires for every undo anywhere in the editor.
        var before = _byName;
        Reload(keepView: true, rules: false);
        int changed = 0; string example = null;
        if (before != null)
            foreach (var n in _nodes)
                if (before.TryGetValue(n.Name, out var was)
                    && (was.BaseX != n.BaseX || was.BaseY != n.BaseY || was.BaseVisibility != n.BaseVisibility || (was.Era ?? "") != (n.Era ?? "")
                        || (was.TitleKey ?? "") != (n.TitleKey ?? "") || (was.BaseDescription ?? "") != (n.BaseDescription ?? "") || (was.ArtGuid ?? "") != (n.ArtGuid ?? "")
                        || !(was.BasePrereqs ?? new string[0]).SequenceEqual(n.BasePrereqs ?? new string[0])
                        || UnlockText(was) != UnlockText(n)))
                { changed++; if (example == null) example = n.Label ?? n.Name; }
        if (changed > 0)
        {
            string note = UndoNote(changed, example);
            Debug.LogWarning("[TechTree] " + note);
            ShowNotification(new GUIContent(note), 10);
        }
        Repaint();
    }

    static string UnlockText(TechTreeData.Node n) => n.Unlocks == null ? "" : string.Join("|", n.Unlocks.Select(u => u.EffectIndex + ":" + u.ReadEffectKey));

    internal static string UndoNote(int changed, string example) =>
        $"Undo / Redo changed {changed} technolog{(changed == 1 ? "y" : "ies")} in memory ({example}{(changed > 1 ? ", ..." : "")}): position, era, title, description, image, prerequisites, visibility or unlocks " +
        "are now different from the file on disk, and the next save of the project writes them as they are shown here. Redo (or Undo) once more takes this back.";

    // Seam for the drill (tools/tech_requires_all_unity_drill.sh): its temporary project holds no technology assets.
    internal static Func<string, List<TechTreeData.Node>> BuildTreeImpl = modPath => TechTreeData.Build(modPath);
    internal static Func<List<TechTreeData.Era>> ErasImpl = () => TechTreeData.Eras();

    // `rules` = also read HAF's two lists again: the Tech Requires All list and the card image list. Not needed where
    // neither can have changed (undo, Revert, a save that wrote to neither).
    void Reload(bool keepView = false, bool rules = true)
    {
        _nodes = BuildTreeImpl(_modPath);
        _byName = _nodes.GroupBy(n => n.Name).ToDictionary(g => g.Key, g => g.First());
        try { _eras = ErasImpl() ?? new List<TechTreeData.Era>(); }
        catch (Exception e) { _eras = new List<TechTreeData.Era>(); Debug.LogWarning("[TechTree] the project's eras could not be read (no era separators, no era choice): " + e.Message); }
        // Staged edits of a technology this reload did not find are KEPT (they were dropped: one reload with the
        // reference path half typed lost them for good). They are not drawn and not written while it is missing;
        // Save says so, Revert discards them.
        _art.Clear();
        _bundleFilters = null; _imageRefusal = "";
        // A focused X / Y field would keep showing what was typed before the reload, and the next key would build on
        // it. Reload also runs outside OnGUI (undo), where clearing the focus does not hold: the next draw does it.
        _dropFocus = true;
        // The nodes are new objects: keep the selection by NAME. The old object holds the values from before this
        // reload, so after a Save the side strip showed the previous position and prerequisites, the X / Y fields
        // compared against them, and the node lost its highlight (local change 2026-11-21).
        string keep = _selected != null ? _selected.Name : _selectedName;
        _selected = keep != null && _byName.TryGetValue(keep, out var again) ? again : null;
        _selectedName = keep;   // also while the technology is missing: it is selected again when it is back
        if (rules) { LoadRules(); LoadArtOffsets(); }
        CheckUnlockMoves();
        _unlockDraws.Clear();                          // their cards are the tree from before: until the next repaint, no icon
        if (_unlockDragged != null) EndUnlockDrag();   // the dragged entry belongs to the tree from before
        if (!keepView) _framed = false;   // re-frame only on first load / explicit Frame All
        Repaint();
    }

    // Read the Tech Requires All list. A staged switch that the list now already holds is no longer a change.
    void LoadRules()
    {
        try
        {
            _requireAll = new HashSet<string>(TechRequireAllRegistry.Load(), StringComparer.Ordinal);
            var verdict = TechRequireAllRegistry.Snapshot();
            _rulesUnreadable = verdict.Failed; _rulesStale = verdict.Stale;
            // What this read did on the way (adopted a deployed copy, finished an owed deploy) is said HERE: left for
            // the list's own window it surfaced later, under another event.
            string notice = TechRequireAllRegistry.TakeNotice();
            if (notice != "") Debug.Log("[TechTree] reading the Tech Requires All list: " + notice);
        }
        catch (Exception e)
        {
            _requireAll = new HashSet<string>(StringComparer.Ordinal); _rulesUnreadable = true; _rulesStale = false;
            Debug.LogError("[TechTree] the Tech Requires All list could not be read: " + e);
        }
        _rulesVersion = TechRequireAllRegistry.LoadedVersion;
        _rulesStoreFailed = TechRequireAllRegistry.LastLoadFailed;
        _rulesStoreStale = TechRequireAllRegistry.LastLoadStale;
        if (_rulesUnreadable) return;   // what the list holds is unknown: every staged switch stays
        foreach (var kv in _pending.ToList())
            if (kv.Value.RequireAll == _requireAll.Contains(kv.Key))
            {
                kv.Value.RequireAll = null;
                if (kv.Value.IsEmpty) _pending.Remove(kv.Key);
            }
    }

    // Read HAF's card image list. A staged offset that the list now already holds is no longer a change. One that the
    // list changed underneath is kept and reported. The staged edit keeps its original base until Save checks it.
    void LoadArtOffsets()
    {
        var held = _artReadBefore && !ArtUnreadable ? _artOffsets : null;   // what this window believed the list held
        try
        {
            _artOffsets = TechCardArtRegistry.Load();
            _artVerdict = TechCardArtRegistry.Snapshot();
            string notice = TechCardArtRegistry.TakeNotice();
            if (notice != "") Debug.Log("[TechTree] reading the card image list: " + notice);
        }
        catch (Exception e)
        {
            _artOffsets = new Dictionary<string, ArtRules.Offset>(StringComparer.Ordinal);
            _artVerdict = new RegistryLoadVerdict { Locked = true, LockDetail = e.Message, LockAdvice = "Reload reads it again." };
            Debug.LogError("[TechTree] the card image list could not be read: " + e);
        }
        if (ArtUnreadable) { _artOffsets.Clear(); return; }   // what the list holds is unknown: every staged offset stays
        foreach (var kv in _pending.ToList())
        {
            _artOffsets.TryGetValue(kv.Key, out var saved);
            var staged = new ArtRules.Offset(kv.Value.ArtX ?? 0, kv.Value.ArtY ?? 0, kv.Value.ArtMirror ?? false, kv.Value.ArtScale ?? ArtRules.PlainScale);
            if (kv.Value.ArtX.HasValue && staged.Same(saved)) kv.Value.SetArt(null);
            else if (kv.Value.ArtX.HasValue && held != null)
            {
                held.TryGetValue(kv.Key, out var was);
                if (!was.Same(saved))
                    Debug.LogWarning(ArtChangedUnderNote(kv.Key, ArtText(was), ArtText(saved), ArtText(staged)));
            }
            if (kv.Value.IsEmpty) _pending.Remove(kv.Key);
        }
        _artReadBefore = true;
    }

    internal static string ArtChangedUnderNote(string technology, string was, string now, string staged) =>
        $"[TechTree] the card image list now holds {now} for '{technology}' (it held {was} when this window last read it). The entry staged here, {staged}, " +
        "is kept. To use the saved one, enter those values in the Offset, Scale and Mirror rows.";

    /// <summary>An entry of the card image list as the window's notes name it: "-40, 12", or "-40, 12 at 120 percent mirrored".</summary>
    internal static string ArtText(ArtRules.Offset o) => $"{o.X}, {o.Y}" + (o.Scale != ArtRules.PlainScale ? $" at {o.Scale} percent" : "") + (o.Mirror ? " mirrored" : "");

    // A list that could not be READ (another program had the file) is looked at again when the window gets the focus:
    // the banner's own words are that it comes back by itself. The other failed states wait for Reload: asking again
    // costs a quarter of a second each time while a file is missing.
    void OnFocus()
    {
        if (_artVerdict != null && _artVerdict.Locked) { LoadArtOffsets(); Repaint(); }
    }

    // ── Effective (pending-over-base) accessors ───────────────────────────────
    int EffX(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.X.HasValue ? p.X.Value : n.BaseX;
    int EffY(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Y.HasValue ? p.Y.Value : n.BaseY;
    IReadOnlyList<string> EffPrereqs(TechTreeData.Node n) =>
        _pending.TryGetValue(n.Name, out var p) && p.Prereqs != null ? p.Prereqs : (IReadOnlyList<string>)n.BasePrereqs;
    int EffVisibility(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Visibility.HasValue ? p.Visibility.Value : n.BaseVisibility;
    bool Hidden(TechTreeData.Node n) => !TechTreeData.OnTechScreen(EffVisibility(n));
    /// <summary>The title as stored (staged or saved): the text, or a "%..." key.</summary>
    string EffTitle(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Title != null ? p.Title : (n.TitleKey ?? "");
    /// <summary>The title as the game would show it: a staged "%..." key translated where the project knows it.</summary>
    internal string EffLabel(TechTreeData.Node n)
    {
        if (!(_pending.TryGetValue(n.Name, out var p) && p.Title != null)) return n.Label ?? n.Name ?? "";
        return p.Title.StartsWith("%", StringComparison.Ordinal) && TechTreeData.TryLocalize(p.Title, out var text) ? text : p.Title;
    }
    /// <summary>What the Title field shows: the staged text, else the saved title as the game shows it (a key translated).</summary>
    internal string TitleShown(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Title != null ? p.Title : (n.Label ?? "");
    /// <summary>What the Description box shows: the staged text, else the saved description as the game shows it.</summary>
    internal string DescriptionShown(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Description != null ? p.Description : (n.Description ?? "");
    string EffDescription(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Description != null ? p.Description : (n.BaseDescription ?? "");
    /// <summary>The card's image as a Unity GUID text (staged or saved); null when none is named.</summary>
    internal string EffImage(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Image != null ? p.Image : n.ArtGuid;
    string EffEra(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.Era != null ? p.Era : (n.Era ?? "");
    /// <summary>The offset of the card's image as the list has it (0, 0 for a technology that is not in it).</summary>
    ArtRules.Offset SavedArt(TechTreeData.Node n) => _artOffsets.TryGetValue(n.Name, out var saved) ? saved : default(ArtRules.Offset);
    /// <summary>The offset of the card's image, staged or saved: X to the right and Y down, in the game's units.</summary>
    internal Vector2Int EffArt(TechTreeData.Node n)
    {
        var saved = SavedArt(n);
        _pending.TryGetValue(n.Name, out var p);
        return new Vector2Int(p?.ArtX ?? saved.X, p?.ArtY ?? saved.Y);
    }
    /// <summary>Whether the card's image is shown mirrored (left for right), staged or saved.</summary>
    internal bool EffMirror(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.ArtMirror.HasValue ? p.ArtMirror.Value : SavedArt(n).Mirror;
    /// <summary>How large the card's image is shown, in percent of the game's size, staged or saved.</summary>
    internal int EffScale(TechTreeData.Node n) => _pending.TryGetValue(n.Name, out var p) && p.ArtScale.HasValue ? p.ArtScale.Value : SavedArt(n).Scale;
    /// <summary>The whole entry as the window shows it: offset, scale and mirror.</summary>
    ArtRules.Offset EffArtEntry(TechTreeData.Node n) { var at = EffArt(n); return new ArtRules.Offset(at.x, at.y, EffMirror(n), EffScale(n)); }
    /// <summary>The game's index of that era (EraDefinition.EraIndex); -1 for a name the project has no era for.</summary>
    internal static int EraIndexOf(IList<TechTreeData.Era> eras, string name)
    {
        if (eras != null && !string.IsNullOrEmpty(name))
            foreach (var era in eras) if (era.Name == name) return era.Index;
        return -1;
    }
    // true = the technology waits for ALL its prerequisites (AND); false = the game's rule, any one (OR)
    bool EffRequireAll(TechTreeData.Node n) =>
        _pending.TryGetValue(n.Name, out var p) && p.RequireAll.HasValue ? p.RequireAll.Value : _requireAll.Contains(n.Name);

    bool IsEdited(TechTreeData.Node n) => _pending.ContainsKey(n.Name) || MovesTouch(n.Name);
    bool Dirty => _pending.Count > 0 || _unlockMoves.Count > 0;

    Pending Stage(TechTreeData.Node n)
    {
        if (!_pending.TryGetValue(n.Name, out var p)) _pending[n.Name] = p = new Pending();
        return p;
    }
    void DropIfClean(TechTreeData.Node n)
    {
        if (_pending.TryGetValue(n.Name, out var p) && p.IsEmpty) _pending.Remove(n.Name);
    }

    Vector2 W2S(float cx, float cy) => new Vector2(cx * COL * _zoom + _pan.x, cy * ROW * _zoom + _pan.y);
    // the same for a point in the game's units (a card is 310 x 116 of them, its left edge at TechTreeX * 74)
    Vector2 U2S(float ux, float uy) => new Vector2(ux * _zoom + _pan.x, uy * _zoom + _pan.y);
    // a card's rectangle on screen
    Rect NodeRect(TechTreeData.Node n)
    {
        Vector2 p = W2S(EffX(n), EffY(n));
        return new Rect(p.x, p.y, NODE_W * _zoom, NODE_H * _zoom);
    }

    // The tech tree is far wider than high. Like the game, the view opens on the tree's full HEIGHT at its left end;
    // the Frame All button shows the whole tree.
    void FrameAll(Rect canvas)
    {
        if (_nodes == null || _nodes.Count == 0) return;
        const float margin = 30f;
        // the tree's extent starts at 0, or lower where a card sits at a negative column or row
        float minX = Mathf.Min(0, _nodes.Min(EffX)), minY = Mathf.Min(0, _nodes.Min(EffY));
        float w = (_nodes.Max(EffX) - minX) * COL + NODE_W + 2 * margin;
        float h = (_nodes.Max(EffY) - minY) * ROW + NODE_H + 2 * margin;
        float zx = canvas.width / w, zy = canvas.height / h;
        if (_fitWholeTree)
        {
            _zoom = Mathf.Clamp(Mathf.Min(zx, zy), FIT_MIN_ZOOM, 2f);
            _pan = new Vector2(canvas.x + (canvas.width - w * _zoom) * 0.5f + (margin - minX * COL) * _zoom,
                               canvas.y + (canvas.height - h * _zoom) * 0.5f + (margin - minY * ROW) * _zoom);
        }
        else
        {
            _zoom = Mathf.Clamp(zy, FIT_MIN_ZOOM, 1f);
            _pan = new Vector2(canvas.x + (margin - minX * COL) * _zoom, canvas.y + (canvas.height - h * _zoom) * 0.5f + (margin - minY * ROW) * _zoom);
        }
        _fitWholeTree = false;
        _framed = true;
    }

    void OnGUI()
    {
        if (Event.current.type == EventType.MouseMove) Repaint();
        if (_atNextLayout != null && Event.current.type == EventType.Layout) { var act = _atNextLayout; _atNextLayout = null; act(); }
        _windowScreen = GUIUtility.GUIToScreenPoint(Vector2.zero);
        // the unlock drag's control: asked for in every event, so the id is the drag's own and no other control gets it
        _unlockControl = GUIUtility.GetControlID(UnlockDragHint, FocusType.Passive);
        if (_dropFocus && Event.current.type == EventType.Layout)
        { _dropFocus = false; GUIUtility.keyboardControl = 0; EditorGUIUtility.editingTextField = false; }
        // The Tech Requires All window (or this one) saved the list since this window read it: show the list as it is now.
        // Also when only its readability or staleness changed: "Keep it empty" and "Deploy the source" in the list's
        // window change those under the same version.
        if (Event.current.type == EventType.Layout
            && (TechRequireAllRegistry.LoadedVersion != _rulesVersion || TechRequireAllRegistry.LastLoadFailed != _rulesStoreFailed
                || TechRequireAllRegistry.LastLoadStale != _rulesStoreStale)) LoadRules();

        // ── Toolbar ──
        // Keep Apply reachable when docked or at the 500 px minimum width. With the links toggle the fixed-width
        // controls no longer fit one row; on the narrowest windows the two path groups need separate rows too.
        bool compactToolbar = position.width < 1100, narrowToolbar = position.width < 600;
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        GUI.backgroundColor = _editMode ? EDIT_DOT : Color.white;
        bool edit = GUILayout.Toggle(_editMode, new GUIContent(_editMode ? "● Edit: ON" : "Edit: OFF",
            "ON: drag a card or type its X / Y, hold Shift and drag to move its image, drag an unlock icon onto another card to move it there, switch it off in the game, switch OR / AND, add or remove prerequisites. Nothing is written until Save. OFF: look only."),
            EditorStyles.toolbarButton, GUILayout.Width(80));
        GUI.backgroundColor = Color.white;
        if (edit != _editMode) { _editMode = edit; EditorPrefs.SetBool(EditModeKey, edit); }
        if (GUILayout.Button("Reload", EditorStyles.toolbarButton, GUILayout.Width(60))) { TechTreeVanillaArt.RetryFailed(); Reload(keepView: true); }
        if (GUILayout.Button("Frame All", EditorStyles.toolbarButton, GUILayout.Width(70))) { _framed = false; _fitWholeTree = true; }
        bool vanillaLinks = GUILayout.Toggle(_vanillaLinks, VanillaLinksLabel, GUILayout.Width(VANILLA_LINKS_W));
        Rect vanillaLinksRect = GUILayoutUtility.GetLastRect();
        if (vanillaLinks != _vanillaLinks) { _vanillaLinks = vanillaLinks; EditorPrefs.SetBool(VanillaLinksKey, vanillaLinks); Repaint(); }
        if (narrowToolbar) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(EditorStyles.toolbar); }

        // Staged edits of a technology that is not in the tree right now cannot be saved: they are counted apart,
        // and Save is for the ones that can.
        int live = _byName == null ? 0 : StagedNames().Count(k => _byName.ContainsKey(k)), missing = _byName == null ? 0 : StagedNames().Count(k => !_byName.ContainsKey(k));
        using (new EditorGUI.DisabledScope(live == 0))
        {
            GUI.backgroundColor = live > 0 ? EDIT_DOT : Color.white;
            if (GUILayout.Button(new GUIContent(SaveLabel(live, missing), "Writes the staged edits into the assets and HAF's two lists (Tech Requires All, the card images' offsets). A Save is not part of Undo: Ctrl+Z does not take it back (Revert discards edits BEFORE they are saved)."),
                                 EditorStyles.toolbarButton, GUILayout.Width(missing > 0 ? 150 : 80)))
                CommitChanges();
            GUI.backgroundColor = Color.white;
        }
        using (new EditorGUI.DisabledScope(!Dirty))
            if (GUILayout.Button("Revert", EditorStyles.toolbarButton, GUILayout.Width(60))) RevertChanges();

        GUILayout.FlexibleSpace();
        if (compactToolbar && !narrowToolbar) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(EditorStyles.toolbar); }

        // reference (read-only archive) path — shared with the Index tool
        bool refMissing = !AssetDatabase.IsValidFolder(_refPath);
        EditorGUILayout.LabelField("Ref", GUILayout.Width(26));
        GUI.color = refMissing ? new Color(1f, 0.6f, 0.6f) : Color.white;
        string newRef = EditorGUILayout.TextField(_refPath, GUILayout.Width(170));
        GUI.color = Color.white;
        if (newRef != _refPath) { _refPath = newRef; TechTreeData.ReferenceFolder = _refPath; }
        if (GUILayout.Button("…", EditorStyles.toolbarButton, GUILayout.Width(24)))
        {
            string picked = EditorUtility.OpenFolderPanel("Reference (vanilla) folder", _refPath, "");
            if (!string.IsNullOrEmpty(picked))
            {
                // store as a project-relative path if inside the project
                string dataDir = Application.dataPath;
                if (picked.StartsWith(dataDir)) picked = "Assets" + picked.Substring(dataDir.Length);
                _refPath = picked; TechTreeData.ReferenceFolder = _refPath; Reload(keepView: true);
            }
        }

        if (narrowToolbar) { EditorGUILayout.EndHorizontal(); EditorGUILayout.BeginHorizontal(EditorStyles.toolbar); }
        EditorGUILayout.LabelField("Mod path", GUILayout.Width(55));
        string newPath = EditorGUILayout.TextField(_modPath, GUILayout.Width(200));
        if (newPath != _modPath) { _modPath = newPath; EditorPrefs.SetString(ModPathKey, _modPath); }
        if (GUILayout.Button("Apply", EditorStyles.toolbarButton, GUILayout.Width(50))) Reload(keepView: true);
        Rect applyRect = GUILayoutUtility.GetLastRect();
        EditorGUILayout.EndHorizontal();

        if (refMissing)
            EditorGUILayout.HelpBox("Reference folder not found — showing Databases content only (no vanilla fallback).", MessageType.Info);

        float top = (EditorStyles.toolbar.fixedHeight > 0 ? EditorStyles.toolbar.fixedHeight : 21f)
                    * (narrowToolbar ? 3 : compactToolbar ? 2 : 1);
        if (Event.current.type == EventType.Repaint) AfterToolbarDrawn?.Invoke(vanillaLinksRect, applyRect, top);
        Rect canvas = new Rect(0, top, position.width - SIDE_W - BAR, position.height - top - BAR);
        Rect side   = new Rect(position.width - SIDE_W, top, SIDE_W, position.height - top);

        if (!_framed) FrameAll(canvas);
        DrawScrollBars(canvas);
        HandleInput(canvas);
        DrawCanvas(canvas);
        DrawSide(side);
        DrawUnlockGhost(canvas);
    }

    /// <summary>The actual link toggle and Apply bounds on repaint, for the window drill.</summary>
    internal static Action<Rect, Rect, float> AfterToolbarDrawn;

    // ── Scroll bars ───────────────────────────────────────────────────────────
    /// <summary>
    /// The range one scroll bar covers: the tree's extent, widened to wherever the view is now. Panning past the tree
    /// (middle-mouse drag, zooming at the cursor) therefore never makes the bar pull the view back.
    /// </summary>
    internal static void ScrollRange(float contentMin, float contentMax, float view, float viewSize, out float lo, out float hi)
    {
        lo = Mathf.Min(contentMin, view);
        hi = Mathf.Max(contentMax, view + viewSize);
    }

    void DrawScrollBars(Rect canvas)
    {
        if (_nodes == null || _nodes.Count == 0 || canvas.width <= 0 || canvas.height <= 0) return;
        // The view's top-left corner and the tree's extent, both in the tree's own pixels at this zoom.
        float viewX = canvas.x - _pan.x, viewY = canvas.y - _pan.y;
        ScrollRange(Mathf.Min(0, _nodes.Min(EffX)) * COL * _zoom - SCROLL_MARGIN, (_nodes.Max(EffX) * COL + NODE_W) * _zoom + SCROLL_MARGIN,
                    viewX, canvas.width, out float loX, out float hiX);
        ScrollRange(Mathf.Min(0, _nodes.Min(EffY)) * ROW * _zoom - SCROLL_MARGIN, (_nodes.Max(EffY) * ROW + NODE_H) * _zoom + SCROLL_MARGIN,
                    viewY, canvas.height, out float loY, out float hiY);
        float newX = GUI.HorizontalScrollbar(new Rect(canvas.x, canvas.yMax, canvas.width, BAR), viewX, canvas.width, loX, hiX);
        float newY = GUI.VerticalScrollbar(new Rect(canvas.xMax, canvas.y, BAR, canvas.height), viewY, canvas.height, loY, hiY);
        // only a real move: the round trip through the bar may differ in the last bit, and that must not drift the view
        if (Mathf.Abs(newX - viewX) > 0.01f || Mathf.Abs(newY - viewY) > 0.01f)
        {
            _pan = new Vector2(canvas.x - newX, canvas.y - newY);
            Repaint();
        }
    }

    // ── Input ─────────────────────────────────────────────────────────────────
    void HandleInput(Rect canvas)
    {
        var e = Event.current;
        if (_unlockDragged != null && HandleUnlockDrag(e, canvas)) return;
        // End an active drag on ANY MouseUp, even outside the canvas — the early-return below used to skip the
        // MouseUp when the button was released over the side panel / outside the window, leaving a stale _dragNode:
        // the next drag then teleported that node by the old delta and silently staged a position edit (review
        // 2026-07-19). Releasing a drag out-of-bounds keeps the position it had at the last in-canvas drag event.
        if (e.rawType == EventType.MouseUp && _dragNode != null && !canvas.Contains(e.mousePosition))
        { _dragNode = null; Repaint(); return; }
        if (!canvas.Contains(e.mousePosition) && !_panning) return;

        if (e.type == EventType.ScrollWheel)
        {
            float old = _zoom;
            _zoom = Mathf.Clamp(_zoom * (1f - e.delta.y * 0.05f), MIN_ZOOM, 3f);
            Vector2 m = e.mousePosition;
            _pan = m - (m - _pan) * (_zoom / old);
            e.Use(); Repaint();
        }
        else if (e.type == EventType.MouseDown && (e.button == 2 || (e.button == 0 && e.alt)))
        { _panning = true; e.Use(); }
        else if (e.type == EventType.MouseDrag && _panning)
        { _pan += e.delta; e.Use(); Repaint(); }
        else if (e.type == EventType.MouseUp && _panning)
        { _panning = false; e.Use(); }
        else if (e.type == EventType.MouseDown && e.button == 0 && _editMode && !e.shift && UnlockAt(e.mousePosition, out var from, out var unlock))
        {
            // an icon of a card's unlock row: the card is selected, and a drag moves the icon, not the card
            _selected = from;
            GUIUtility.keyboardControl = 0;
            EditorGUIUtility.PingObject(from.Asset);
            Selection.activeObject = from.Asset;
            StartUnlockDrag(from, unlock);
            e.Use(); Repaint();
        }
        else if (e.type == EventType.MouseDown && e.button == 0)
        {
            var hit = _editMode && e.shift ? ArtNodeAt(e.mousePosition) ?? NodeAt(e.mousePosition) : NodeAt(e.mousePosition);
            if (hit != null)
            {
                _selected = hit;
                GUIUtility.keyboardControl = 0;   // a focused X / Y field would keep showing the previous node's number
                EditorGUIUtility.PingObject(hit.Asset);
                Selection.activeObject = hit.Asset;
                if (_editMode && ROW * _zoom >= DRAG_MIN_ROW)   // begin a potential position drag
                {
                    _dragNode = hit; _dragMoved = false;
                    _dragStartMouse = e.mousePosition;
                    // Shift held: the drag moves the card's image, in the game's units, and the card stays (also
                    // while the list cannot be read: the image then stays too, SetArtOffset refuses)
                    _dragArt = e.shift;
                    _dragStartX = _dragArt ? EffArt(hit).x : EffX(hit);
                    _dragStartY = _dragArt ? EffArt(hit).y : EffY(hit);
                }
                e.Use(); Repaint();
            }
        }
        else if (e.type == EventType.MouseDrag && _dragNode != null)
        {
            // a click that slips a pixel or two is a click
            if (!_dragMoved && (e.mousePosition - _dragStartMouse).sqrMagnitude < DRAG_START * DRAG_START) { e.Use(); return; }
            _dragMoved = true;
            if (_dragArt)
            {
                // one unit of the game is _zoom pixels here
                SetArtOffset(_dragNode, _dragStartX + Mathf.RoundToInt((e.mousePosition.x - _dragStartMouse.x) / _zoom),
                                        _dragStartY + Mathf.RoundToInt((e.mousePosition.y - _dragStartMouse.y) / _zoom));
                e.Use(); return;
            }
            int dx = Mathf.RoundToInt((e.mousePosition.x - _dragStartMouse.x) / (COL * _zoom));
            int dy = Mathf.RoundToInt((e.mousePosition.y - _dragStartMouse.y) / (ROW * _zoom));
            int nx = Mathf.Max(FloorOf(_dragNode.BaseX, _dragStartX), _dragStartX + dx);
            int ny = Mathf.Max(FloorOf(_dragNode.BaseY, _dragStartY), _dragStartY + dy);
            var p = Stage(_dragNode);
            p.X = nx != _dragNode.BaseX ? (int?)nx : null;   // snap; equal to base = no change
            p.Y = ny != _dragNode.BaseY ? (int?)ny : null;
            DropIfClean(_dragNode);
            e.Use(); Repaint();
        }
        else if (e.type == EventType.MouseUp && _dragNode != null)
        {
            _dragNode = null;
            e.Use(); Repaint();
        }
    }

    TechTreeData.Node NodeAt(Vector2 screen)
    {
        // cards can overlap (two rows apart is closer than a card is high): the one drawn last is on top
        TechTreeData.Node card = null;
        for (int i = _nodes.Count - 1; i >= 0 && card == null; i--)
            if (NodeRect(_nodes[i]).Contains(screen)) card = _nodes[i];
        if (card == null) return null;   // a click on the canvas beside the cards selects nothing, artwork or not
        // Over a card, an artwork is on top of it (they are drawn after every card): the last one drawn there wins.
        // The rectangles are the last repaint's, in the canvas's own coordinates (review of 2026-11-22).
        return ArtNodeAt(screen) ?? card;
    }

    TechTreeData.Node ArtNodeAt(Vector2 screen)
    {
        Vector2 local = screen - _artOrigin;
        for (int i = _artDraws.Count - 1; i >= 0; i--)
            if (_artDraws[i].Rect.Contains(local)) return _artDraws[i].Node;
        return null;
    }

    /// <summary>
    /// An icon of a card's unlock row under the point, as the last repaint drew it: on the top card there, artwork or
    /// not (an icon is a small target and its card's own; an artwork's transparent part often lies over it). Not the
    /// "+N" box, and not an entry without an effect behind it.
    /// </summary>
    internal bool UnlockAt(Vector2 screen, out TechTreeData.Node card, out TechTreeUnlocks.Unlock unlock)
    {
        card = null; unlock = null;
        for (int i = _nodes.Count - 1; i >= 0 && card == null; i--)
            if (NodeRect(_nodes[i]).Contains(screen)) card = _nodes[i];
        if (card == null) return false;
        Vector2 local = screen - _artOrigin;
        for (int i = _unlockDraws.Count - 1; i >= 0; i--)
        {
            var d = _unlockDraws[i];
            if (d.Node != card || !d.Rect.Contains(local)) continue;
            if (d.Unlock == null || d.Unlock.EffectIndex < 0) break;
            unlock = d.Unlock;
            return true;
        }
        card = null;
        return false;
    }

    /// <summary>The card a dragged unlock would go to at this point: an artwork counts as its card's.</summary>
    internal TechTreeData.Node DropTargetAt(Vector2 screen) => ArtNodeAt(screen) ?? NodeAt(screen);

    // ── Canvas ────────────────────────────────────────────────────────────────
    void DrawCanvas(Rect canvas)
    {
        EditorGUI.DrawRect(canvas, CANVAS);
        GUI.BeginClip(canvas);
        Rect local = new Rect(0, 0, canvas.width, canvas.height);
        Vector2 panSave = _pan; _pan -= new Vector2(canvas.x, canvas.y);

        // Everything below only draws; input is HandleInput's. Skipping the other events saves the per-card work
        // (styles, upper-casing, measuring) on each of them.
        if (Event.current.type != EventType.Repaint) { _pan = panSave; GUI.EndClip(); return; }

        bool showLabels = _zoom >= LABEL_MIN_ZOOM;

        _artOrigin = new Vector2(canvas.x, canvas.y);
        _cardsDrawn = 0;
        DrawEraSeparators(local);   // under the links and the cards, as in the game

        // links, routed as the game draws them with HAF's plugin (LinkPath), from the effective prerequisites
        if (Event.current.type == EventType.Repaint)
        {
            Handles.color = LINK;
            float width = Mathf.Clamp(1.5f * _zoom, 1f, 2.5f);
            foreach (var n in _nodes)
            {
                Rect to = NodeRect(n);
                bool toHidden = Hidden(n);
                foreach (var pr in EffPrereqs(n))
                {
                    if (!_byName.TryGetValue(pr, out var src)) continue;
                    Rect from = NodeRect(src);
                    // the game draws no link to or from a technology it does not show: faint here
                    Handles.color = toHidden || Hidden(src) ? new Color(LINK.r, LINK.g, LINK.b, LINK.a * HIDDEN_ALPHA) : LINK;
                    // a link stays inside the box around its two cards
                    if (!Rect.MinMaxRect(Mathf.Min(from.xMin, to.xMin), Mathf.Min(from.yMin, to.yMin), Mathf.Max(from.xMax, to.xMax), Mathf.Max(from.yMax, to.yMax)).Overlaps(local)) continue;
                    LinkPath(from, to, LINK_CURVE * _zoom, _linkPath, _vanillaLinks);
                    if (_linkPoints.Length < _linkPath.Count) _linkPoints = new Vector3[_linkPath.Count];
                    for (int i = 0; i < _linkPath.Count; i++) _linkPoints[i] = _linkPath[i];
                    Handles.DrawAAPolyLine(width, _linkPath.Count, _linkPoints);
                }
            }
            Handles.color = Color.white;
        }

        // cards
        float z = Mathf.Min(_zoom, 1.6f);
        var titleStyle = new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft, fontSize = Mathf.Clamp(Mathf.RoundToInt(15f * z), 6, 22),
            wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = GOLD }
        };
        var infoStyle = new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft, fontSize = Mathf.Clamp(Mathf.RoundToInt(11f * z), 6, 16),
            wordWrap = false, clipping = TextClipping.Clip, normal = { textColor = new Color(1, 1, 1, 0.7f) }
        };
        var nameStyle = new GUIStyle(infoStyle) { normal = { textColor = new Color(1, 1, 1, 0.38f) } };
        var andStyle = new GUIStyle(infoStyle) { fontStyle = FontStyle.Bold, normal = { textColor = AND_MARK } };
        var hiddenStyle = new GUIStyle(infoStyle) { fontStyle = FontStyle.Bold, normal = { textColor = HIDDEN_MARK } };
        var unknownStyle = new GUIStyle(infoStyle) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };

        // The artwork of a card is drawn after ALL the cards (the second loop below): nothing of any card may cross it
        // (the user, 2026-11-22: the title's line ran through the images). In the game the artwork is the last child
        // of its own card, over its title, the title's line and its unlock row; a card that comes later in the game's
        // list of technologies is drawn over an earlier card's artwork, which this window does not copy.
        _artDraws.Clear();
        _unlockDraws.Clear();
        CardTitlesDrawn.Clear();
        foreach (var n in _nodes)
        {
            Rect r = NodeRect(n);
            Rect artRect = ArtRect(r, EffArt(n), EffScale(n));
            if (!r.Overlaps(local) && !((n.ArtNamed || EffImage(n) != n.ArtGuid) && artRect.Overlaps(local))) continue;

            bool selected = n == _selected;
            bool hidden = Hidden(n);
            float fade = hidden ? HIDDEN_ALPHA : 1f;   // a technology without a card in the game is faint, and says OFF or HIDDEN
            float radius = 5f * _zoom;
            // the card: fill, then the thin gold edge (brighter and thicker on the selected one)
            Color fill = selected ? CARD_SELECTED : CARD, edge = selected ? GOLD : CARD_EDGE;
            fill.a *= fade; if (!selected) edge.a *= fade;
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, fill, 0, radius);
            GUI.DrawTexture(r, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, edge, selected ? 2f : 1f, radius);
            _cardsDrawn++;
            GUI.color = new Color(1f, 1f, 1f, fade);   // the texts; reset at the end of this card

            // the artwork, over the card's right end and standing out of it: remembered, drawn after the cards
            if (TryArt(n, out var art, out var artUv, out float artAspect))
                _artDraws.Add(new ArtDraw { Rect = FitInside(artRect, artAspect), Texture = art, Uv = EffMirror(n) ? MirroredUv(artUv) : artUv, Fade = fade, Node = n });

            float pad = 10f * _zoom;
            float titleH = 0.29f * r.height;   // the game's title band: the divider sits at 29% of the card's height

            // markers: modded on disk (blue bar inside the left edge) + unsaved edit (amber dot, top right)
            if (n.AnyModded)
                EditorGUI.DrawRect(new Rect(r.x + 1, r.y + radius, Mathf.Max(2f, 3f * _zoom), r.height - 2 * radius), MOD_BADGE);
            if (IsEdited(n))
            {
                float d = Mathf.Max(5f, 8f * _zoom);
                GUI.DrawTexture(new Rect(r.xMax - d - pad * 0.5f, r.y + (titleH - d) * 0.5f, d, d), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, EDIT_DOT, 0, d * 0.5f);
            }

            if (!showLabels) { GUI.color = Color.white; continue; }

            // title, upper case as in the game, over the divider. The game does not shrink or cut a long title: its
            // label grows to the text's width and runs on under the artwork, which covers it (the review of
            // 2026-11-22, the game's Title label: autoAdjustWidth without a maximum). The same here.
            string cardTitle = CardTitle(n);
            CardTitlesDrawn[n.Name] = cardTitle;
            GUI.Label(new Rect(r.x + pad, r.y, r.width - 2 * pad - (IsEdited(n) ? 10f * _zoom : 0), titleH), cardTitle, titleStyle);
            EditorGUI.DrawRect(new Rect(r.x + pad, r.y + titleH, r.width - 2 * pad, 1f), new Color(1f, 1f, 1f, 0.22f));

            // under it, where the game shows the turns: era and tier, and the AND rule where it has an effect
            float rowH = 0.24f * r.height;
            var info = new Rect(r.x + pad, r.y + titleH + 2f * _zoom, r.width - 2 * pad, rowH);
            string eraTier = CardEraTier(n);
            GUI.Label(info, eraTier, infoStyle);
            // the marks, right behind era and tier: the card's right end belongs to the artwork
            float used = infoStyle.CalcSize(new GUIContent(eraTier)).x + 8f * _zoom;
            if (!_rulesUnreadable && EffRequireAll(n) && EffPrereqs(n).Count >= 2)
            {
                GUI.Label(new Rect(info.x + used, info.y, info.width - used, info.height), "AND", andStyle);
                used += andStyle.CalcSize(new GUIContent("AND")).x + 6f * _zoom;
            }
            if (hidden)
            {
                GUI.color = Color.white;   // the mark itself is not faint
                // OFF = Never, not in the game at all; HIDDEN = in the game, only without a card on its tech screen
                GUI.Label(new Rect(info.x + used, info.y, info.width - used, info.height), EffVisibility(n) == TechTreeData.VisibilityNever ? "OFF" : "HIDDEN", hiddenStyle);
                GUI.color = new Color(1f, 1f, 1f, fade);
            }
            // the internal name, faint, behind the marks (the bottom of the card is the unlock row's). Every name
            // starts with "Technology_": left out, so the part that tells the names apart has room.
            if (hidden) used += hiddenStyle.CalcSize(new GUIContent(EffVisibility(n) == TechTreeData.VisibilityNever ? "OFF" : "HIDDEN")).x + 6f * _zoom;
            if (_zoom >= NAME_MIN_ZOOM && info.x + used < r.xMax - pad - 20f * _zoom)
                GUI.Label(new Rect(info.x + used, info.y, r.xMax - pad - info.x - used, info.height), ShortName(n.Name), nameStyle);

            // what the technology unlocks, where the game's card shows it: a row of icons along the bottom (as the
            // staged moves make it)
            var unlocks = EffUnlocks(n);
            if (unlocks.Count > 0 && r.Overlaps(local))
            {
                foreach (var box in PlanUnlockRow(r, unlocks))
                {
                    _unlockDraws.Add(new UnlockDraw { Rect = box.Rect, Node = n, Unlock = box.Unlock });
                    if (_editMode && box.Unlock != null && box.Unlock.EffectIndex >= 0) EditorGUIUtility.AddCursorRect(box.Rect, MouseCursor.Pan);
                    // the entries of the effect being dragged: faint where they are now
                    bool dragged = _unlockDragged != null && _unlockMoved && n == _unlockFrom && box.Unlock != null && box.Unlock.EffectIndex == _unlockDragged.EffectIndex;
                    float boxFade = dragged ? 0.3f : 1f;
                    Color frame = box.Unlock == null ? UNLOCK_OTHER : UnlockFrame(box.Unlock.Kind); frame.a *= fade * boxFade;
                    // an entry only another culture gets: an amber edge, and its picture faint
                    Color boxEdge = box.Cultural ? new Color(AND_MARK.r, AND_MARK.g, AND_MARK.b, 0.9f * fade * boxFade) : new Color(1f, 1f, 1f, 0.3f * fade * boxFade);
                    GUI.color = Color.white;
                    GUI.DrawTexture(box.Rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, frame, 0, 3f * _zoom);
                    GUI.DrawTexture(box.Rect, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, boxEdge, 1f, 3f * _zoom);
                    GUI.color = new Color(1f, 1f, 1f, fade * boxFade * (box.Cultural ? 0.55f : 1f));
                    float inset = 2f * _zoom;
                    var inner = new Rect(box.Rect.x + inset, box.Rect.y + inset, box.Rect.width - 2 * inset, box.Rect.height - 2 * inset);
                    if (box.Unlock == null) GUI.Label(box.Rect, "+" + box.More, unknownStyle);
                    else if (TryIcon(box.Unlock, out var icon, out float iconAspect)) GUI.DrawTexture(FitInside(inner, iconAspect), icon, ScaleMode.StretchToFill, true);
                    else GUI.Label(box.Rect, "?", unknownStyle);   // an unlock without an icon is still an unlock
                }
            }
            GUI.color = Color.white;
        }

        // the artworks, on top of every card
        foreach (var draw in _artDraws)
        {
            GUI.color = new Color(1f, 1f, 1f, draw.Fade);
            GUI.DrawTextureWithTexCoords(draw.Rect, draw.Texture, draw.Uv, true);
        }
        GUI.color = Color.white;
        // the selected card's gold edge once more, over them: an artwork of a neighbouring card covered it (review B)
        if (_selected != null && _byName != null && _byName.ContainsKey(_selected.Name))
        {
            Rect sel = NodeRect(_selected);
            if (sel.Overlaps(local))
                GUI.DrawTexture(sel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, GOLD, 2f, 5f * _zoom);
        }
        // the card a dragged unlock would go to: a green edge (grey over the card it comes from: no move)
        if (_unlockDragged != null && _unlockMoved && _unlockTarget != null && _byName.ContainsKey(_unlockTarget.Name))
        {
            Rect at = NodeRect(_unlockTarget);
            if (at.Overlaps(local))
                GUI.DrawTexture(at, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, _unlockTarget == _unlockFrom ? DROP_SAME : DROP, 3f, 5f * _zoom);
        }

        _pan = panSave;
        GUI.EndClip();
        AfterCanvasDrawn?.Invoke(this);
    }

    /// <summary>Called when a repaint has drawn the canvas (for the drill, which reads the window's pixels there).</summary>
    internal static Action<TechTreeWindow> AfterCanvasDrawn;

    /// <summary>The titles the last repaint drew on the cards, by technology (for the drill).</summary>
    internal readonly Dictionary<string, string> CardTitlesDrawn = new Dictionary<string, string>(StringComparer.Ordinal);

    struct ArtDraw { public Rect Rect; public Texture Texture; public Rect Uv; public float Fade; public TechTreeData.Node Node; }
    /// <summary>The same part of the texture read right to left: the picture mirrored, in its own place (the game turns the texture scale over about the image's centre, editor/TechCardArtRules.cs).</summary>
    internal static Rect MirroredUv(Rect uv) => new Rect(uv.xMax, uv.y, -uv.width, uv.height);
    readonly List<ArtDraw> _artDraws = new List<ArtDraw>();
    // the unlock rows' boxes as the last repaint drew them, in the canvas's coordinates (UnlockAt)
    internal struct UnlockDraw { public Rect Rect; public TechTreeData.Node Node; public TechTreeUnlocks.Unlock Unlock; }
    readonly List<UnlockDraw> _unlockDraws = new List<UnlockDraw>();
    internal IReadOnlyList<UnlockDraw> UnlockDraws => _unlockDraws;
    Vector2 _artOrigin;   // where the canvas's clip started in the window when the artworks were drawn (NodeAt)
    /// <summary>The title as a card shows it: upper case, as in the game, from the STAGED title.</summary>
    internal string CardTitle(TechTreeData.Node n) => EffLabel(n).ToUpperInvariant();

    /// <summary>The era and tier as a card shows them ("E5 · T3"), from the STAGED era.</summary>
    internal string CardEraTier(TechTreeData.Node n)
    {
        string era = EffEra(n);
        return ShortEra(era) + (string.IsNullOrEmpty(era) || string.IsNullOrEmpty(n.Tier) ? "" : " · ") + ShortTier(n.Tier);
    }

    // ── Era separators ────────────────────────────────────────────────────────
    /// <summary>One separator of the tech screen: between the era of that index and the next, at X in the game's units.</summary>
    internal struct EraSeparator { public int LeftEra; public float X; }

    /// <summary>
    /// Where the game puts its era separators (TechnologyScreen.DoBindAll and BindAllSeparators). Per era index: the
    /// left edge of its leftmost card and the right edge of its rightmost, over the cards the screen SHOWS. Between
    /// two consecutive indices that both have a card: one separator, halfway between the right end of the earlier
    /// era and the left end of the later one. Where the eras overlap that is inside the overlap, as in the game.
    /// `cards` = era index and left edge (TechTreeX * 74) of each shown card; an index outside 0..eraCount-1 is no era.
    /// </summary>
    internal static List<EraSeparator> EraSeparators(IEnumerable<KeyValuePair<int, float>> cards, int eraCount)
    {
        var separators = new List<EraSeparator>();
        if (eraCount < 2) return separators;
        var min = new float[eraCount]; var max = new float[eraCount]; var count = new int[eraCount];
        for (int i = 0; i < eraCount; i++) { min[i] = float.MaxValue; max[i] = float.MinValue; }
        foreach (var card in cards)
        {
            int era = card.Key;
            if (era < 0 || era >= eraCount) continue;
            min[era] = Mathf.Min(min[era], card.Value);
            max[era] = Mathf.Max(max[era], card.Value + NODE_W);
            count[era]++;
        }
        for (int k = 0; k < eraCount - 1; k++)
            if (count[k] > 0 && count[k + 1] > 0)
                separators.Add(new EraSeparator { LeftEra = k, X = (max[k] + min[k + 1]) * 0.5f });
        return separators;
    }

    /// <summary>The game's FormatUtils.ToRoman: "" for 0 (the era before the first has no numeral).</summary>
    internal static string ToRoman(int number)
    {
        if (number <= 0 || number > 3999) return "";
        int[] values = { 1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1 };
        string[] signs = { "M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I" };
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < values.Length; i++)
            while (number >= values[i]) { sb.Append(signs[i]); number -= values[i]; }
        return sb.ToString();
    }

    /// <summary>A point of a separator's line at height `y`: through (x + ERA_LINE_SHIFT, ERA_LABEL_Y), leaning right towards the top.</summary>
    internal static Vector2 EraLinePoint(float x, float y) => new Vector2(x + ERA_LINE_SHIFT + (ERA_LABEL_Y - y) * ERA_SLANT, y);

    /// <summary>
    /// The separators as the window would draw them now: from the cards the game's tech screen shows (a technology
    /// that is on the screen and has a UI mapper), at their staged eras and columns.
    /// </summary>
    internal List<EraSeparator> EraSeparatorsNow()
    {
        var cards = new List<KeyValuePair<int, float>>();
        int eraCount = 0;
        foreach (var era in _eras) eraCount = Mathf.Max(eraCount, era.Index + 1);
        foreach (var n in _nodes)
        {
            if (Hidden(n) || n.ActiveMapper == null) continue;   // the game binds no item for these
            cards.Add(new KeyValuePair<int, float>(EraIndexOf(_eras, EffEra(n)), EffX(n) * COL));
        }
        return EraSeparators(cards, eraCount);
    }

    /// <summary>What the last repaint drew of the era separators, in the window's coordinates (for the drill).</summary>
    internal sealed class SeparatorDraw
    {
        public int LeftEra;
        public Vector2 LineTop, LineBottom;         // the whole line's ends, drawn or not
        public int PiecesDrawn; public float MaxAlpha, MinAlpha = 1f, Width;
        public string LeftText, RightText; public Vector2 LeftLabel, RightLabel;
        public int FontSize; public float LabelAlpha;
        public int CardsDrawnBefore;                // how many cards were already drawn: 0 = under the cards
    }
    internal readonly List<SeparatorDraw> SeparatorDraws = new List<SeparatorDraw>();
    int _cardsDrawn;

    void DrawEraSeparators(Rect local)
    {
        SeparatorDraws.Clear();
        if (_eras.Count < 2) return;
        var separators = EraSeparatorsNow();
        if (separators.Count == 0) return;
        Vector2 origin = new Vector2(_artOrigin.x, _artOrigin.y);   // the clip's place in the window
        float width = Mathf.Clamp(1.5f * _zoom, 1f, 2.5f);
        // the numerals: the game's size where that is ERA_LABEL_MIN or more, and the game's box and gap at that size
        int fontSize = Mathf.Clamp(Mathf.RoundToInt(ERA_LABEL_SIZE * _zoom), ERA_LABEL_MIN, 255);
        float scale = fontSize / ERA_LABEL_SIZE;
        float faint = Mathf.Lerp(ERA_NUMBER_SMALL_ALPHA, ERA_NUMBER.a, Mathf.InverseLerp(ERA_LABEL_MIN, ERA_LABEL_SIZE, fontSize));
        var numberStyle = new GUIStyle(EditorStyles.label) { alignment = TextAnchor.MiddleCenter, fontSize = fontSize, wordWrap = false, clipping = TextClipping.Overflow,
                                                             normal = { textColor = new Color(ERA_NUMBER.r, ERA_NUMBER.g, ERA_NUMBER.b, faint) } };
        Vector2 half = new Vector2(75f, 65f) * scale;   // the game's label box is 150 x 130 at size 100
        float offset = ERA_LABEL_OFFSET * scale;
        // the height: at the view's top, but never past the line's ends (in the game's units, then back on screen)
        float labelUnitY = Mathf.Clamp((local.yMin + ERA_LABEL_TOP_GAP + half.y - _pan.y) / _zoom, ERA_LINE_TOP, ERA_LINE_BOTTOM);
        const int pieces = 20;
        foreach (var separator in separators)
        {
            var record = new SeparatorDraw { LeftEra = separator.LeftEra, CardsDrawnBefore = _cardsDrawn };
            Vector2 top = EraLinePoint(separator.X, ERA_LINE_TOP), bottom = EraLinePoint(separator.X, ERA_LINE_BOTTOM);
            record.LineTop = U2S(top.x, top.y) + origin; record.LineBottom = U2S(bottom.x, bottom.y) + origin;
            SeparatorDraws.Add(record);
            // the line fades in over its first third and out over its last (the prefab's alpha keys: 0.3 and 0.7)
            for (int i = 0; i < pieces; i++)
            {
                float t0 = i / (float)pieces, t1 = (i + 1) / (float)pieces, t = (t0 + t1) * 0.5f;
                float alpha = t < 0.3f ? t / 0.3f : t > 0.7f ? (1f - t) / 0.3f : 1f;
                Vector2 a = EraLinePoint(separator.X, Mathf.Lerp(ERA_LINE_TOP, ERA_LINE_BOTTOM, t0)), b = EraLinePoint(separator.X, Mathf.Lerp(ERA_LINE_TOP, ERA_LINE_BOTTOM, t1));
                Vector2 sa = U2S(a.x, a.y), sb = U2S(b.x, b.y);
                if (Mathf.Max(sa.x, sb.x) < local.xMin || Mathf.Min(sa.x, sb.x) > local.xMax || sb.y < local.yMin || sa.y > local.yMax) continue;
                Handles.color = new Color(ERA_LINE.r, ERA_LINE.g, ERA_LINE.b, ERA_LINE.a * alpha);
                Handles.DrawAAPolyLine(width, sa, sb);
                record.PiecesDrawn++; record.MaxAlpha = Mathf.Max(record.MaxAlpha, Handles.color.a); record.MinAlpha = Mathf.Min(record.MinAlpha, Handles.color.a); record.Width = width;
            }
            Vector2 onLine = EraLinePoint(separator.X, labelUnitY), at = U2S(onLine.x, onLine.y);
            Vector2 left = new Vector2(at.x - offset, at.y), right = new Vector2(at.x + offset, at.y);
            string leftText = ToRoman(separator.LeftEra), rightText = ToRoman(separator.LeftEra + 1);
            GUI.Label(new Rect(left.x - half.x, left.y - half.y, 2 * half.x, 2 * half.y), leftText, numberStyle);
            GUI.Label(new Rect(right.x - half.x, right.y - half.y, 2 * half.x, 2 * half.y), rightText, numberStyle);
            record.LeftText = leftText; record.RightText = rightText; record.FontSize = fontSize; record.LabelAlpha = faint;
            record.LeftLabel = left + origin; record.RightLabel = right + origin;
        }
        Handles.color = Color.white;
    }

    // ── Artwork ───────────────────────────────────────────────────────────────
    readonly Dictionary<string, Texture> _art = new Dictionary<string, Texture>();   // asset path -> texture, loaded when first drawn

    // The card's image: the project's own file, else the game's own from its atlases. `uv` is the part of the
    // texture to draw, `aspect` the image's width over its height.
    bool TryArt(TechTreeData.Node n, out Texture tex, out Rect uv, out float aspect)
    {
        string guid = EffImage(n);
        if (guid == n.ArtGuid) return TryImage(n.ArtPath, n.ArtGuid, out tex, out uv, out aspect);
        string path = string.IsNullOrEmpty(guid) ? null : AssetDatabase.GUIDToAssetPath(guid);   // a staged image: a file of the project, or one of the game's own
        return TryImage(string.IsNullOrEmpty(path) ? null : path, guid, out tex, out uv, out aspect);
    }

    // One image of a UI mapper: the project's own file by its path, else the game's own by its GUID from the atlases.
    bool TryImage(string path, string guid, out Texture tex, out Rect uv, out float aspect)
    {
        tex = null; uv = new Rect(0, 0, 1, 1); aspect = 1f;
        if (!string.IsNullOrEmpty(path))
        {
            if (!_art.TryGetValue(path, out tex)) _art[path] = tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
            if (tex != null) { aspect = tex.height > 0 ? tex.width / (float)tex.height : 1f; return true; }
        }
        if (TechTreeVanillaArt.TryRegion(guid, out var region))
        {
            tex = TechTreeVanillaArt.Atlas(region.Output);
            if (tex != null) { uv = region.Uv; aspect = region.Height > 0 ? region.Width / (float)region.Height : 1f; return true; }
        }
        return false;
    }

    // An unlock's icon: the project's own file by its path, else the game's own as a small texture of its own
    // (TechTreeVanillaArt.Icon: a white shape for a pictogram, a copy with mip levels for a colour icon).
    bool TryIcon(TechTreeUnlocks.Unlock u, out Texture tex, out float aspect)
    {
        tex = null; aspect = 1f;
        string path = u.ImagePath;
        if (!string.IsNullOrEmpty(path))
        {
            if (!_art.TryGetValue(path, out tex)) _art[path] = tex = AssetDatabase.LoadAssetAtPath<Texture>(path);
        }
        if (tex == null) tex = TechTreeVanillaArt.Icon(u.ImageGuid);
        if (tex == null) return false;
        aspect = tex.height > 0 ? tex.width / (float)tex.height : 1f;
        return true;
    }

    /// <summary>One box of a card's unlock row, as it is decided before anything is drawn.</summary>
    internal struct UnlockBox
    {
        public Rect Rect;
        public TechTreeUnlocks.Unlock Unlock;   // null for the "+N" box
        public int More;                        // the "+N" box: how many entries did not fit
        public bool Cultural;                   // an entry only other cultures get: drawn with the amber edge
    }

    /// <summary>
    /// A card's unlock row: the entries the game draws an icon for, in Read's order, in the rectangles that fit the
    /// card (six on the game's card). When there are more, the last rectangle says how many are left out.
    /// </summary>
    internal static List<UnlockBox> PlanUnlockRow(Rect card, IList<TechTreeUnlocks.Unlock> unlocks)
    {
        var shown = new List<TechTreeUnlocks.Unlock>();
        foreach (var u in unlocks) if (u.NotShown == null) shown.Add(u);
        var rects = UnlockRects(card, shown.Count);
        var row = new List<UnlockBox>(rects.Count);
        for (int i = 0; i < rects.Count; i++)
        {
            bool last = i == rects.Count - 1 && shown.Count > rects.Count;
            row.Add(last ? new UnlockBox { Rect = rects[i], More = shown.Count - rects.Count + 1 }
                         : new UnlockBox { Rect = rects[i], Unlock = shown[i], Cultural = shown[i].OnlyFor != null });
        }
        return row;
    }

    /// <summary>
    /// Where the icons of a card's unlock row go: squares along the card's bottom from its left, as many of `count` as
    /// fit before the card's right edge (six on the game's 310-wide card).
    /// </summary>
    internal static List<Rect> UnlockRects(Rect card, int count)
    {
        var rects = new List<Rect>();
        float s = card.width / NODE_W, side = UNLOCK_SIDE * s, x = card.x + UNLOCK_LEFT * s, y = card.yMax - (UNLOCK_BOTTOM + UNLOCK_SIDE) * s;
        for (int i = 0; i < count && x + side <= card.xMax - 2f * s; i++, x += side + UNLOCK_GAP * s)
            rects.Add(new Rect(x, y, side, side));
        return rects;
    }

    static Color UnlockFrame(TechTreeUnlocks.Kind kind) =>
        kind == TechTreeUnlocks.Kind.Unit ? UNLOCK_UNIT : kind == TechTreeUnlocks.Kind.Extension ? UNLOCK_EXTENSION
        : kind == TechTreeUnlocks.Kind.Infrastructure ? UNLOCK_INFRASTRUCTURE : UNLOCK_OTHER;

    /// <summary>What kind of thing an unlock is, in a word, for the side strip's list.</summary>
    internal static string UnlockWord(TechTreeUnlocks.Unlock u)
    {
        switch (u.Effect)
        {
            case "UnlockConstructible": return u.Kind == TechTreeUnlocks.Kind.Unit ? "Unit" : u.Kind == TechTreeUnlocks.Kind.Extension ? "District" : "Infrastructure";
            case "UnlockSettlementStartingPackage": return "Starting package";
            case "ApplyDescriptor": return "Bonus";
            case "AddEmpireBattleAbility": return "Battle ability";
            case "UnlockResource": return "Resource";
            case "ApplyCostModifier": return "Cost";
            case "UnlockAction": return "Action";
            case "ProhibitAction": return "Prohibits";
            case "AddFame": return "Fame";
            case "ResetAllCivics": return "Civics";
            case "UpgradeAllRoads": return "Roads";
            default: return u.Effect;
        }
    }

    /// <summary>The heading of the side strip's list: what a card shows, and what it does not.</summary>
    internal static string UnlockHeader(IList<TechTreeUnlocks.Unlock> unlocks)
    {
        int row = 0, cultural = 0, none = 0;
        foreach (var u in unlocks) { if (u.NotShown != null) none++; else if (u.OnlyFor != null) cultural++; else row++; }
        string head = "Unlocks (" + row + ")";
        if (cultural > 0) head += " + " + cultural + " for other cultures";
        if (none > 0) head += " + " + none + " without an icon in the game";
        return head + ":";
    }

    /// <summary>A culture's name as the side strip writes it: without the data's "Civilization_" prefix.</summary>
    internal static string CultureWord(string culture) =>
        culture != null && culture.StartsWith("Civilization_", StringComparison.Ordinal) ? culture.Substring("Civilization_".Length) : (culture ?? "");

    static string Cultures(string[] cultures) => string.Join(", ", cultures.Select(CultureWord));

    /// <summary>
    /// The side strip's lines for one unlock: the entry, then one line per constructible other cultures get instead.
    /// `icon` = why no icon shows for an entry that should have one ("" when one shows, or when the entry has none
    /// to show by the game's own rule).
    /// </summary>
    internal static List<string> UnlockLines(TechTreeUnlocks.Unlock u, string icon)
    {
        var lines = new List<string>();
        string name = string.IsNullOrEmpty(u.Title) ? (u.ElementName != "" ? u.ElementName : "(no name)") : u.Title;
        string line = UnlockWord(u) + " · " + name;
        if (u.ElementName != "" && u.Title != u.ElementName) line += "  (" + u.ElementName + ")";
        if (u.OnlyFor != null) line += "  — ONLY for " + (u.OnlyFor.Length > 0 ? Cultures(u.OnlyFor) : "some cultures") + ": the game shows it to no other culture";
        if (u.Dlc != "") line += "  — needs " + u.Dlc;
        if (u.NotShown != null) line += "  — the game shows NO icon: " + u.NotShown;
        else if (!u.MapperFound) line += "  — no UI mapper '" + u.MapperName + "' in the project: a blank icon";
        else if (u.ImageGuid == null) line += "  — its UI mapper names no icon: a blank icon";
        else if (!string.IsNullOrEmpty(icon)) line += "  — icon not shown here: " + icon;
        lines.Add(line);
        foreach (var other in u.Others)
            lines.Add("      " + (other.Cultures.Length > 0 ? Cultures(other.Cultures) + " get" : "also named:") + " " + other.Title + (other.Title != other.Name ? "  (" + other.Name + ")" : ""));
        return lines;
    }

    /// <summary>The largest rectangle of that aspect (width over height) inside `box`, centred.</summary>
    internal static Rect FitInside(Rect box, float aspect)
    {
        if (aspect <= 0f) return box;
        float w = box.width, h = w / aspect;
        if (h > box.height) { h = box.height; w = h * aspect; }
        return new Rect(box.center.x - w * 0.5f, box.center.y - h * 0.5f, w, h);
    }

    /// <summary>
    /// Where a card's artwork goes, as the game's card prefab places its "Artwork": a 200 x 200 square on a 310 x 116
    /// card, from 200 right of the card's left edge and 60 above its top. So it stands 90 beyond the card's right
    /// edge, 60 above it and 24 below it.
    /// </summary>
    internal static Rect ArtRect(Rect card) => ArtRect(card, Vector2Int.zero);

    /// <summary>
    /// The same box moved by a technology's offset (X to the right, Y down, in the game's units) and scaled about its
    /// centre (percent of the game's size): the one rule the
    /// plugin's hook writes into the game's card too (editor/TechCardArtRules.cs, Patches/TechCardArtPatch.cs).
    /// </summary>
    internal static Rect ArtRect(Rect card, Vector2Int offset, int percent = ArtRules.PlainScale)
    {
        ArtRules.Box(card.x, card.y, card.width / NODE_W, new ArtRules.Offset(offset.x, offset.y, false, percent), out float left, out float top, out float side);
        return new Rect(left, top, side, side);
    }

    readonly List<Vector2> _linkPath = new List<Vector2>();
    Vector3[] _linkPoints = new Vector3[16];

    /// <summary>
    /// The path of one link from the prerequisite's card to the technology's card, as the game draws it WITH HAF's
    /// plugin: TechLinkRules.Plan, the one rule the plugin's hook writes into the game's path too
    /// (Patches/TechLinkPatch.cs), with the Bezier elbow cut into line pieces.
    ///  - The two cards share some height: one straight horizontal line, at the middle of the shared part, between
    ///    the two edges that face each other.
    ///  - They share none: out of the first card's top or bottom edge at its middle (the edge that faces the second
    ///    card), straight up or down to the height of the second card's middle, round the elbow, then horizontal to the
    ///    second card's nearer side edge. The elbow's radius is cut down to the room there is. This needs the second
    ///    card's side edge to be one elbow away from the first card's middle; where it is not (the cards sit above
    ///    each other), the link is one vertical line at the middle of the width they share.
    ///  - The cards overlap: centre to centre.
    /// The game WITHOUT the plugin draws centre to centre whenever the second card does not start right of the first
    /// one's end (it logs "right-to-left links are not handled"): the slanted lines this rule replaces.
    /// <paramref name="gameAlone"/> draws that instead (TechLinkRules.GameAlone): the window's "Vanilla links" box.
    /// </summary>
    internal static void LinkPath(Rect start, Rect end, float curve, List<Vector2> path, bool gameAlone = false)
    {
        path.Clear();
        var from0 = new HumankindAssetFramework.TechLinkRules.Box(start.xMin, start.yMin, start.xMax, start.yMax);
        var to0 = new HumankindAssetFramework.TechLinkRules.Box(end.xMin, end.yMin, end.xMax, end.yMax);
        var route = gameAlone ? HumankindAssetFramework.TechLinkRules.GameAlone(from0, to0, curve)
                              : HumankindAssetFramework.TechLinkRules.Plan(from0, to0, curve);
        var from = new Vector2(route.FromX, route.FromY);
        var to = new Vector2(route.ToX, route.ToY);
        path.Add(from);
        if (route.Elbow)
        {
            var elbow = new Vector2(route.CornerX, route.CornerY);
            var before = new Vector2(route.BeforeX, route.BeforeY);
            var after = new Vector2(route.AfterX, route.AfterY);
            path.Add(before);
            // the game's corner: a cubic Bezier from `before` to `after` with both control points on the elbow
            for (int i = 1; i < CORNER_STEPS; i++)
            {
                float t = i / (float)CORNER_STEPS, u = 1f - t;
                path.Add(u * u * u * before + 3f * u * t * elbow + t * t * t * after);
            }
            path.Add(after);
        }
        path.Add(to);
    }

    // ── Side strip ────────────────────────────────────────────────────────────
    Vector2 _sideScroll;
    Vector2 _windowScreen;   // the window's top left corner in screen points, for the rectangles below
    /// <summary>A rectangle of the side strip (in its scroll view's coordinates) in the window's coordinates.</summary>
    Rect InWindow(Rect r) => new Rect(GUIUtility.GUIToScreenPoint(r.position) - _windowScreen, r.size);
    // where the last repaint drew the side strip's unlock rows and its Take back buttons, in the window's coordinates
    // (for the drill, which presses them as a person does)
    internal readonly List<KeyValuePair<Rect, TechTreeUnlocks.Unlock>> SideUnlockRows = new List<KeyValuePair<Rect, TechTreeUnlocks.Unlock>>();
    internal readonly List<KeyValuePair<Rect, string>> TakeBackButtons = new List<KeyValuePair<Rect, string>>();
    internal Rect SideRect { get; private set; }
    /// <summary>The width the side strip's rows get: the strip without its frame and the room of a vertical scroll bar.</summary>
    internal static float SideContentWidth(float stripWidth) => Mathf.Max(60f, stripWidth - 28f);
    void DrawSide(Rect side)
    {
        if (Event.current.type == EventType.Repaint) { SideUnlockRows.Clear(); TakeBackButtons.Clear(); SideRect = side; }
        GUILayout.BeginArea(side, EditorStyles.helpBox);
        // The strip scrolls up and down only, and its content is laid out to the strip's own width. Before, one row
        // that asked for more (the Shift button's text) gave the strip a horizontal bar, and scrolled along it the
        // left end of every row was out of sight (the user's screenshot, 2026-11-22).
        _sideScroll.x = 0;
        _sideScroll = EditorGUILayout.BeginScrollView(_sideScroll, false, false, GUIStyle.none, GUI.skin.verticalScrollbar, GUIStyle.none);
        EditorGUILayout.BeginVertical(GUILayout.Width(SideContentWidth(side.width)));

        DrawArtListState();
        if (_selected == null)
            EditorGUILayout.LabelField("Click a node to inspect.", EditorStyles.wordWrappedMiniLabel);
        else
        {
            var n = _selected;
            EditorGUILayout.LabelField(EffLabel(n), EditorStyles.boldLabel);
            EditorGUILayout.LabelField(n.Name, EditorStyles.miniLabel);

            // state line
            string state = n.AnyModded ? "Modded" : "Vanilla";
            if (IsEdited(n)) state += " · edited *";
            string detail = $"def:{(n.DefModded ? "mod" : "vanilla")}  map:{(n.MapperModded ? "mod" : "vanilla")}";
            EditorGUILayout.LabelField($"{state}   ({detail})", EditorStyles.miniLabel);
            EditorGUILayout.LabelField(string.Join(" · ", new[] { EffEra(n), n.Tier }.Where(t => !string.IsNullOrEmpty(t))) + (string.IsNullOrEmpty(EffEra(n)) && string.IsNullOrEmpty(n.Tier) ? "" : " · ") + $"({EffX(n)},{EffY(n)})", EditorStyles.miniLabel);
            TechTreeVanillaArt.Region shown = default(TechTreeVanillaArt.Region);
            bool gameImage = string.IsNullOrEmpty(n.ArtPath) && TechTreeVanillaArt.TryRegion(n.ArtGuid, out shown);
            string artProblem = TechTreeVanillaArt.Problem;
            if (gameImage && TechTreeVanillaArt.Atlas(shown.Output) == null)
            { gameImage = false; artProblem = "the atlas " + shown.Output + " did not load (Reload tries again)"; }
            if (EffImage(n) == n.ArtGuid)
                EditorGUILayout.LabelField(ArtLine(n, gameImage ? shown.Output : null, artProblem), EditorStyles.wordWrappedMiniLabel);

            if (!_editMode)
                EditorGUILayout.HelpBox("Edit is OFF, so the title, description, image, its offset, position, era, game switch, rule and prerequisites are greyed out. Switch on \"Edit\" at the top left to change them.", MessageType.Info);

            // the card's title, description and image, staged like the rest and saved into the UI mapper
            using (new EditorGUI.DisabledScope(!_editMode))
                DrawCardTexts(n, SideContentWidth(side.width));

            // the position as numbers (grid cells), staged exactly like a drag on the canvas
            using (new EditorGUI.DisabledScope(!_editMode))
            {
                float labelWidth = EditorGUIUtility.labelWidth;
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Position", "The node's place on the tech screen, in grid cells. Type a number or drag the X / Y label; dragging the node on the canvas changes the same values."), GUILayout.Width(54));
                EditorGUIUtility.labelWidth = 14;
                int x = EditorGUILayout.IntField("X", EffX(n));
                int y = EditorGUILayout.IntField("Y", EffY(n));
                EditorGUIUtility.labelWidth = labelWidth;
                EditorGUILayout.EndHorizontal();
                if (x != EffX(n) || y != EffY(n)) SetPosition(n, x, y);

                // everything right of this card, moved as one: to make room for new technologies, or to close a gap
                int rightOf = _nodes.Count(o => o != n && EffX(o) > EffX(n));
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Shift", "Moves EVERY card whose column is right of this card's by that many columns (negative = to the left). This card, the cards in its own column and the cards left of it stay. A move to the left stops where a moving card would run into a card that stays (the two would overlap); cards on other rows pass each other, so a moved card can end in this card's column or left of it. A technology the game shows no card for (switched off, hidden) moves along and stops nothing. Staged like a drag: Save writes it, and Take it back under the button puts the same cards back where the shift found them."), GUILayout.Width(54));
                _shiftBy = EditorGUILayout.IntField(_shiftBy, GUILayout.Width(46));
                GUILayout.Label("columns", EditorStyles.miniLabel);
                EditorGUILayout.EndHorizontal();
                // the button on a row of its own: its text is as long as the strip is wide
                using (new EditorGUI.DisabledScope(rightOf == 0 || _shiftBy == 0))
                    if (GUILayout.Button(ShiftLabel(rightOf, _shiftBy), EditorStyles.miniButton))
                    {
                        int asked = _shiftBy;
                        int moved = ShiftRightOf(n, asked, out int applied, out string stopped);
                        _shiftNote = ShiftNote(moved, asked, applied, stopped); _shiftNoteFor = n.Name;
                        GUIUtility.keyboardControl = 0;
                    }
                if (_shiftNote != "" && _shiftNoteFor == n.Name) EditorGUILayout.LabelField(_shiftNote, EditorStyles.wordWrappedMiniLabel);
                // Under the card the last shift was made FROM, with or without a note: the note may be another
                // card's by now, or gone with a script reload, and the shift is still staged.
                if (_lastShiftBy != 0 && _lastShift.Count > 0 && _lastShiftAnchor == n.Name
                    && GUILayout.Button(new GUIContent(TakeBackLabel(_lastShift.Count, _lastShiftBy),
                           "Puts the cards of the last shift made from this card back in the columns it found them in. A card that was moved since (dragged, typed, shifted again) is left where it is. Also after a Save: the way back is then staged like any other move."), EditorStyles.miniButton))
                {
                    int back = TakeShiftBack(out int leftAlone);
                    _shiftNote = TakeBackNote(back, leftAlone); _shiftNoteFor = n.Name;
                    GUIUtility.keyboardControl = 0;
                }

                // the era (TechnologyDefinition.EraReference), staged like the rest
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Era", "The technology's era (EraReference in its definition). In the game it decides WHEN an empire can research it (not before the empire's technological era reaches it; an era-exclusive technology also not after), what it COSTS (the era's cost for its tier, unless the technology has a cost of its own), and which side of the era separators its card is on. The technologies of the eras before the one a game starts in are completed at the start. Save writes it to the definition."), GUILayout.Width(54));
                string[] eraNames = EraChoices(_eras, EffEra(n), n.Era, out string[] eraLabels, out int eraAt);
                using (new EditorGUI.DisabledScope(_eras.Count == 0))
                {
                    string eraNow = PickedEra(eraNames, eraAt, EditorGUILayout.Popup(eraAt, eraLabels));
                    if (eraNow != null) SetEra(n, eraNow);
                }
                EditorGUILayout.EndHorizontal();

                // in the game or switched off (TechnologyDefinition.Visibility), staged like the rest
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(new GUIContent("Game", "Whether the game has this technology at all. Switched off = Visibility Never: no empire gets it."), GUILayout.Width(54));
                int stateNow = EffVisibility(n) != TechTreeData.VisibilityNever ? 0 : 1;
                int statePicked = GUILayout.Toolbar(stateNow, VisibilityChoices, EditorStyles.miniButton);
                EditorGUILayout.EndHorizontal();
                if (statePicked != stateNow) SetVisibility(n, SwitchedVisibility(n.BaseVisibility, statePicked == 0));
            }
            string eraNote = EraNote(_eras, EffEra(n));
            if (eraNote != "") EditorGUILayout.HelpBox(eraNote, MessageType.Warning);
            string costNote = EraCostNote(_eras, EffEra(n), n.TierIndex, n.Tier, n.CostOverride);
            if (costNote != "") EditorGUILayout.HelpBox(costNote, MessageType.Warning);
            if (n.ExclusiveToEra)
                EditorGUILayout.HelpBox(ExclusiveNote(EffEra(n)), MessageType.Info);
            string visibilityNote = SideVisibilityNote(out bool othersDepend);
            if (visibilityNote != "") EditorGUILayout.HelpBox(visibilityNote, othersDepend ? MessageType.Warning : MessageType.Info);

            EditorGUILayout.Space(6);
            bool all = EffRequireAll(n);
            var prereqs = EffPrereqs(n);
            EditorGUILayout.LabelField(SideHeader(), EditorStyles.boldLabel);
            if (_rulesUnreadable)
                EditorGUILayout.HelpBox("The Tech Requires All list could not be read, so the rule (OR / AND) is not shown and cannot be switched here. " +
                                        "Tools ▸ HAF ▸ Tech Tree ▸ Requires All Prerequisites says why; Reload (top left) reads it again.", MessageType.Warning);
            else
            {
                using (new EditorGUI.DisabledScope(!_editMode))
                {
                    int now = all ? 1 : 0;
                    int picked = GUILayout.Toolbar(now, RuleChoices, EditorStyles.miniButton);
                    if (picked != now) SetRule(n, picked == 1);
                }
                if (all && prereqs.Count < 2)
                    EditorGUILayout.LabelField("AND changes nothing while there are fewer than two prerequisites.", EditorStyles.wordWrappedMiniLabel);
                if (_rulesStale)
                    EditorGUILayout.HelpBox("The list changed outside the editor and the game still reads an older copy of it. Tools ▸ HAF ▸ Tech Tree ▸ Requires All Prerequisites can deploy it.", MessageType.Warning);
            }
            if (prereqs.Count == 0)
                EditorGUILayout.LabelField("  (none — root)", EditorStyles.miniLabel);
            else
                foreach (var pr in prereqs.ToList())
                {
                    EditorGUILayout.BeginHorizontal();
                    string label = _byName.TryGetValue(pr, out var s) ? EffLabel(s) : pr;
                    if (GUILayout.Button(label, EditorStyles.miniButton) && _byName.TryGetValue(pr, out var sn))
                    { _selected = sn; GUIUtility.keyboardControl = 0; EditorGUIUtility.PingObject(sn.Asset); Selection.activeObject = sn.Asset; }
                    using (new EditorGUI.DisabledScope(!_editMode))
                        if (GUILayout.Button("−", EditorStyles.miniButton, GUILayout.Width(22)))
                            RemovePrereq(n, pr);   // step 3 fills the body; staging works now
                    EditorGUILayout.EndHorizontal();
                }

            using (new EditorGUI.DisabledScope(!_editMode))
                if (GUILayout.Button("+ add prerequisite"))
                    AddPrereqPrompt(n, GUILayoutUtility.GetLastRect());

            // what the technology unlocks, as its card's icon row shows it (read from the definition's effects, as the
            // staged moves make them). A row is dragged onto another card like an icon of the card.
            EditorGUILayout.Space(6);
            var unlocks = EffUnlocks(n);
            EditorGUILayout.LabelField(UnlockHeader(unlocks), EditorStyles.boldLabel);
            if (_editMode && unlocks.Any(u => u.EffectIndex >= 0))
                EditorGUILayout.LabelField("Drag an icon of the card, or a row below, onto another card to move it there. Esc cancels a drag.", EditorStyles.wordWrappedMiniLabel);
            if (unlocks.Count == 0)
                EditorGUILayout.LabelField("  (nothing that shows on its card)", EditorStyles.miniLabel);
            else
                foreach (var u in unlocks)
                {
                    // why an entry that should have an icon shows "?" here (the game's bundle not readable, an atlas not loaded)
                    string iconProblem = u.NotShown == null && u.MapperFound && u.ImageGuid != null && !TryIcon(u, out _, out _)
                        ? (TechTreeVanillaArt.Problem != "" ? TechTreeVanillaArt.Problem : "the image is neither a file of this project nor in the game's atlases (Reload tries again)") : "";
                    Rect row = EditorGUILayout.BeginVertical();
                    foreach (string line in UnlockLines(u, iconProblem))
                        EditorGUILayout.LabelField(line, EditorStyles.wordWrappedMiniLabel);
                    EditorGUILayout.EndVertical();
                    if (Event.current.type == EventType.Repaint) SideUnlockRows.Add(new KeyValuePair<Rect, TechTreeUnlocks.Unlock>(InWindow(row), u));
                    if (_editMode && u.EffectIndex >= 0)
                    {
                        EditorGUIUtility.AddCursorRect(row, MouseCursor.Pan);
                        var e = Event.current;
                        if (e.type == EventType.MouseDown && e.button == 0 && row.Contains(e.mousePosition))
                        { GUIUtility.keyboardControl = 0; StartUnlockDrag(n, u); e.Use(); }
                    }
                }
            if (_unlockNote != "") EditorGUILayout.HelpBox(_unlockNote, MessageType.Info);
            DrawUnlockMoves(n);

            EditorGUILayout.Space(8);
            if (GUILayout.Button("Select asset"))
            { Selection.activeObject = n.Asset; EditorGUIUtility.PingObject(n.Asset); }
        }

        EditorGUILayout.EndVertical();
        EditorGUILayout.EndScrollView();
        GUILayout.EndArea();
    }

    // what the side strip says about the card's image, so a card without artwork is explained
    // `gameAtlas` = the game's atlas texture that holds the image (null when it is not one of the game's);
    // `gameProblem` = why the game's images cannot be read ("" when they can).
    internal static string ArtLine(TechTreeData.Node n, string gameAtlas, string gameProblem) =>
        !string.IsNullOrEmpty(n.ArtPath) ? "Image: " + System.IO.Path.GetFileName(n.ArtPath)
        : !n.ArtNamed ? "Image: none set"
        : !string.IsNullOrEmpty(gameAtlas) ? "Image: one of the game's own (in " + gameAtlas + ")"
        : !string.IsNullOrEmpty(gameProblem) ? "Image: not in this project, and the game's own cannot be read: " + gameProblem
        : "Image: not found, neither in this project nor among the game's own";

    // What the side strip shows for the selected technology, as the window's state makes it. Separate from the
    // wording functions below so that a check can hold the WIRING too (which state goes into which text).
    internal string SideHeader() => RuleHeader(_rulesUnreadable, _selected != null && EffRequireAll(_selected));

    internal string SideVisibilityNote(out bool othersDepend)
    {
        othersDepend = false;
        if (_selected == null) return "";
        var n = _selected;
        int visibility = EffVisibility(n);
        List<string> dependents = null;
        if (visibility == TechTreeData.VisibilityNever)
            dependents = _nodes.Where(o => o != n && EffPrereqs(o).Contains(n.Name)).Select(o => o.Label ?? o.Name).OrderBy(t => t, StringComparer.Ordinal).ToList();
        othersDepend = dependents != null && dependents.Count > 0;
        return VisibilityNote(n.Label, visibility, dependents);
    }

    internal static string RuleHeader(bool unreadable, bool requireAll) =>
        unreadable ? "Prerequisites:" : requireAll ? "Prerequisites (AND):" : "Prerequisites (OR):";

    // ── Edit operations (staging into the overlay; disk write is at Save) ──────
    void SetRule(TechTreeData.Node n, bool requireAll)
    {
        var p = Stage(n);
        p.RequireAll = requireAll != _requireAll.Contains(n.Name) ? (bool?)requireAll : null;   // back to the list's own = no change
        DropIfClean(n);
        Repaint();
    }

    /// <summary>
    /// What the side strip says about a technology's Visibility; "" for the usual case (Always). `dependents` = the
    /// titles of the technologies that name it as a prerequisite (asked for a switched-off one only).
    /// </summary>
    internal static string VisibilityNote(string title, int visibility, IList<string> dependents)
    {
        if (visibility == TechTreeData.VisibilityAlways) return "";
        if (visibility == TechTreeData.VisibilityNever)
        {
            string note = title + " is SWITCHED OFF (Visibility = Never): the game does not create it for any empire. It is not on the tech screen and, by the game's own rules, cannot be researched, traded or granted.";
            int n = dependents?.Count ?? 0;
            if (n > 0)
                note += " " + n + " technolog" + (n == 1 ? "y names" : "ies name") + " it as a prerequisite (" + string.Join(", ", dependents.Take(4)) + (n > 4 ? ", ..." : "")
                      + "): one that names no other can never unlock.";
            return note;
        }
        return TechTreeData.OnTechScreen(visibility)
            ? title + " is in the game and on its tech screen, with Visibility = " + TechTreeData.VisibilityName(visibility) + " (not Always)."
            : title + " is in the game but has NO card on its tech screen (Visibility = " + TechTreeData.VisibilityName(visibility) + ").";
    }

    /// <summary>
    /// The Visibility the switch asks for. "In the game" keeps a value that already is in the game (TechnologyScreen,
    /// ControlBannerTechnologyPopup, ...) and only turns Never into Always; "Switched off" is Never. So switching
    /// there and back is no change, whatever the value was.
    /// </summary>
    internal static int SwitchedVisibility(int baseVisibility, bool inGame) =>
        !inGame ? TechTreeData.VisibilityNever
        : baseVisibility != TechTreeData.VisibilityNever ? baseVisibility : TechTreeData.VisibilityAlways;

    // ── The card's title, description and image ──────────────────────────────
    GUIStyle _descriptionStyle;
    string _imageRefusal = "";                              // why the last picked picture was refused
    List<List<TechTreeData.BundleFilter>> _bundleFilters;   // the project's bundle filters, read when first needed after a Reload

    internal const string TitleControl = "TechTree.Title", DescriptionControl = "TechTree.Description";
    /// <summary>A text field to give the keyboard to at the next draw (the drill types into the real fields with it).</summary>
    internal string FocusRequest;

    void DrawCardTexts(TechTreeData.Node n, float width)
    {
        if (FocusRequest != null && Event.current.type == EventType.Layout) { EditorGUI.FocusTextInControl(FocusRequest); FocusRequest = null; }
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent("Title", "The technology's name as the game shows it, on its card and everywhere else. Save writes it into the technology's UI mapper (Title), the same in every language."), GUILayout.Width(54));
        GUI.SetNextControlName(TitleControl);
        string title = EditorGUILayout.TextField(TitleShown(n));
        EditorGUILayout.EndHorizontal();
        if (title != TitleShown(n)) SetTitle(n, title);

        GUILayout.Label(new GUIContent("Description", "The text the game shows in the technology's tooltip. Save writes it into the technology's UI mapper (Description), the same in every language."));
        if (_descriptionStyle == null) _descriptionStyle = new GUIStyle(EditorStyles.textArea) { wordWrap = true };
        // as high as its text (the real descriptions are 3 to 6 lines at this width), within 3 and 16 lines
        string shownDescription = DescriptionShown(n);
        float lines = _descriptionStyle.lineHeight > 0 ? _descriptionStyle.lineHeight : 13f;
        float descriptionHeight = Mathf.Clamp(_descriptionStyle.CalcHeight(new GUIContent(shownDescription), width - 4f) + lines, 3f * lines + 6f, 16f * lines + 6f);   // + one line: the measure ran one short in the strip
        GUI.SetNextControlName(DescriptionControl);
        string description = EditorGUILayout.TextArea(shownDescription, _descriptionStyle, GUILayout.Height(descriptionHeight));
        if (description != shownDescription) SetDescription(n, description);

        _pending.TryGetValue(n.Name, out var staged);
        string textNote = TextNote(n.TitleKey, staged?.Title, n.BaseDescription, staged?.Description, out bool textWarning);
        if (textNote != "") EditorGUILayout.HelpBox(textNote, textWarning ? MessageType.Warning : MessageType.Info);

        // the image: a picture of the project, or the image of another technology (the game's own ones too)
        string image = EffImage(n);
        string imagePath = string.IsNullOrEmpty(image) ? "" : AssetDatabase.GUIDToAssetPath(image);
        var current = string.IsNullOrEmpty(imagePath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(imagePath);
        EditorGUILayout.BeginHorizontal();
        GUILayout.Label(new GUIContent("Image", "The technology's picture: on its card and in the popup when it is researched (both image entries of its UI mapper; they are the same image in all of ENC's technologies). Pick a picture of the project, or take the image of another technology, which can be one of the game's own."), GUILayout.Width(54));
        var picked = (Texture2D)EditorGUILayout.ObjectField(current, typeof(Texture2D), false);
        if (GUILayout.Button(new GUIContent("Same as…", "The image of another technology: one of the project's pictures or one of the game's own."), EditorStyles.miniButton, GUILayout.Width(68)))
        {
            var others = _nodes.Where(o => o != n && !string.IsNullOrEmpty(EffImage(o))).ToList();
            new TechPickerDropdown(new AdvancedDropdownState(), others, name => { if (_byName.TryGetValue(name, out var other)) SetImage(n, EffImage(other)); }, "Image of").Show(GUILayoutUtility.GetLastRect());
        }
        bool imageStaged = _pending.TryGetValue(n.Name, out var pi) && pi.Image != null;
        // back to the saved image: the only way back to one of the game's own, which neither the field nor
        // "Same as…" can offer when no other technology has it (review B: 94 of ENC's technologies)
        using (new EditorGUI.DisabledScope(!imageStaged))
            if (GUILayout.Button(new GUIContent("Own", "Back to the technology's saved image."), EditorStyles.miniButton, GUILayout.Width(40))) ClearImage(n);
        EditorGUILayout.EndHorizontal();
        if (picked == null && current != null && imageStaged) ClearImage(n);   // "None" in the field: back to the saved image
        else if (picked != null && picked != current)
        {
            string refusal = ImageRefusal(picked);
            if (refusal == null) { SetImage(n, AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(picked))); _imageRefusal = ""; }
            else _imageRefusal = refusal;
        }
        if (_imageRefusal != "") EditorGUILayout.HelpBox(_imageRefusal, MessageType.Warning);
        if (_bundleFilters == null) _bundleFilters = TechTreeData.ModBundleFilters();
        string imageNote = ImageNote(image, imagePath, image != n.ArtGuid, TechTreeData.InModBundle(imagePath, _bundleFilters), TechTreeData.BundleTextureFolders(_bundleFilters), CommonImageFolder(), out bool imageWarning);
        if (imageNote != "")
        {
            if (imageWarning) EditorGUILayout.HelpBox(imageNote, MessageType.Warning);
            else EditorGUILayout.LabelField(imageNote, EditorStyles.wordWrappedMiniLabel);
        }
        DrawArtOffset(n);
    }

    // ── Where the card's image stands ─────────────────────────────────────────
    internal static readonly GUIContent ArtOffsetLabel = new GUIContent("Offset",
        "Moves the image on this technology's card: X to the right, Y down (negative = left, up), in the game's own units. A card is " + ArtRules.CardWidth + " x " + ArtRules.CardHeight +
        " of them and the image's box " + ArtRules.BoxSide + " x " + ArtRules.BoxSide + ", so the same numbers are the same part of a card at every zoom here and at every screen resolution in the game. " +
        "Type a number, drag the X / Y label, or hold Shift and then drag the card or its image on the canvas (Shift before the mouse button; not while zoomed out so far that a row of the tree is under two pixels). " +
        "Where a card's image lies over another card, a Shift + drag there moves that image. At most " + ArtRules.Limit + " either way.\n" +
        "Only the image that stands out of the card moves; the faint copy inside the card stays. The card's tooltip opens beside the image in the game, so it moves along; from X = " + (int)(ArtRules.CardWidth - ArtRules.BoxLeft - ArtRules.BoxSide - 1) + " to the left, where the image no longer reaches past the card, it opens beside the card (at a Scale of 100; a larger image reaches further, a smaller one less far). " +
        "Save writes it to HAF's card image list (" + TechCardArtRegistry.ArtifactName +
        "), which HAF's plugin applies in the game: relaunch the game to see it. Without the plugin, or with [Technologies] TechCardImageOffsets = false, the game shows every image at its own place.");
    internal static readonly GUIContent ArtScaleLabel = new GUIContent("Scale",
        "How large this technology's image is shown, here and in the game: " + ArtRules.MinScale + " to " + ArtRules.MaxScale + " percent of the game's own size (" + ArtRules.PlainScale + "). It grows and shrinks about its centre, so it keeps its place and its Offset. " +
        "Drag the slider or type a number; the button beside it goes back to " + ArtRules.PlainScale + ". Only the image that stands out of the card is scaled; the faint copy inside the card stays. Save writes it to HAF's card image list (" + TechCardArtRegistry.ArtifactName +
        ") with the offset, which HAF's plugin applies in the game: relaunch the game to see it. Without the plugin, or with [Technologies] TechCardImageOffsets = false, the game shows every image at its own size.");
    internal static readonly GUIContent ArtMirrorLabel = new GUIContent("Mirror",
        "Shows this technology's image mirrored, left for right, here and in the game: a ship that sails to the left sails to the right. The image keeps its place and its Offset; only the picture turns over, " +
        "on the image that stands out of the card and on the faint copy inside it. Save writes it to HAF's card image list (" + TechCardArtRegistry.ArtifactName +
        ") with the offset, which HAF's plugin applies in the game: relaunch the game to see it. Without the plugin, or with [Technologies] TechCardImageOffsets = false, the game shows every image as it is.");

    // For the drill, which types into the row's real fields and presses its button (the review of PR #396: the
    // offsets were set by a call, so the row itself could be taken out and every check passed).
    internal const string ArtXControl = "TechTree.OffsetX", ArtYControl = "TechTree.OffsetY", ArtScaleControl = "TechTree.Scale";
    /// <summary>Where the last repaint drew the Mirror box, in the window's own coordinates.</summary>
    internal Rect ArtMirrorRect;
    /// <summary>Where the last repaint drew the Scale row's slider with its number field, and its 100 button, in the window's own coordinates.</summary>
    internal Rect ArtScaleRect, ArtScaleResetRect;
    /// <summary>Where the last repaint drew the row's 0 button, in the window's own coordinates.</summary>
    internal Rect ArtZeroRect;
    /// <summary>Whether the last repaint drew the row's fields live (false: greyed out).</summary>
    internal bool ArtRowLive;

    void DrawArtOffset(TechTreeData.Node n)
    {
        var art = EffArt(n);
        using (new EditorGUI.DisabledScope(ArtUnreadable))
        {
            if (Event.current.type == EventType.Repaint) ArtRowLive = GUI.enabled;
            float labelWidth = EditorGUIUtility.labelWidth;
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(ArtOffsetLabel, GUILayout.Width(54));
            EditorGUIUtility.labelWidth = 14;
            GUI.SetNextControlName(ArtXControl);
            int x = EditorGUILayout.IntField("X", art.x);
            GUI.SetNextControlName(ArtYControl);
            int y = EditorGUILayout.IntField("Y", art.y);
            EditorGUIUtility.labelWidth = labelWidth;
            using (new EditorGUI.DisabledScope(art == Vector2Int.zero))
                if (GUILayout.Button(new GUIContent("0", "Back to where the game has the image: no offset."), EditorStyles.miniButton, GUILayout.Width(22)))
                { x = 0; y = 0; GUIUtility.keyboardControl = 0; }
            if (Event.current.type == EventType.Repaint) ArtZeroRect = InWindow(GUILayoutUtility.GetLastRect());
            EditorGUILayout.EndHorizontal();
            if (x != art.x || y != art.y) SetArtOffset(n, x, y);

            int scale = EffScale(n);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(ArtScaleLabel, GUILayout.Width(54));
            GUI.SetNextControlName(ArtScaleControl);
            int scaled = EditorGUILayout.IntSlider(scale, ArtRules.MinScale, ArtRules.MaxScale);
            if (Event.current.type == EventType.Repaint) ArtScaleRect = InWindow(GUILayoutUtility.GetLastRect());
            GUILayout.Label("%", GUILayout.Width(14));
            using (new EditorGUI.DisabledScope(scale == ArtRules.PlainScale))
                if (GUILayout.Button(new GUIContent(ArtRules.PlainScale.ToString(), "Back to the size the game has: " + ArtRules.PlainScale + " percent."), EditorStyles.miniButton, GUILayout.Width(38)))
                { scaled = ArtRules.PlainScale; GUIUtility.keyboardControl = 0; }
            if (Event.current.type == EventType.Repaint) ArtScaleResetRect = InWindow(GUILayoutUtility.GetLastRect());
            EditorGUILayout.EndHorizontal();
            if (scaled != scale) { var now = EffArt(n); SetArtEntry(n, new ArtRules.Offset(now.x, now.y, EffMirror(n), scaled)); }

            bool mirror = EffMirror(n);
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(ArtMirrorLabel, GUILayout.Width(54));
            bool turned = EditorGUILayout.Toggle(mirror, GUILayout.Width(16));
            if (Event.current.type == EventType.Repaint) ArtMirrorRect = InWindow(GUILayoutUtility.GetLastRect());
            GUILayout.Label("left for right, here and in the game", EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
            if (turned != mirror) { var now = EffArt(n); SetArt(n, now.x, now.y, turned); }
        }
        string note = ArtOffsetNote(EffArt(n).x, ArtUnreadable, EffScale(n));
        if (note != "") EditorGUILayout.LabelField(note, EditorStyles.wordWrappedMiniLabel);
    }

    internal static int ArtListStateDraws;   // counted so that a drill, which draws the window itself, can see the state was drawn
    internal const string ArtListUnreadableLine =
        "Card image offsets: the list cannot be used as it is. The preview shows only staged offsets, and editing offsets is disabled until the list is readable. " +
        "Reload, top left, reads the list again.";

    /// <summary>
    /// The state of HAF's card image list and the ways out of it (a broken or missing file, a deploy that is behind),
    /// at the top of the side strip: this window is the only one that edits the list. Drawn whatever is selected, and
    /// with Edit off too, its buttons live: with a broken list every saved offset is drawn as none, and under a
    /// selected card's Offset row alone nobody would see why (the review of PR #396).
    /// </summary>
    void DrawArtListState()
    {
        if (!string.IsNullOrEmpty(_artConflictNote)) EditorGUILayout.HelpBox(_artConflictNote, MessageType.Warning);
        if (_artVerdict == null || !(_artVerdict.Failed || _artVerdict.Stale || _artVerdict.DeployHandEdited)) return;
        if (Event.current.type == EventType.Repaint) ArtListStateDraws++;
        if (ArtUnreadable) EditorGUILayout.LabelField(ArtListUnreadableLine, EditorStyles.wordWrappedMiniLabel);
        string done = RegistryBanner.Draw(_artVerdict, "card image", TechCardArtRegistry.BannerActions, narrow: true);
        if (done != null) { Debug.Log("[TechTree] the card image list: " + done); Reload(keepView: true); GUIUtility.ExitGUI(); }
        EditorGUILayout.Space();
    }

    /// <summary>
    /// What the side strip says under the Offset row: that the list cannot be read, or how much of the image's box
    /// the game cuts off at the screen's edge for an X this far out and an image this large (the game hides a whole card once it is 100 units
    /// outside the screen; ArtRules.CutAtScreenEdge). "" where there is nothing to say.
    /// </summary>
    internal static string ArtOffsetNote(int x, bool unreadable, int percent = ArtRules.PlainScale)
    {
        if (unreadable) return "The card image list cannot be used as it is (see the top of this strip): the saved offsets are not shown and none can be set. An offset staged before is kept.";
        float cut = ArtRules.CutAtScreenEdge(x, percent);
        if (cut <= 0f) return "";
        string why = $"the game hides a whole card once it is {ArtRules.CullMargin:0} units outside the screen. An X from {ArtRules.UncutMinX(percent)} to {ArtRules.UncutMaxX(percent)} is free of that" + (percent == ArtRules.PlainScale ? "." : " at this scale.");
        string side = ArtRules.CutAtLeftEdge(x, percent) ? "left" : "right";
        float inside = ArtRules.InsideScreenWhenHidden(x, percent);
        if (inside > 0f)   // the whole box is still on screen when its card goes
            return $"In the game the whole image disappears at once while it is still up to {inside:0} units inside the screen's {side} edge: " + why;
        return $"In the game the image loses up to {cut:0} units at the screen's {side} edge a moment before it has scrolled out: " + why;
    }

    /// <summary>The card's image moved to <paramref name="x"/>, <paramref name="y"/>; its scale and mirror stay as they are.</summary>
    void SetArtOffset(TechTreeData.Node n, int x, int y) => SetArt(n, x, y, EffMirror(n));

    void SetArt(TechTreeData.Node n, int x, int y, bool mirror) => SetArtEntry(n, new ArtRules.Offset(x, y, mirror, EffScale(n)));

    void SetArtEntry(TechTreeData.Node n, ArtRules.Offset entry)
    {
        if (ArtUnreadable) return;   // what the list holds is unknown: nothing to compare a staged offset with
        // A limited X or Y field loses the focus, or it would go on showing the typed number. (The Scale slider limits
        // its own number, and shows what was typed until the field is left: the 1 of a typed 120 is below 50 too.)
        var kept = ArtRules.Clamp(entry);
        if (!kept.Same(entry)) { entry = kept; _dropFocus = true; }
        var saved = SavedArt(n);
        var p = Stage(n);
        // An entry is ONE value: offset, scale and mirror staged together, or not at all. Staged by parts, a part that was
        // not touched would follow the list, and show as 0 (or unmirrored) whenever the list could not be read.
        if (entry.Same(saved)) p.SetArt(null);   // equal to the list's own = no change
        else { p.SetArt(entry); p.ArtBase = p.ArtBase ?? saved; }
        if (!_pending.Values.Any(edit => edit.ArtX.HasValue || edit.ArtY.HasValue)) _artConflictNote = "";
        DropIfClean(n);
        Repaint();
    }

    /// <summary>
    /// What the side strip says about the texts. 88 of ENC's titles and 86 of its descriptions are localization keys
    /// ("%..."), shown in the fields translated; a text typed there replaces the key, and the game then shows that
    /// text in every language. A typed text that starts with "%" is taken by the game as a key (TextUtils.Localize
    /// looks at the first character only): said, and a warning when the project knows no such key. `stagedTitle`,
    /// `stagedDescription`: null when not changed. `warning` = something the game would show wrongly.
    /// </summary>
    internal static string TextNote(string baseTitle, string stagedTitle, string baseDescription, string stagedDescription, out bool warning)
    {
        warning = false;
        var notes = new List<string>();
        if (stagedTitle != null && stagedTitle.Trim() == "") { notes.Add("The title is empty: the game would show no name."); warning = true; }
        foreach (var (what, saved, staged) in new[] { ("title", baseTitle, stagedTitle), ("description", baseDescription, stagedDescription) })
        {
            if (staged != null && staged.StartsWith("%", StringComparison.Ordinal))
            {
                if (TechTreeData.TryLocalize(staged, out string shown))
                    notes.Add("The " + what + " starts with %, so the game takes it as the localization key " + staged + " (\"" + shown + "\").");
                else
                {
                    notes.Add("The " + what + " starts with %, so the game takes it as a localization key, and the project knows no key " + staged + ": the game would show the key itself and log an error (with a { or } in it, the screen can fail).");
                    warning = true;
                }
            }
            else if (saved != null && saved.StartsWith("%", StringComparison.Ordinal))
                notes.Add(staged == null
                    ? "The " + what + " is the localization key " + saved + ", shown here translated. Typing replaces the key: the game then shows the typed text in every language."
                    : "This replaces the localization key " + saved + " with the typed " + what + ", the same in every language (the game's translations of it are no longer used).");
        }
        return string.Join(" ", notes);
    }

    /// <summary>Why a picked object cannot be a technology's image; null when it can (a picture file of its own).</summary>
    internal static string ImageRefusal(UnityEngine.Object picked)
    {
        if (picked == null) return null;
        string path = AssetDatabase.GetAssetPath(picked);
        if (string.IsNullOrEmpty(path)) return "That texture is not a file of the project.";
        if (AssetDatabase.IsSubAsset(picked) || AssetDatabase.GetMainAssetTypeAtPath(path) != typeof(Texture2D))
            return "That texture is part of another file (" + System.IO.Path.GetFileName(path) + "): the game finds an image by its file, so pick a picture file.";
        return null;
    }

    /// <summary>
    /// What the side strip says about the image. `changed` = it is a staged one. `commonFolder` = where most of the
    /// project's technology pictures are, said when a picked picture is elsewhere ("" to say nothing).
    /// </summary>
    internal static string ImageNote(string guid, string path, bool changed, bool? inBundle, string bundleFolders, string commonFolder, out bool warning)
    {
        warning = false;
        if (string.IsNullOrEmpty(guid)) return "No image is set.";
        string what = !string.IsNullOrEmpty(path) ? System.IO.Path.GetFileName(path) : "one of the game's own images";
        string note = changed ? "New image (staged): " + what + "." : "";
        if (string.IsNullOrEmpty(path)) return note;
        if (inBundle == false)
        {
            warning = true;
            return (note == "" ? "" : note + " ") + "This picture is not in the mod's asset bundle: the project's build settings take pictures only from "
                   + (bundleFolders != "" ? bundleFolders : "no folder") + ". The game would show a placeholder; move the picture there first.";
        }
        if (inBundle == null && !string.IsNullOrEmpty(commonFolder) && System.IO.Path.GetDirectoryName(path).Replace('\\', '/') != commonFolder)
            note += (note == "" ? "" : " ") + "The project's other technology pictures are in " + commonFolder + ".";
        return note;
    }

    // where most of the technologies' pictures that are files of the project are ("" for none)
    string CommonImageFolder()
    {
        var folders = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var o in _nodes)
            if (!string.IsNullOrEmpty(o.ArtPath))
            {
                string folder = System.IO.Path.GetDirectoryName(o.ArtPath).Replace('\\', '/');
                folders[folder] = folders.TryGetValue(folder, out int k) ? k + 1 : 1;
            }
        return folders.Count == 0 ? "" : folders.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).First().Key;
    }

    // Windows line ends (a paste) are stored as the asset's text gives them back after a restart: one "\n"
    internal static string OneLineEnd(string text) => (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n');

    void SetTitle(TechTreeData.Node n, string title)
    {
        title = OneLineEnd(title);
        var p = Stage(n);
        // equal to the saved title as shown (a key's translation) or as stored (the key): no change, the key stays
        p.Title = title != (n.Label ?? "") && title != (n.TitleKey ?? "") ? title : null;
        DropIfClean(n);
        Repaint();
    }

    void SetDescription(TechTreeData.Node n, string description)
    {
        description = OneLineEnd(description);
        var p = Stage(n);
        p.Description = description != (n.Description ?? "") && description != (n.BaseDescription ?? "") ? description : null;
        DropIfClean(n);
        Repaint();
    }

    void ClearImage(TechTreeData.Node n)
    {
        if (!_pending.TryGetValue(n.Name, out var p)) return;
        p.Image = null;
        DropIfClean(n);
        Repaint();
    }

    void SetImage(TechTreeData.Node n, string unityGuid)
    {
        if (!TechTreeData.UnityGuidToAmplitude(unityGuid, out _, out _, out _, out _)) return;   // not an asset of the project or the game
        var p = Stage(n);
        p.Image = unityGuid != n.ArtGuid ? unityGuid : null;
        DropIfClean(n);
        Repaint();
    }

    // ── The era of a technology ───────────────────────────────────────────────
    /// <summary>
    /// The side strip's era choice: the project's eras by index, each as its Roman numeral and its name (the first
    /// era, index 0, has no numeral in the game). An era the technology has SAVED but the project does not (or none
    /// at all) is kept as the first entry, so it can be chosen again after another era was staged (review B: it went
    /// from the list, and only Revert, which drops every staged edit, took it back); the same for a staged one. With
    /// no eras read at all the one entry says so. Returns the names; `at` = the entry of `current`.
    /// </summary>
    internal static string[] EraChoices(IList<TechTreeData.Era> eras, string current, string saved, out string[] labels, out int at)
    {
        current = current ?? ""; saved = saved ?? "";
        var names = new List<string>(); var shown = new List<string>();
        foreach (var era in eras ?? new List<TechTreeData.Era>())
        {
            names.Add(era.Name);
            string numeral = ToRoman(era.Index);
            shown.Add(numeral != "" ? numeral + "  ·  " + era.Name : era.Name);
        }
        bool none = names.Count == 0;
        int extra = 0;
        foreach (string name in new[] { saved, current })
            if (!names.Contains(name))
            {
                names.Insert(extra, name);
                shown.Insert(extra, none ? (name == "" ? "(no eras found in this project)" : name + "  (no eras found in this project)")
                                         : name == "" ? "(no era)" : name + "  (not an era of this project)");
                extra++;
            }
        at = names.IndexOf(current);
        labels = shown.ToArray();
        return names.ToArray();
    }

    /// <summary>The era the popup's pick asks for; null when nothing changed or the pick is out of the list.</summary>
    internal static string PickedEra(string[] names, int at, int picked) =>
        picked != at && names != null && picked >= 0 && picked < names.Length ? names[picked] : null;

    /// <summary>What the side strip says about a technology's era; "" when it is one of the project's.</summary>
    internal static string EraNote(IList<TechTreeData.Era> eras, string era)
    {
        if (eras == null || eras.Count == 0) return "";   // no eras read at all: nothing to hold the name against
        if (string.IsNullOrEmpty(era)) return "This technology names no era. The game needs one: it reads the technology's cost and its place among the era separators from it.";
        return EraIndexOf(eras, era) >= 0 ? "" : "The era '" + era + "' is not one of this project's eras (" + string.Join(", ", eras.Select(e => e.Name)) + "). The game would not find it.";
    }

    /// <summary>
    /// The warning for a technology that would cost nothing in the game: its era names no cost for its tier and it
    /// has no cost of its own. The game then leaves the cost at zero (DepartmentOfScience.UpdateInitialCosts; the
    /// review of 2026-11-22). "" otherwise, also when the eras or the tier could not be read.
    /// </summary>
    internal static string EraCostNote(IList<TechTreeData.Era> eras, string era, int tierIndex, string tierName, string costOverride)
    {
        if (eras == null || tierIndex < 0 || !string.IsNullOrEmpty(costOverride)) return "";
        TechTreeData.Era found = null;
        foreach (var e in eras) if (e.Name == era) found = e;
        if (found == null || found.TierCosts == null) return "";
        if (tierIndex < found.TierCosts.Length && found.TierCosts[tierIndex] != "") return "";
        string tier = string.IsNullOrEmpty(tierName) ? "its tier" : tierName;
        var with = new List<string>();
        foreach (var e in eras)
            if (e.TierCosts != null && tierIndex < e.TierCosts.Length && e.TierCosts[tierIndex] != "") with.Add(e.Name);
        return era + " has no research cost for " + tier + ", and this technology has no cost of its own: in the game it would cost NOTHING."
             + (with.Count > 0 ? " Eras with a cost for " + tier + ": " + string.Join(", ", with) + "." : "");
    }

    /// <summary>What the side strip says about an era-exclusive technology (TechnologyDefinition.IsExclusiveToEra).</summary>
    internal static string ExclusiveNote(string era) =>
        "Exclusive to its era: an empire can research it only while the empire's technological era is no later than "
        + (string.IsNullOrEmpty(era) ? "the technology's era" : era) + ". Moving it to an earlier era shortens that time.";

    void SetEra(TechTreeData.Node n, string era)
    {
        var p = Stage(n);
        p.Era = era != (n.Era ?? "") ? era : null;   // equal to base = no change
        DropIfClean(n);
        Repaint();
    }

    void SetVisibility(TechTreeData.Node n, int visibility)
    {
        var p = Stage(n);
        p.Visibility = visibility != n.BaseVisibility ? (int?)visibility : null;   // equal to base = no change
        DropIfClean(n);
        Repaint();
    }

    // ── Shift: every card right of one card, moved together ───────────────────
    // Two cards run into each other when they overlap: fewer than this many columns apart on rows fewer than this many
    // apart (a card is 310 x 116, a column 74, a row 22: 4.19 columns and 5.27 rows).
    internal const int SHIFT_CLEAR_COLUMNS = 5, SHIFT_CLEAR_ROWS = 6;

    /// <summary>
    /// Moves every card whose column is right of `anchor`'s by `columns` (negative = left), each as a staged position
    /// like a drag's. The anchor, the cards in its own column and the cards left of it stay. A move to the left stops
    /// where a moving card would run into a card that stays (ShiftLimit); `stopped` then says which two. Cards on
    /// other rows pass each other, so a moved card can end in the anchor's column or left of it: the opposite number
    /// does not always take the move back, TakeShiftBack does. A technology the game shows no card for (switched
    /// off, hidden) moves along and stops nothing; it does not go below column 0 either. Returns
    /// how many cards are right of the anchor; `applied` = the columns they were moved by.
    /// </summary>
    internal int ShiftRightOf(TechTreeData.Node anchor, int columns, out int applied, out string stopped)
    {
        int anchorX = EffX(anchor);
        var right = _nodes.Where(o => o != anchor && EffX(o) > anchorX).ToList();   // decided before anything moves
        var moving = right.Where(HasCard).ToList();
        var stay = _nodes.Where(o => EffX(o) <= anchorX && HasCard(o)).ToList();
        applied = ShiftLimit(moving.Select(o => new Vector2Int(EffX(o), EffY(o))).ToList(), stay.Select(o => new Vector2Int(EffX(o), EffY(o))).ToList(),
                             columns, out int blockMoving, out int blockStaying);
        TechTreeData.Node atZero = blockMoving >= 0 && blockStaying < 0 ? moving[blockMoving] : null;
        if (applied < 0)
            foreach (var o in right)
                if (!HasCard(o) && -Math.Max(0, EffX(o)) > applied) { applied = -Math.Max(0, EffX(o)); atZero = o; }
        TechTreeData.Node atMax = null;
        if (applied > 0)
            foreach (var o in right)
            {
                long room = (long)int.MaxValue - EffX(o);
                if (room < applied) { applied = (int)room; atMax = o; }
            }
        stopped = atMax != null ? $"'{EffLabel(atMax)}' reaches the last column ({int.MaxValue})"
                : atZero != null ? $"'{EffLabel(atZero)}' is in column {EffX(atZero) + applied}, and no card goes below column 0"
                : blockMoving >= 0 ? $"'{EffLabel(moving[blockMoving])}' would run into '{EffLabel(stay[blockStaying])}'" : null;
        if (right.Count == 0) { applied = 0; stopped = null; }
        if (applied != 0)   // a shift that moved nothing leaves the one before it to be taken back
        {
            ClearLastShift();
            foreach (var o in right) { _lastShift.Add(new ShiftedCard { name = o.Name, fromX = EffX(o), fromY = EffY(o) }); SetPosition(o, EffX(o) + applied, EffY(o)); }
            _lastShiftBy = applied; _lastShiftAnchor = anchor.Name;
        }
        return right.Count;
    }

    /// <summary>
    /// The game shows a card for this technology: only such cards run into each other in a shift. A technology
    /// without a mapper counts: the window draws it at 0,0 like any card, and that is where it would be run into.
    /// </summary>
    bool HasCard(TechTreeData.Node n) => !Hidden(n);

    /// <summary>
    /// Puts the cards of the last shift back in the columns it found them in. A card that no longer stands where the
    /// shift left it (dragged, typed or shifted since), or is not in the tree, is left alone and counted in
    /// `leftAlone`. Returns how many were put back.
    /// </summary>
    internal int TakeShiftBack(out int leftAlone)
    {
        int back = 0; leftAlone = 0;
        foreach (var card in _lastShift)
        {
            if (_byName == null || !_byName.TryGetValue(card.name, out var o)
                || EffX(o) != card.fromX + _lastShiftBy || EffY(o) != card.fromY) { leftAlone++; continue; }
            SetPosition(o, card.fromX, EffY(o)); back++;
        }
        ClearLastShift();
        return back;
    }

    /// <summary>
    /// The columns a shift may move by. To the right: all of them. To the left: as far as no moving card runs into a
    /// card that stays (they would overlap: fewer than SHIFT_CLEAR_COLUMNS apart on rows fewer than SHIFT_CLEAR_ROWS
    /// apart) and no moving card goes below column 0. Two cards on rows further apart pass each other. A pair that
    /// overlaps already does not stop the move: that is not this move's doing. `blockMoving` / `blockStaying` are
    /// the indices of the pair that stopped it (-1, -1: nothing did; blockStaying -1 alone: column 0 did).
    /// </summary>
    internal static int ShiftLimit(IReadOnlyList<Vector2Int> moving, IReadOnlyList<Vector2Int> staying, int columns, out int blockMoving, out int blockStaying)
    {
        blockMoving = blockStaying = -1;
        if (columns >= 0) return columns;
        long room = -(long)columns;   // IntField accepts int.MinValue; its negation does not fit in an int
        for (int i = 0; i < moving.Count; i++)
        {
            int toZero = Math.Max(0, moving[i].x);
            if (toZero < room) { room = toZero; blockMoving = i; blockStaying = -1; }
            for (int j = 0; j < staying.Count; j++)
            {
                if (Math.Abs((long)moving[i].y - staying[j].y) >= SHIFT_CLEAR_ROWS) continue;   // one passes above or below the other
                long apart = (long)moving[i].x - staying[j].x;
                if (apart < SHIFT_CLEAR_COLUMNS) continue;                               // overlapping already, or not right of it
                if (apart - SHIFT_CLEAR_COLUMNS < room) { room = apart - SHIFT_CLEAR_COLUMNS; blockMoving = i; blockStaying = j; }
            }
        }
        return (int)-room;
    }

    internal static string ShiftLabel(int cards, int columns) =>
        cards == 0 ? "No card is right of this one"
        : $"Move the {cards} card{(cards == 1 ? "" : "s")} right of this by {columns}";

    internal static string TakeBackLabel(int cards, int applied) =>
        $"Take it back ({cards} card{(cards == 1 ? "" : "s")} by {(-applied).ToString("+0;-0")})";

    internal static string TakeBackNote(int back, int leftAlone) =>
        $"Taken back: {back} card{(back == 1 ? " is" : "s are")} where the shift found {(back == 1 ? "it" : "them")}."
        + (leftAlone > 0 ? $" {leftAlone} moved since then {(leftAlone == 1 ? "was" : "were")} left where {(leftAlone == 1 ? "it is" : "they are")}." : "");

    /// <summary>What the side strip says after a shift. `stopped` = what stopped a move to the left short of what was asked.</summary>
    internal static string ShiftNote(int cards, int asked, int applied, string stopped = null)
    {
        if (cards == 0) return "No card is right of this one.";
        if (applied == 0) return stopped != null ? "Nothing moved: " + stopped + "." : "Nothing moved.";
        string side = applied < 0 ? "left" : "right";
        int by = Math.Abs(applied);
        string what = $"Moved {cards} card{(cards == 1 ? "" : "s")} {by} column{(by == 1 ? "" : "s")} to the {side}. Staged: Save writes it.";
        if (applied != asked) what += $" ({asked} was asked: {stopped ?? "the move stopped short"}.)";
        return what;
    }

    /// <summary>
    /// How low one coordinate may go: 0, or as low as it already is (its saved value, or where it stands now). A card
    /// that sits at a negative coordinate can be moved along it and typed back to it; nothing else goes below 0.
    /// </summary>
    internal static int FloorOf(int saved, int current) => Mathf.Min(0, Mathf.Min(saved, current));

    void SetPosition(TechTreeData.Node n, int x, int y)
    {
        // A floored field loses the focus, or it would go on showing the typed number.
        int floorX = FloorOf(n.BaseX, EffX(n)), floorY = FloorOf(n.BaseY, EffY(n));
        if (x < floorX) { x = floorX; _dropFocus = true; }
        if (y < floorY) { y = floorY; _dropFocus = true; }
        var p = Stage(n);
        p.X = x != n.BaseX ? (int?)x : null;   // equal to base = no change
        p.Y = y != n.BaseY ? (int?)y : null;
        DropIfClean(n);
        Repaint();
    }

    void RemovePrereq(TechTreeData.Node n, string prereq)
    {
        var p = Stage(n);
        p.Prereqs ??= new List<string>(EffPrereqs(n));
        p.Prereqs.Remove(prereq);
        if (p.Prereqs.SequenceEqual(n.BasePrereqs)) p.Prereqs = null;  // back to base = no change
        DropIfClean(n);
        Repaint();
    }

    void AddPrereqPrompt(TechTreeData.Node n, Rect anchor)
    {
        var current = new HashSet<string>(EffPrereqs(n));
        var candidates = _nodes
            .Where(c => c.Name != n.Name)           // not self
            .Where(c => !current.Contains(c.Name))  // not already a prereq
            .Where(c => !WouldCycle(n, c.Name))     // no cycle (uses effective graph)
            .ToList();

        if (candidates.Count == 0)
        { Debug.Log($"[TechTree] No valid prerequisites to add to {n.Name} (all would self/dup/cycle)."); return; }

        var dd = new TechPickerDropdown(new AdvancedDropdownState(), candidates, picked => AddPrereq(n, picked));
        dd.Show(anchor);
    }

    void AddPrereq(TechTreeData.Node n, string prereq)
    {
        var p = Stage(n);
        p.Prereqs ??= new List<string>(EffPrereqs(n));
        if (!p.Prereqs.Contains(prereq)) p.Prereqs.Add(prereq);
        if (p.Prereqs.SequenceEqual(n.BasePrereqs)) p.Prereqs = null;
        DropIfClean(n);
        Repaint();
    }

    // Adding "target requires candidate" cycles iff candidate already (transitively)
    // depends on target. Walk candidate's prerequisite ancestors via the EFFECTIVE
    // graph (staged edits included); if we reach target, it would cycle.
    bool WouldCycle(TechTreeData.Node target, string candidateName)
    {
        var visited = new HashSet<string>();
        var stack = new Stack<string>();
        stack.Push(candidateName);
        while (stack.Count > 0)
        {
            var cur = stack.Pop();
            if (cur == target.Name) return true;
            if (!visited.Add(cur)) continue;
            if (_byName.TryGetValue(cur, out var node))
                foreach (var pr in EffPrereqs(node)) stack.Push(pr);
        }
        return false;
    }

    // ── Moving what a technology unlocks (staged; written by Save) ─────────────
    bool MovesTouch(string name)
    {
        foreach (var m in _unlockMoves) if (m.from == name || m.to == name) return true;
        return false;
    }
    /// <summary>Both its technologies are in the tree now: the move is drawn and can be saved (otherwise it waits, kept).</summary>
    bool MoveLive(UnlockMove m) => _byName != null && _byName.ContainsKey(m.from) && _byName.ContainsKey(m.to);
    bool LiveMovesTouch(string name)
    {
        foreach (var m in _unlockMoves) if ((m.from == name || m.to == name) && MoveLive(m)) return true;
        return false;
    }

    /// <summary>The technologies with a staged edit: their own, or an unlock moved from or to them.</summary>
    IEnumerable<string> StagedNames()
    {
        var names = new HashSet<string>(_pending.Keys, StringComparer.Ordinal);
        foreach (var m in _unlockMoves) { names.Add(m.from); names.Add(m.to); }
        return names;
    }

    static System.Collections.IList SavedEffects(TechTreeData.Node n) => n?.ActiveDef == null ? null : TechTreeUnlocks.EffectsOf(n.ActiveDef);

    void ForgetEffUnlocks() { _effEffects.Clear(); _effUnlocks.Clear(); }

    /// <summary>
    /// A technology's effects as the staged moves make them: its own as saved, without those moved away, then those
    /// moved to it in the order they were staged. Where an effect is in the game's list makes no difference to the
    /// card: the game sorts the icons (TechTreeUnlocks.Read).
    /// </summary>
    internal List<EffectAt> EffEffects(TechTreeData.Node n)
    {
        if (_effEffects.TryGetValue(n.Name, out var cached)) return cached;
        var list = new List<EffectAt>();
        var saved = SavedEffects(n);
        if (saved != null)
            for (int i = 0; i < saved.Count; i++)
            {
                bool away = false;
                foreach (var m in _unlockMoves) if (m.from == n.Name && m.index == i && MoveLive(m)) { away = true; break; }
                if (!away) list.Add(new EffectAt { Origin = n.Name, Index = i, Effect = saved[i] });
            }
        foreach (var m in _unlockMoves)
        {
            if (m.to != n.Name || !MoveLive(m)) continue;
            var from = SavedEffects(_byName[m.from]);
            if (from != null && m.index < from.Count) list.Add(new EffectAt { Origin = m.from, Index = m.index, Effect = from[m.index] });
        }
        _effEffects[n.Name] = list;
        return list;
    }

    /// <summary>What a technology unlocks, as the staged moves make it (its card's icon row and the side strip's list).</summary>
    internal List<TechTreeUnlocks.Unlock> EffUnlocks(TechTreeData.Node n)
    {
        if (!LiveMovesTouch(n.Name)) return n.Unlocks;
        if (_effUnlocks.TryGetValue(n.Name, out var cached)) return cached;
        List<TechTreeUnlocks.Unlock> read;
        try { read = TechTreeUnlocks.ReadEffects(EffEffects(n).Select(a => a.Effect).ToList(), TechTreeData.UnlockIndex ?? new TechTreeUnlocks.Index(), TechTreeData.UnlockLocalize); }
        catch (Exception e)
        {
            read = new List<TechTreeUnlocks.Unlock>();
            Debug.LogWarning($"[TechTree] what {n.Name} unlocks after the staged moves could not be read (its card shows no icons until Revert or Save): {e.Message}");
        }
        _effUnlocks[n.Name] = read;
        return read;
    }

    /// <summary>The effect an entry of this technology's list comes from, as the staged moves make the list.</summary>
    internal bool SourceOf(TechTreeData.Node n, TechTreeUnlocks.Unlock u, out EffectAt at)
    {
        at = default(EffectAt);
        if (n == null || u == null || u.EffectIndex < 0) return false;
        var effects = EffEffects(n);   // the saved list itself when no move touches it: the index of Read over that list
        if (u.EffectIndex >= effects.Count) return false;
        at = effects[u.EffectIndex];
        if (at.Effect == null) return false;
        // The draw cache can outlive an Inspector edit or a reimport. Compare the icon's original key with the
        // current definition at its saved location, even when this icon came from another card.
        var saved = SavedEffects(_byName[at.Origin]);
        if (saved == null || at.Index >= saved.Count || TechTreeUnlocks.EffectKey(saved[at.Index]) != u.ReadEffectKey) return false;
        at.Effect = saved[at.Index];
        return true;
    }

    static string UnlockName(TechTreeUnlocks.Unlock u) => !string.IsNullOrEmpty(u.Title) ? u.Title : u.ElementName != "" ? u.ElementName : UnlockWord(u);

    /// <summary>
    /// Stages the move of the effect behind this entry of `from` to `to`, and says what it did. The effect's hidden
    /// twins on `from` go with it (the game applies a hidden effect too). A move of an effect that a move brought to
    /// `from` only changes where it goes; back to where it is saved, that move is no longer staged.
    /// </summary>
    internal string MoveUnlock(TechTreeData.Node from, TechTreeUnlocks.Unlock u, TechTreeData.Node to)
    {
        if (from == null || to == null || u == null || from == to) return "";
        if (!_editMode) return "Edit is OFF: nothing was moved.";
        string what = UnlockName(u), fromLabel = EffLabel(from), toLabel = EffLabel(to);
        string changed = $"{what} was not moved: {fromLabel}'s definition changed since the window read it (or the window does not know which effect it comes from). Reload, then drag it again.";
        if (!_byName.TryGetValue(from.Name, out var currentFrom) || currentFrom != from ||
            !_byName.TryGetValue(to.Name, out var currentTo) || currentTo != to || !SourceOf(from, u, out var lead)) return changed;
        if (to.ActiveDef == null) return $"{what} was not moved: {toLabel} has no technology definition to add it to.";
        var together = EffUnlocks(from).Where(o => o.EffectIndex == u.EffectIndex).Select(UnlockName).ToList();
        string title = string.Join(", ", together);
        var members = new List<EffectAt> { lead };
        int had = _unlockMoves.FindIndex(m => m.from == lead.Origin && m.index == lead.Index);
        string group = had >= 0 ? _unlockMoves[had].group : lead.Origin + "#" + lead.Index;
        var saved = SavedEffects(_byName[lead.Origin]);
        if (had >= 0)
        {
            foreach (var m in _unlockMoves.Where(m => m.group == group && m.index != lead.Index))
            {
                if (!MatchesMove(m, saved)) return changed;
                members.Add(new EffectAt { Origin = m.from, Index = m.index, Effect = saved[m.index] });
            }
        }
        else
        {
            for (int i = 0; i < saved.Count; i++)
                if (TechTreeUnlocks.IsHiddenTwin(saved[i], lead.Effect) && !_unlockMoves.Any(m => m.from == lead.Origin && m.index == i))
                    members.Add(new EffectAt { Origin = lead.Origin, Index = i, Effect = saved[i] });
        }
        foreach (var a in members)
        {
            int i = _unlockMoves.FindIndex(m => m.from == a.Origin && m.index == a.Index);
            if (a.Origin == to.Name) { if (i >= 0) _unlockMoves.RemoveAt(i); }
            else if (i >= 0) { var m = _unlockMoves[i]; m.to = to.Name; m.group = group; _unlockMoves[i] = m; }
            else _unlockMoves.Add(new UnlockMove { from = a.Origin, index = a.Index, to = to.Name, key = TechTreeUnlocks.EffectKey(a.Effect), group = group,
                                                   title = a.Effect == lead.Effect ? title : title + " (its hidden twin)" });
        }
        ForgetEffUnlocks();
        return MoveNote(title, together.Count, fromLabel, toLabel, lead.Origin == to.Name, members.Count - 1, AlsoUnlockedBy(lead.Effect, to));
    }

    /// <summary>
    /// The other technologies whose effects (shown or hidden) unlock one of the things this effect unlocks, as the
    /// staged moves make the tree: the game unlocks it with whichever of them is researched first.
    /// </summary>
    internal List<string> AlsoUnlockedBy(object effect, TechTreeData.Node at)
    {
        var found = new List<string>();
        if (!TechTreeUnlocks.Unlocks(effect)) return found;
        var names = new HashSet<string>(TechTreeUnlocks.NamesIn(effect), StringComparer.Ordinal);
        if (names.Count == 0) return found;
        foreach (var n in _nodes)
        {
            if (n == at) continue;
            bool hidden = false, shown = false;
            foreach (var a in EffEffects(n))
            {
                if (a.Effect == effect || a.Effect == null || a.Effect.GetType() != effect.GetType()) continue;
                if (!TechTreeUnlocks.NamesIn(a.Effect).Any(names.Contains)) continue;
                if (TechTreeUnlocks.IsHidden(a.Effect)) hidden = true; else shown = true;
            }
            if (hidden || shown) found.Add(EffLabel(n) + (shown ? "" : " (hidden)"));
        }
        found.Sort(StringComparer.Ordinal);
        return found;
    }

    internal static string MoveNote(string title, int entries, string from, string to, bool back, int twins = 0, IList<string> alsoBy = null) =>
        (back ? $"{title} is back on {to}, where it is saved: that move is no longer staged."
              : $"Staged: {title} moves from {from} to {to}. Save writes both technologies." +
                (entries > 1 ? $" These {entries} entries are one effect of the game: they move together." : "") +
                (twins > 0 ? $" Its hidden twin{(twins == 1 ? "" : "s")} on {from} move{(twins == 1 ? "s" : "")} with it: the game applies hidden effects too, so it would still unlock there." : ""))
        + (alsoBy != null && alsoBy.Count > 0 ? $" Also unlocked by {string.Join(", ", alsoBy)}: the game unlocks it with whichever is researched first." : "");

    internal static string StaleMoveNote(UnlockMove m) =>
        $"[TechTree] the staged move of {m.title} from {m.from} to {m.to} was dropped: an effect in the move changed on disk or in memory since the move was staged. Reload and drag it again if it should still move.";

    static bool MatchesMove(UnlockMove move, System.Collections.IList effects) =>
        effects != null && move.index >= 0 && move.index < effects.Count && TechTreeUnlocks.EffectKey(effects[move.index]) == move.key;

    int DropStaleUnlockGroups(IEnumerable<UnlockMove> moves, Func<string, System.Collections.IList> effects)
    {
        var stale = moves.GroupBy(m => m.group).Where(g => g.Any(m => !MatchesMove(m, effects(m.from))))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        _unlockMoves.RemoveAll(m => stale.ContainsKey(m.group));
        foreach (var m in stale.Values) Debug.LogWarning(StaleMoveNote(m));
        if (stale.Count > 0) _unlockNote = "An effect changed. Affected unlock moves were dropped. See the Console for details.";
        return stale.Count;
    }

    /// <summary>On every reload: a staged move whose effect is no longer where it was staged is dropped and said.</summary>
    void CheckUnlockMoves()
    {
        ForgetEffUnlocks();
        if (_byName == null) return;
        DropStaleUnlockGroups(_unlockMoves.Where(MoveLive), name => SavedEffects(_byName[name]));
    }

    // A drop or a Take back changes the side strip's rows: done at the next Layout, so that one event never lays out
    // a different strip from the one it draws.
    Action _atNextLayout;

    void StartUnlockDrag(TechTreeData.Node from, TechTreeUnlocks.Unlock u)
    {
        _unlockFrom = from; _unlockDragged = u; _unlockMoved = false; _unlockMouseKnown = false; _unlockTarget = null;
        _unlockDragStart = GUIUtility.GUIToScreenPoint(Event.current.mousePosition);
        // the window gets the button's release also outside itself
        GUIUtility.hotControl = _unlockControl;
    }
    int _unlockControl;
    static readonly int UnlockDragHint = "TechTreeWindow.UnlockDrag".GetHashCode();

    void EndUnlockDrag()
    {
        if (_unlockControl != 0 && GUIUtility.hotControl == _unlockControl) GUIUtility.hotControl = 0;
        _unlockFrom = null; _unlockDragged = null; _unlockMoved = false; _unlockMouseKnown = false; _unlockTarget = null;
    }

    // true = the event was the drag's
    bool HandleUnlockDrag(Event e, Rect canvas)
    {
        if (e.type == EventType.KeyDown && e.keyCode == KeyCode.Escape) { EndUnlockDrag(); e.Use(); Repaint(); return true; }
        if (e.type == EventType.MouseDrag)
        {
            _unlockMouse = e.mousePosition; _unlockMouseKnown = true;
            if (!_unlockMoved && (GUIUtility.GUIToScreenPoint(e.mousePosition) - _unlockDragStart).sqrMagnitude >= DRAG_START * DRAG_START) _unlockMoved = true;
            _unlockTarget = _unlockMoved && canvas.Contains(e.mousePosition) ? DropTargetAt(e.mousePosition) : null;
            e.Use(); Repaint();
            return true;
        }
        if (e.rawType == EventType.MouseUp && e.button == 0)
        {
            if (_unlockMoved && canvas.Contains(e.mousePosition))
            {
                var from = _unlockFrom; var unlock = _unlockDragged; var to = DropTargetAt(e.mousePosition);
                if (to != null && to != from)
                    _atNextLayout = () =>
                    {
                        _unlockNote = MoveUnlock(from, unlock, to);
                        // the pop-up is the short line; the side strip keeps the whole note
                        if (_unlockNote != "") ShowNotification(new GUIContent(_unlockNote.StartsWith("Staged: ", StringComparison.Ordinal) ? UnlockName(unlock) + "  →  " + EffLabel(to) + " (staged)" : _unlockNote.Split(new[] { ". " }, 2, StringSplitOptions.None)[0]), 3);
                    };
            }
            EndUnlockDrag(); e.Use(); Repaint();
            return true;
        }
        // a button pressed again: the release of the drag was not seen (it ended outside the window)
        if (e.type == EventType.MouseDown) { EndUnlockDrag(); Repaint(); }
        return false;
    }

    /// <summary>What the dragged entry says beside the mouse.</summary>
    internal static string DragLabel(string what, string target, bool ownCard) =>
        target == null ? what + ": drop it on another card" : ownCard ? what + ": this is its own card" : what + "  →  " + target;

    void DrawUnlockGhost(Rect canvas)
    {
        if (_unlockDragged == null || !_unlockMoved || !_unlockMouseKnown || Event.current.type != EventType.Repaint) return;
        var box = new Rect(_unlockMouse.x + 12f, _unlockMouse.y + 12f, 34f, 34f);
        GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, UnlockFrame(_unlockDragged.Kind), 0, 4f);
        GUI.DrawTexture(box, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, _unlockTarget != null && _unlockTarget != _unlockFrom ? DROP : new Color(1f, 1f, 1f, 0.5f), 1.5f, 4f);
        var inner = new Rect(box.x + 2f, box.y + 2f, box.width - 4f, box.height - 4f);
        if (TryIcon(_unlockDragged, out var icon, out float aspect)) GUI.DrawTexture(FitInside(inner, aspect), icon, ScaleMode.StretchToFill, true);
        string text = DragLabel(UnlockName(_unlockDragged), _unlockTarget != null ? EffLabel(_unlockTarget) : null, _unlockTarget == _unlockFrom);
        var style = new GUIStyle(EditorStyles.helpBox) { fontSize = 11, wordWrap = false };
        var content = new GUIContent(text);
        var size = style.CalcSize(content);
        GUI.Label(new Rect(box.xMax + 4f, box.y + (box.height - size.y) * 0.5f, size.x, size.y), content, style);
    }

    /// <summary>The selected technology's staged moves, one row per move a person made, each with a button that takes it back.</summary>
    void DrawUnlockMoves(TechTreeData.Node n)
    {
        var mine = _unlockMoves.Where(m => m.from == n.Name || m.to == n.Name).GroupBy(m => m.group).ToList();
        if (mine.Count == 0) return;
        EditorGUILayout.LabelField("Staged moves (Save writes them):", EditorStyles.miniBoldLabel);
        foreach (var g in mine)
        {
            var m = g.Any(x => !x.title.EndsWith(" (its hidden twin)", StringComparison.Ordinal)) ? g.First(x => !x.title.EndsWith(" (its hidden twin)", StringComparison.Ordinal)) : g.First();
            int twins = g.Count() - 1;
            string other = m.from == n.Name ? m.to : m.from;
            string otherLabel = _byName.TryGetValue(other, out var o) ? EffLabel(o) : other + " (not in the tree now: kept, not written)";
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField((m.from == n.Name ? "→ to " : "← from ") + otherLabel + ": " + m.title + (twins > 0 ? $" (and its hidden twin{(twins == 1 ? "" : "s")})" : ""), EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button(new GUIContent("Take back", "Puts it back on " + (_byName.TryGetValue(m.from, out var f) ? EffLabel(f) : m.from) + ", where it is saved: the move is no longer staged."),
                                 EditorStyles.miniButton, GUILayout.Width(70)))
            {
                string taken = g.Key;
                _atNextLayout = () => { TakeBackMove(taken); };
                Repaint();
            }
            if (Event.current.type == EventType.Repaint) TakeBackButtons.Add(new KeyValuePair<Rect, string>(InWindow(GUILayoutUtility.GetLastRect()), g.Key));
            EditorGUILayout.EndHorizontal();
        }
    }

    /// <summary>Takes back one move a person made: its effect and the hidden twins that moved with it.</summary>
    internal void TakeBackMove(string group)
    {
        _unlockMoves.RemoveAll(x => x.group == group);
        ForgetEffUnlocks(); _unlockNote = "";
    }

    /// <summary>
    /// Writes the staged moves: every definition a move touches made writable first (a reference-only one is copied
    /// into the mod folder, as for any edit), then each one's new list of effects, all made before any is written. A
    /// move goes only with both its ends writable and its effect still where it was staged; the others stay staged
    /// (an end without a writable definition) or are dropped and said (an effect no longer there). Returns the moves
    /// written; `note` is the Save line's part about the rest.
    /// </summary>
    int SaveUnlockMoves(out string note)
    {
        note = "";
        int stale = DropStaleUnlockGroups(_unlockMoves.Where(MoveLive), name => SavedEffects(_byName[name]));
        if (stale > 0) note += $" · {stale} unlock move{(stale == 1 ? "" : "s")} DROPPED: an effect changed (see the Console)";
        int waiting = _unlockMoves.Count(m => !MoveLive(m));
        if (waiting > 0) note += $" · {waiting} unlock move{(waiting == 1 ? "" : "s")} with a technology that is not in the tree right now: KEPT staged";
        var live = _unlockMoves.Where(MoveLive).ToList();
        if (live.Count == 0) return 0;
        // Saving an outgoing effect shifts later source indexes, so hold all moves from an origin with a missing end.
        var held = new HashSet<string>(_unlockMoves.Where(m => !MoveLive(m)).Select(m => m.from), StringComparer.Ordinal);
        var writable = new Dictionary<string, UnityEngine.Object>(StringComparer.Ordinal);
        foreach (string name in live.Where(m => !held.Contains(m.from)).SelectMany(m => new[] { m.from, m.to }).Distinct())
        {
            var node = _byName[name];
            // A copy outside Databases is ignored by Build and by the mod. Removing the source with such a target
            // would make the unlock disappear from the mod even if both files were saved.
            if (node.DefModded || TechTreeData.IsDatabasePath(_modPath))
            {
                var def = TechTreeData.EnsureWritable(node, false, _modPath);
                if (def != null && TechTreeData.CanSaveEffects(def))
                {
                    writable[name] = def;
                    continue;
                }
            }
            Debug.LogWarning($"[TechTree] {name} needs a writable definition under {TechTreeData.DatabasesRoot} to save unlock moves.");
        }
        // the effects as those definitions hold them NOW (a copy just made has objects of its own)
        var lists = writable.ToDictionary(kv => kv.Key, kv => TechTreeUnlocks.EffectsOf(kv.Value), StringComparer.Ordinal);
        stale = DropStaleUnlockGroups(live.Where(m => writable.ContainsKey(m.from)), name => lists[name]);
        if (stale > 0) note += $" · {stale} unlock move{(stale == 1 ? "" : "s")} DROPPED: an effect changed while preparing the definitions (see the Console)";
        live = _unlockMoves.Where(MoveLive).ToList();
        foreach (var m in live)
            if (!writable.ContainsKey(m.from) || !writable.ContainsKey(m.to)) held.Add(m.from);
        var go = live.Where(m => !held.Contains(m.from)).ToList();
        int kept = live.Count - go.Count;
        if (kept > 0) note += $" · {kept} unlock move{(kept == 1 ? "" : "s")} skipped (a definition is missing or unwritable; see the Console); KEPT staged";
        if (go.Count == 0) return 0;

        var lists2 = new Dictionary<UnityEngine.Object, List<object>>();
        foreach (string name in go.SelectMany(m => new[] { m.from, m.to }).Distinct())
        {
            var now = new List<object>();
            var own = lists[name];
            if (own != null)
                for (int i = 0; i < own.Count; i++)
                    if (!go.Any(m => m.from == name && m.index == i)) now.Add(own[i]);
            foreach (var m in go) if (m.to == name) now.Add(lists[m.from][m.index]);
            lists2[writable[name]] = now;
        }
        if (!TechTreeData.SaveEffects(lists2))
        {
            note += $" · {go.Count} unlock move{(go.Count == 1 ? "" : "s")} NOT written (see the Console); KEPT staged";
            return 0;
        }
        var savedGroups = new HashSet<string>(go.Select(m => m.group), StringComparer.Ordinal);
        _unlockMoves.RemoveAll(m => savedGroups.Contains(m.group));
        ForgetEffUnlocks();
        _unlockNote = "";
        // counted as a person made them: a hidden twin that went along is said, not counted
        int moves = savedGroups.Count, twins = go.Count - moves;
        if (twins > 0) note = $" (with {twins} hidden twin{(twins == 1 ? "" : "s")})" + note;
        return moves;
    }

    // ── Save / Revert ─────────────────────────────────────────────────────────
    void CommitChanges()
    {
        if (_pending.Count == 0 && _unlockMoves.Count == 0) return;
        _artConflictNote = "";
        // With an offset to write, the list is read again FIRST, before anything of this Save touches the project:
        // a file another program held a moment ago is readable by now (the verdict of the last read stuck, and Save
        // said "cannot be used" about a list with nothing wrong in it), and a source that went missing is found
        // missing while Unity's .meta still says it existed (the AssetDatabase.Refresh below drops that .meta, and
        // the write after it would then start a new list from the deployed copy). The review of PR #396.
        if (_pending.Values.Any(p => p.ArtX.HasValue || p.ArtY.HasValue))
        {
            LoadArtOffsets();
            if (_pending.Count == 0 && _unlockMoves.Count == 0) { Repaint(); return; }   // the list held every staged offset already
        }
        GUIUtility.keyboardControl = 0;
        _shiftNote = "";   // "Staged: Save writes it" is over
        // Each PART leaves the overlay when it is written, and only then: a skipped part stays staged, a written one
        // does not (it stayed staged with a skipped one, and was written again by the next Save; review 2026-11-21).
        int pos = 0, pre = 0, vis = 0, eras = 0, texts = 0, images = 0, skipped = 0, absent = 0;
        // Read BEFORE anything is written: an offset is saved as the pair the window shows.
        var arts = ArtUnreadable ? new Dictionary<string, ArtRules.Offset>()
                 : _pending.Where(kv => (kv.Value.ArtX.HasValue || kv.Value.ArtY.HasValue) && _byName.ContainsKey(kv.Key))
                           .ToDictionary(kv => kv.Key, kv => EffArtEntry(_byName[kv.Key]));
        int artsHeld = ArtUnreadable ? _pending.Count(kv => (kv.Value.ArtX.HasValue || kv.Value.ArtY.HasValue) && _byName.ContainsKey(kv.Key)) : 0;
        foreach (var kv in _pending)
        {
            if (!_byName.TryGetValue(kv.Key, out var node)) { absent++; continue; }   // not in the tree right now: kept
            var p = kv.Value;

            // ONE writable mapper for all of its parts: the position, the texts, the image
            bool positionStaged = p.X.HasValue || p.Y.HasValue;
            if (positionStaged || p.Title != null || p.Description != null || p.Image != null)
            {
                var mapper = TechTreeData.EnsureWritable(node, true, _modPath);
                if (mapper == null) skipped += (positionStaged ? 1 : 0) + (p.Title != null ? 1 : 0) + (p.Description != null ? 1 : 0) + (p.Image != null ? 1 : 0);
                else
                {
                    // NOT registered with Undo, on purpose (review 2026-11-21, executed on the real ENC data). With it,
                    // a later Ctrl+Z — pressed to take back a staged drag, which Undo never held — took the SAVED
                    // positions back in memory while the file kept them, said nothing, and the next Save wrote the
                    // old values over the saved ones under "Saved: 1 position".
                    if (positionStaged)
                    {
                        TechTreeData.WritePosition(mapper, p.X ?? node.BaseX, p.Y ?? node.BaseY);
                        pos++; p.X = null; p.Y = null;
                    }
                    if (p.Title != null) { if (TechTreeData.WriteText(mapper, "Title", p.Title)) { texts++; p.Title = null; } else skipped++; }
                    if (p.Description != null) { if (TechTreeData.WriteText(mapper, "Description", p.Description)) { texts++; p.Description = null; } else skipped++; }
                    EditorUtility.SetDirty(mapper);
                    // the image LAST: it is written through the serialized form, which takes the object as the writes above left it
                    if (p.Image != null) { if (TechTreeData.WriteImage(mapper, TechTreeData.TechnologyImageKeys, p.Image)) { images++; p.Image = null; } else skipped++; }
                }
            }

            // ONE writable definition for all of its parts.
            if (p.Prereqs != null || p.Visibility.HasValue || p.Era != null)
            {
                var def = TechTreeData.EnsureWritable(node, false, _modPath);
                if (def == null) skipped += (p.Prereqs != null ? 1 : 0) + (p.Visibility.HasValue ? 1 : 0) + (p.Era != null ? 1 : 0);
                else
                {
                    if (p.Prereqs != null)
                    {
                        if (TechTreeData.WritePrereqs(def, p.Prereqs.ToArray())) { pre++; p.Prereqs = null; }
                        else skipped++;
                    }
                    if (p.Visibility.HasValue)
                    {
                        if (TechTreeData.WriteVisibility(def, p.Visibility.Value)) { vis++; p.Visibility = null; }
                        else skipped++;
                    }
                    // the era LAST: it is written through the serialized form, which takes the object as the writes
                    // above left it
                    if (p.Era != null)
                    {
                        if (TechTreeData.WriteEra(def, p.Era)) { eras++; p.Era = null; }
                        else skipped++;
                    }
                    EditorUtility.SetDirty(def);
                }
            }
        }
        // The moves of what a technology unlocks LAST: they take the effects as every write above left the definitions
        // (the era is written through the serialized form, which makes the definition's effect objects anew).
        int unlockMoves = SaveUnlockMoves(out string moveNote);

        if (unlockMoves == 0) AssetDatabase.SaveAssets();   // the unlock write already saved dirty assets on success
        AssetDatabase.Refresh();

        // The rule switches go to the Tech Requires All list in one write: each as an operation on the list as it is
        // now (add or remove that one name), so entries made in that list's own window meanwhile are kept.
        var rules = _pending.Where(kv => kv.Value.RequireAll.HasValue && _byName.ContainsKey(kv.Key))
                            .ToDictionary(kv => kv.Key, kv => kv.Value.RequireAll.Value);
        string ruleNote = "";
        var outcome = RegistryRules.SaveOutcome.Saved;
        if (rules.Count > 0)
        {
            outcome = TechRequireAllRegistry.SetRules(rules, out bool changed);
            ruleNote = RuleNote(rules.Count, outcome, changed, TechRequireAllRegistry.DeployPending);
            if (outcome == RegistryRules.SaveOutcome.Saved)
                foreach (var k in rules.Keys) _pending[k].RequireAll = null;
        }
        // The list's own window judges its rows by the prerequisites and shows the list: both may have changed. Also
        // after an unsettled write, which may have landed.
        if (pre > 0 || (rules.Count > 0 && outcome != RegistryRules.SaveOutcome.Refused)) TechRequireAllWindow.RefreshOpenWindows();

        // The image offsets go to HAF's card image list in one write, the same way: each as an operation on the list
        // as it is now. An offset leaves the overlay only when the list is known to hold it.
        string artNote = "";
        if (arts.Count > 0)
        {
            var conflicts = new List<string>();
            foreach (var k in arts.Keys)
            {
                var current = SavedArt(_byName[k]);
                var edit = _pending[k];
                if (!edit.ArtBase.HasValue || edit.ArtBase.Value.Same(current)) continue;
                conflicts.Add($"{ShortName(k)} ({ArtText(current)})");
                edit.ArtBase = current;
            }

            if (conflicts.Count > 0)
            {
                _artConflictNote = "The saved offsets changed for " + string.Join(", ", conflicts) +
                    ". Your image offsets are still staged. Save again to apply them, or enter the saved values to keep them.";
                artNote = " · " + _artConflictNote;
            }
            else
            {
                var artOutcome = TechCardArtRegistry.SetOffsets(arts, _artVerdict.LoadedVersion, out bool artChanged);
                artNote = ListNote($"{arts.Count} image offset{(arts.Count == 1 ? "" : "s")}", arts.Count, TechCardArtRegistry.ArtifactName, artOutcome, artChanged, TechCardArtRegistry.DeployPending);
                if (artOutcome == RegistryRules.SaveOutcome.Saved)
                    foreach (var k in arts.Keys) _pending[k].SetArt(null);
            }
        }
        else if (artsHeld > 0)
            artNote = $" · {artsHeld} image offset{(artsHeld == 1 ? "" : "s")} NOT written: the card image list cannot be used as it is (the side strip says why); KEPT staged";

        Debug.Log($"[TechTree] Saved: {pos} position, {pre} prerequisite, {vis} visibility change(s)" + (eras > 0 ? $", {eras} era change{(eras == 1 ? "" : "s")}" : "")
                + (texts > 0 ? $", {texts} title / description change{(texts == 1 ? "" : "s")}" : "") + (images > 0 ? $", {images} image change{(images == 1 ? "" : "s")}" : "")
                + (unlockMoves > 0 ? $", {unlockMoves} unlock{(unlockMoves == 1 ? "" : "s")} moved" : "") + moveNote + ruleNote + artNote
                + (skipped > 0 ? $" · {skipped} skipped (no writable target — see step 5; those edits are KEPT staged)" : "")
                + (absent > 0 ? $" · {absent} technolog{(absent == 1 ? "y" : "ies")} with staged edits {(absent == 1 ? "is" : "are")} not in the tree right now: those edits are KEPT staged (Revert discards them)" : "") + ".");
        foreach (var k in _pending.Where(kv => kv.Value.IsEmpty).Select(kv => kv.Key).ToList()) _pending.Remove(k);
        Reload(keepView: true, rules: rules.Count > 0 || arts.Count > 0);
    }

    /// <summary>The part of the Save line about the rule switches: what the outcome guarantees, and no more.</summary>
    internal static string RuleNote(int count, RegistryRules.SaveOutcome outcome, bool changed, bool deployPending) =>
        ListNote($"{count} rule switch{(count == 1 ? "" : "es")} (OR / AND)", count, TechRequireAllRegistry.ArtifactName, outcome, changed, deployPending);

    /// <summary>
    /// The part of the Save line about what went to one of HAF's lists (the rule switches, the image offsets):
    /// <paramref name="what"/> names them, <paramref name="artifact"/> is the file the game reads.
    /// </summary>
    internal static string ListNote(string what, int count, string artifact, RegistryRules.SaveOutcome outcome, bool changed, bool deployPending)
    {
        if (outcome == RegistryRules.SaveOutcome.Refused)
            return $" · {what} REFUSED — nothing of {(count == 1 ? "it" : "them")} was written (the Console says why); KEPT staged";
        if (outcome != RegistryRules.SaveOutcome.Saved)
            return $" · {what} could NOT be confirmed — the list may or may not hold {(count == 1 ? "it" : "them")} (see the Console); kept staged unless the reload that follows finds {(count == 1 ? "it" : "them")} there";
        if (!changed)
            return $", {what}: the list already held {(count == 1 ? "it" : "them")}, so nothing was written or deployed";
        return (deployPending
            ? $", {what} — written to the project, but the game's {artifact} is not refreshed yet (see the Console)"
            : $", {what} -> {artifact}; relaunch the game to apply");
    }

    void RevertChanges()
    {
        if (!Dirty) return;
        int gone = _pending.Keys.Count(k => !_byName.ContainsKey(k)) + _unlockMoves.Count(m => !MoveLive(m));
        int count = _pending.Count + _unlockMoves.Count;
        if (EditorUtility.DisplayDialog("Revert", $"Discard {count} unsaved change(s)?" + (gone > 0 ? $"\n\n{gone} of them belong to technologies that are not in the tree right now." : ""), "Discard", "Cancel"))
        { _pending.Clear(); _unlockMoves.Clear(); _unlockNote = ""; ClearLastShift(); _shiftNote = ""; _artConflictNote = ""; Reload(keepView: true, rules: false); }
    }

    // ── helpers ───────────────────────────────────────────────────────────────
    static string ShortEra(string era)  => string.IsNullOrEmpty(era) ? "" : era.Replace("Era", "E");
    /// <summary>A technology's internal name as a card shows it: without the "Technology_" every one of them starts with.</summary>
    internal static string ShortName(string name) =>
        name != null && name.StartsWith("Technology_", StringComparison.Ordinal) ? name.Substring("Technology_".Length) : (name ?? "");
    static string ShortTier(string tier) => string.IsNullOrEmpty(tier) ? "" : tier.Replace("Tier", "T");
}

/// <summary>
/// Searchable tech picker for adding a prerequisite. Groups candidates by era for
/// navigability; AdvancedDropdown's built-in search filters across all of them.
/// Maps the picked item back to a tech name by item reference (no id juggling).
/// </summary>
class TechPickerDropdown : AdvancedDropdown
{
    readonly List<TechTreeData.Node> _candidates;
    readonly Action<string> _onPick;
    readonly Dictionary<AdvancedDropdownItem, string> _map = new();
    // The list's heading. LOCAL CHANGE to this file (2026-11-20): the heading was the fixed text "Add prerequisite";
    // TechRequireAllWindow.cs reuses this picker and passes "Add technology" as the fourth constructor argument.
    // This viewer came from another modder's tool (the user, 2026-11-20; the file carries no credit line and the
    // history starts at its move into this repo). If the file is ever replaced by a newer copy of that tool, keep
    // the `title` parameter or TechRequireAllWindow stops compiling. Recorded in docs/Review-Backlog.md.
    readonly string _title;

    public TechPickerDropdown(AdvancedDropdownState state, List<TechTreeData.Node> candidates, Action<string> onPick,
                              string title = "Add prerequisite")
        : base(state)
    {
        _candidates = candidates;
        _onPick = onPick;
        _title = title;
        minimumSize = new Vector2(320, 420);
    }

    protected override AdvancedDropdownItem BuildRoot()
    {
        var root = new AdvancedDropdownItem(_title);
        foreach (var era in _candidates.Select(c => c.Era).Distinct()
                                       .OrderBy(e => string.IsNullOrEmpty(e) ? "zzz" : e))
        {
            var eraItem = new AdvancedDropdownItem(string.IsNullOrEmpty(era) ? "(no era)" : era);
            foreach (var c in _candidates.Where(c => c.Era == era).OrderBy(c => c.Label))
            {
                var it = new AdvancedDropdownItem($"{c.Label}   ({c.Name})");
                _map[it] = c.Name;
                eraItem.AddChild(it);
            }
            root.AddChild(eraItem);
        }
        return root;
    }

    protected override void ItemSelected(AdvancedDropdownItem item)
    {
        if (_map.TryGetValue(item, out var name)) _onPick(name);
    }
}
