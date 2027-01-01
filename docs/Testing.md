# Testing

HAF is verified in **three tiers**, each a machine, each at the level where its bug class actually lives:

| Tier | Runs | Guards |
|---|---|---|
| **Unit tests** — **3,124 as of 2026-11-24** (`dotnet test` prints the live number; this one drifts) | `dotnet test`, the pre-push gate, CI | the pure logic: registry/parse/era, pack resolution + merge + tuning tables, pose math, dial config, the session-state rule, the smoke **verdict and classifiers**, and since 09-14 the kernels behind the game-touching code: the descriptor repoint, the multi-mesh quad estimator + partition, the district density boost, the Vehicle Lab's probe-row parser |
| **Headless game checks** | `tools/check-catalog.sh` in the push gate; `tools/check-bindings.sh` on demand / after a game update | **two halves of one claim**: `check-catalog.sh` proves the catalog **covers the code** (every by-name literal at a reflection site is catalogued or allowlisted with a reason), `bindcheck` proves it **resolves** against the real DLLs; `typeprobe --find` / `--exact` locate a seam or a member's owner before a binding is written |
| **In-game smoke test** — `[load]` automatic, `[full]` on the F8 button | every load (a few ms, once), and on request | the injecting half, read from the **engine**: bindings, registry, roles, assets, sounds, files, GPU budget, district tiles and textures, patched seams — and, on the button, every live pawn on *our* skeleton, pose-hook liveness, the sub-pawn walk vs a scene scan, the write-back self-test |

> **This page owns the test count.** Nowhere else states it. On 2026-08-23 this file said **589** in the table above
> and **681** twelve lines further down, while `dotnet test` reported **705** — the same drift
> [Shared-Schema.md](Shared-Schema.md) already fences off for the field count, caught here by a review rather than by a
> guard. Re-check with `dotnet test Tests/HumankindAssetFramework.Tests.csproj -c Release` and read the `Total:`.
> The number counts expanded `[Theory]` cases, so it moves faster than the count of test *methods*.

**The unit suite runs under one culture on every machine (2026-11-23).** `Tests/TestBootstrap.cs` sets `nl-NL` as the
culture of every test thread before the first test: a decimal comma, and a `.` that groups thousands, so a parse or a
format that lost its `InvariantCulture` reads `1.5` as 15 or not at all, and a test sees it. Before this date the suite
took the machine's culture: the author's machine is Dutch and CI's runner is en-US, where such a defect is right by
accident. Setting the environment variable `HAF_TEST_CULTURE` to a culture name runs the suite under that culture
(`tr-TR` for the dotless i, `en-US` to see what a dot-decimal machine hides). The name must be one the runtime lists,
spelled as it lists it: Windows makes up a dot-decimal culture for any well-formed tag (`xx-YY`, `en-UK`), so any other
name fails every test that touches the test assembly's code; the sentence that says why is in the output at
`dotnet test`'s default verbosity (under `-v q` only the failures show). The push gate removes the variable, in any
spelling of its name, before its own run of the suite.
`Tests/TestCultureTests.cs` holds that the forced culture, the instance itself and not only its name, is in force on
the test thread and on worker threads, and gives every float a pack can set (the shared schema's, the plugin-only
`rotorSpinSpeed`, and `position`) a fraction that must read the same through the regex fallback of `ParseModels` as
through the JSON parser. Not held by any test: the `muzzleOffset` and `handPropAngles` strings, which are parsed
inside the injection code; what the code formats (a config value the F8 window writes back, a cache key, warnings,
reports and log lines); and culture-sensitive casing (the default culture is not Turkish).
`Tests/test_culture_override.py` checks the default and named overrides by reading VSTest's TRX result for the
test thread's active culture. A made-up name fails the run and names the refused value. How a number
may be SPELLED is held beside it, in `Tests/RegexFallbackNumberTests.cs`: every float dial and `position` read
fourteen spellings (plain, negative, and exponent forms with either sign and either case) as the JSON parser and the
runtime's own parse do, and the district fallback's flat height and a unit-scale rule read exponent forms too;
spellings that are not JSON (`+1.5`, `0.5f`)
read as the number they start with; a quoted number reads on both paths; and a dial left out of an entry defaults
the same through the fallback as through the parser. District recovery tests cover omitted and unreadable fields,
a truncated final entry, lookalike objects outside the `districts` array, and seven damages to the array's own
structure (a missing closing quote or brace, a missing opening brace, an array that lost its colon, a stray `]`
between two districts, a name written last) after which every district must still come back with its own values;
a district with a `parts` array of objects and one stray brace must cost no later district; a registry with no
`districts` array must recover nothing and say why.
The model fallback has the same protection (`Tests/ModelFallbackStructureTests.cs`), in two halves that matter
equally. Damages after which every model must come back: seventeen to the structure of a three-model pack, each
held to the way it is read (the brace walk, or the recovery around each `resourceName`), and the hand edits a
review of the pushed fix made on copies of the real pack (a name line above its brace, the last two lines of a
model deleted, a quote lost in the name key itself). And files the recovery must leave alone, because it ignores
strings and the walk does not: an unpaired bracket in a model, a second `resourceName` in one model (nested object,
array of objects, comment, written twice, as a value, and three of these behind a brace in a string), a remark
between two models that quotes a name, brackets inside strings, arrays beside the models array, a name behind a
sound array, and ten documents without a models array. Measured on the reference pack with each of its 51 models
damaged in turn (205 copies): every model right in every copy, where the braces alone read about half of them.
Three earlier versions of the recovery failed the second half, each stopped by a review that ran it - the third
after its push; see the CHANGELOG entry. The lesson for the next reader of this kind: single characters and a
fixed list of damages are not what a hand does to a file, and the harness that showed it is kept in the review's
scratch folder (66,416 hand-edited copies of the two real files, old reader against new).
The recovery's string, boolean and numeric fields also matched the JSON reader on the live registry, its valid backup,
and the 2026-08-20 backup after repairing its missing comma for the comparison.

The unit suite is a deliberate, bounded suite, not a coverage target: it guards the functions where bugs have actually
hidden, and stops there on purpose. What it cannot reach — the ~18k lines that reflect into a running game — is not
left to eyes: the smoke test reads the engine's own state, and its load tier needs no one to press anything.

```
dotnet test Tests/HumankindAssetFramework.Tests.csproj -c Release
```

`WeakKeyedTests`, `MeshDropWatchTests` and `SessionStateTests` hold the runtime weak-state replacement (2026-11-05):
one value per reference key, reentrant and concurrent factories returning the canonical value, factories able to wait
for another thread using the map, and dead-key sweeps retaining live records. GC fixtures explicitly root temporary
keys until their initial counts are captured, then release them across a non-inlined helper boundary; collections
are forced on both sides. The weak-table field guard has a planted generic fixture covering static, instance,
container, array and property storage. The original implementation failed five focused review checks; all 28 focused
cases pass after the fixes. An isolated Unity 2021.3.1 embedded-Mono probe also passed 64 rounds of allocation pressure
and parallel live-key lookups with incremental GC enabled, plus factory re-entry and cross-thread access. This checks
the replacement's behavior; the original native game crash was not reproduced by a standalone test.

**Map view persistence (2026-12-17):** `CameraViewTests` holds the geometry (against the game's focus formula, copied
into the test) and the side-file's format. `bash tools/camera_view_game_drill.sh` runs the hooks in a temporary Unity
project on the installed game's startup controller, camera controller, camera mover and descriptor serializer, with a
real `Camera` (89 checks including the 33 for free map rotation and eight for yield icon rendering, outside the push gate). The control opens on the capital. The drill covers
same-second overwrites, failed saves, transitions between sandboxes in the same campaign, and switch changes during
play, between load and presentation, and during a save. It exercises `CameraPersist.SetEnabled` (the handler called by
F8), including a failed config write, and a live change to the BepInEx entry. The F8 click and the poll in `Plugin.Update`
still require an in-game check. The drill uses a flat map, synthetic zoom curves and input, and stand-ins for the bodies
of `Sandbox.Save` and `Sandbox.Load`.

**Free map rotation (2026-12-28):** `CameraFreeRotateTests` holds the turn back to north (the short way round for
every heading, the camera's transform reporting -170 as 190) and the limit test; `CameraViewTests` holds the heading in
the side-file (five values, four from before it) and that point and heading together bring a turned camera back. Thirty-three checks of
`tools/camera_view_game_drill.sh` run the plugin's poll, its load restore and its Harmony prefix on the game's cinematic start method with its body stubbed. They cover the control with the switch
off, a full circle and more with it on, the camera staying turned, face north, the switch going off while turned
(no one-frame jump, the game's limit back afterwards), a save made while turned and loaded (the same camera, heading
included), a four-value file, a load with the switch off, a session without a saved view, the next session's mover, a cinematic (north at once,
the game's own limit for its length, the player's heading afterwards), switching off from a heading the camera reports
above 180, off-then-on in mid-turn, chained cinematics, enabling during a cinematic, detaching a live mover,
saving immediately after disabling, the capital focus behind the loading screen, and a saved heading deferred until
the active cinematic ends. The
turning and the game's own reset key were seen in the game on 2026-12-28 (switched on by hand in a running game); a session that starts with it on, the F8 button, switching off while turned,
a loaded save's heading, a cinematic on a turned map and how the game looks from behind have no in-game report yet
([Camera-Rotation](Camera-Rotation.md)).

**The yield icons turned with the map (2026-12-29):** `CameraIconTurnTests` holds the turned frame's arithmetic (the
place kept, the offset turned, each of the four camera values turned, the plain frame the game's own to the bit, the
heading as the camera's yaw with its sign), through `IconFrame.For`, the function that makes the five values the
plugin's writer sets. Seven rows of `tools/yield_shader_build.sh` draw the frame the plugin's own writer puts on a
material, against particles whose directions are turned, with the camera values as globals as the game sets them:
three with the game's own icon shader (its icon pass and its disc-and-number pass at four headings, and the plain
frame in both), one for the icon's shift along the map (the icon pass), one for the game's order (the draw recorded
first, the material written after it, the buffer then executed through a render pipeline's context; the other rows
write first), two with HAF's shader (flat and standing).
Their encoding camera stands aside and tilted, as the game's does; from straight above the middle a writer that left
the camera's place or its forward axis unturned drew the same picture. These rows run by hand, not in the push gate.
The camera drill exercises the three Harmony hooks with the installed game's matrix binders and pass fetcher.
It covers a turn and new draw buffer after Update, a material switch, separate passes and cameras, and the return
to stock rotation. It uses a small registered pass in the editor. The complete render pipeline still needs a playtest.

**Technologies that require all prerequisites (2026-11-20):** `TechRequireAllRulesTests` (26 cases) holds the pure
rules: the list parser (a broken file is no names plus a reason, never an empty list), the ALL rule, and the queue plan
(both parents, a completed parent left out, a diamond, a parent already queued, an era lock, a cycle, an unknown name).
The planner also refuses a locked technology whose prerequisite names are all unknown and uses the vanilla route
for a listed technology with only one prerequisite. Three cases hold the tech screen's hint: the marked title, the
tooltip line (a config text with a stray brace must not throw) and that the line is added once.
`bash tools/tech_requires_all_game_drill.sh` runs the hooks against the **installed game's own assemblies**. The push
gate runs it since 2026-11-23 (the step *TechRequireAll game drill*, the first of the four game drills that end the
lane; it SKIPs on a machine without
the game, and CI, which has no game, does not run it): the unit suite holds the pure rules only, and a planted
`names.Length < 2` → `< 3` in `StillLocked` passed all 2,908 unit tests while this drill failed four checks. A game
update that changes a hooked method fails this step, and with it every push, until the hooks follow. The
35 checks cover state updates, locked enqueue, cascading removal and the tech screen's mark. For the mark the game's
own `TechnologyItem.RefreshTooltips` runs on items built without Unity, with three UI leaves stubbed (the description
builder and the two widget setters): a listed technology gets the mark and the tooltip line, first with internal
names and then with the titles the screen showed for its prerequisites, three refreshes write its label once, and an
unlisted technology with the same prerequisites is untouched; the control shows the plain title without the hook.
The drill changes the current prerequisite snapshot for an already-bound node. Its tooltip updates to the new names,
and reducing the list to one prerequisite removes HAF's mark while preserving a title written elsewhere.
No pixel is drawn in the drill: how the mark looks is judged in the game. Four assertions share a prerequisite array
between a listed and an unlisted definition in both registration orders. Before the fix, whichever definition came
last supplied the rule for both. The game drill runs the original state update loop with the era check, Sandbox frame
read, and empire counter updates stubbed. In the overlapping-branch fixture,
removing A from the queue also removes B and T and leaves the unrelated X. Before the fix, the game's cascade tried
to remove T twice and threw; the control now shows that on the unpatched game, with the queue and its three
constraints built by hand as a save carries them (in the order the plan writes them: with `A>T` first in the list the
cascade takes T before B and nothing is visited twice). The script then runs a second time with **no list file**
(12 checks): the feature is inactive, the game's ANY rule is back, the tech screen's title is plain, and the same
saved queue is still removed cleanly, because the removal guard is not gated on the list. With the old list-gated guard planted back, that run fails with
the game's `ArgumentOutOfRangeException`. Leaf queue mutations that need the live Sandbox are replaced by list
operations. Both stages must exit zero and finish with `DRILL PASS`. The wrapper tests reject a stage that exits
zero after only loading the assemblies.
Set `HAF_DRILL_MONO` to run the checks under the Unity editor's Mono as well. That Mono crashes while exiting, and the
script compares its exit code with a load-only control (139). On 2026-11-21, with the push gate and the game running
beside it, one run of three exited 127 after `DRILL PASS` and was reported as a failure; two reruns exited 139. A
failure of that shape (every check passed, only the exit code differs) is the runtime's exit, not the hooks: rerun.
`bash tools/tech_requires_all_unity_drill.sh` drives the real Tech Requires All window and the Tech Tree viewer in one
temporary Unity project and reads every deployed list back with the plugin's parser: 403 checks, held by the
script's expected count (14 before PR #301,
which were the list window's own: add, save, reopen, remove). The viewer's part:
- **The two windows on one list.** The OR / AND switch is staged and written on Save; an open list window without
  unsaved changes follows, one with unsaved changes keeps them and has its save refused; the viewer picks up the list
  window's save, an accepted empty list and a deployed stale one at its next draw; a save over a broken list writes
  nothing and keeps the switch staged; a switch the list already holds is not called changed.
- **Save into real assets** of stand-in types in the temporary project: a position goes into the mapper's two
  fields, prerequisites and visibility into the definition, each written part leaves the staged set, the reload
  reads them back, a reference-only definition is copied once for two parts, a standalone mapper is not copied over
  its definition's file, and an Undo after a Save takes nothing of it back.
- **Moving an unlock** (34 checks), on stand-in definitions that keep their effects as a list of an
  abstract type (`[SerializeReference]`; Odin in the game), driven with mouse events: a click on an icon stages
  nothing; a drag onto another card stages the effect and its hidden twin as one move, the cards draw the rows as
  the move makes them, and the note names the other technology that unlocks it; no move on its own card, off the
  canvas, after Esc or with Edit OFF; one effect with two entries moves both; a moved entry dragged on, then back
  home (no move left, and the third card's own hidden copy untouched); a side strip row dragged, its Take back
  button pressed; the moves through Unity's serializer; a move whose effect changed under it is dropped and said;
  Save into real assets, read back from the files after a forced re-import (each list in the rule's order, a
  reference-only definition copied first, the reference file untouched); a Save that cannot write one move out of a
  technology writes none out of it, and all stay staged across its reload; a drag after the definition changed in
  memory is refused. The drill also changes a DLC requirement without changing the icon, checks that effect
  keys distinguish reference boundaries, and verifies that a hidden effect with extra unlocks stays on its
  technology. Changing a hidden twin cancels the entire move on Reload and on Save. A reference copy outside
  `Assets/Databases` is refused. When a Unity save callback skips the destination, the source is restored on
  disk and a retry saves the staged move once.
  A separate Odin run on a copy of the ENC collection checked Bank and its hidden twin after forced reimport,
  both within the original collection and after copying the two reference definitions into an override collection.
- **Staged edits:** kept across a reload that does not find the technology, and across a round trip of the window
  through Unity's own serializer with everything in memory wiped (all nine kinds of edit, the selection, the view).
- **Title, description and image** (2026-11-22, 33 checks): staged with the other kinds (kept with the others by a
  save that cannot write them, and across the serializer round trip), typed back to no change, a key title or
  description shown translated and kept when its text is typed back, a typed `%` key resolved for the card,
  line ends. The drill TYPES into the real Title and Description fields (each stages only its own; with Edit OFF
  nothing) and records the title each card draws. Saved into a real mapper asset whose texts are inherited as in
  the game: texts and both image entries, a description alone, Picto untouched, the Save line, Undo after the
  Save. The writers on their own; the image GUID conversion against a real ENC pair; "Own"; an embedded texture
  refused; the bundle rule on a build-settings asset of the temporary project; the notes; the card drawing a
  staged image (pixels).
- **Eras, separators and the artwork's place** (2026-11-22, 46 checks).
  - The era is a staged edit: it survives the serializer round trip with the other kinds and a save while its
    technology is absent (the Save keeps it staged), typing the saved era back clears it, and the card shows the
    staged era.
  - Saved into real asset files of the temporary project; the definition stand-in has the game's kind of era
    reference (a struct that keeps one serialized string and an in-memory name). An era saved with prerequisites
    and visibility in one Save: all three are read back from the FILE's text, and the Save line counts them. An
    era alone is a Save too and leaves the other values. Undo after it takes nothing back. The in-memory name
    follows the write. A reference-only technology's era goes into its one copy. An asset without an era
    reference, and no era, are refused.
  - The project's eras as `TechTreeData.Eras` reads them, from stand-in `EraDefinition` assets in Databases, the
    reference folder and elsewhere: precedence, order by index, the cost per tier.
  - The separator rule on built cases (the halfway point, the leftmost card listed anywhere, no separator beside
    an era without a card, overlapping eras, an index the project does not have) and through the window on
    asset-backed cards (a technology without a UI mapper, switched off, or without the TechnologyScreen bit does
    not count; the staged era and column do). The separators as DRAWN, from what the drawing records: under the
    cards, the line's ends where the view puts them at a zoom and pan of the drill's choosing; the numerals at the
    top of the view beside the line, staying there when scrolled, at the line's top end where the line begins
    below the view's top, and at a readable size far out; no piece of a line outside the canvas.
  - The Roman numerals (repeating ones too), the line's lean and height, the side strip's choice (a saved era
    the project does not have stays choosable; no eras found) and notes, the cost warning and the era-exclusive
    note.
  - **The draw order, by pixels.** One card has an opaque red artwork. After a repaint the drill reads the
    window's pixels (`TechTreeWindow.AfterCanvasDrawn`): red where the title's line crosses the artwork, on the
    card's face under it and over the neighbouring card; the selected neighbour's gold edge over it; faint when
    the technology is switched off; two control points. A click over the neighbouring card selects the artwork's
    card.
  - Not driven: the era popup (the checks stage an era by `SetEra`, as the popup does).
  - Planted defects: the PR's own 32 (31 caught), then a reviewer's 71 more, of which 57 survived the PR's
    drill; see the CHANGELOG entry for the rerun against the fixed drill.
  - On the real data (scratch projects under `C:/tmp/haf-build/review4` and `review5`, not in the repo): the
    separators against a separate implementation of the game's rule on the ENC and the game's own data, a
    combined Save diffed, screenshots.
- **What a technology unlocks** (2026-11-22, 37 checks), on stand-ins that have the game's SHAPES, because the
  reader works by name and by shape: the override is absent unless set, the faction rule is an enum, a reference
  is a struct with a private field, `UnitDefinition` is abstract with a concrete subclass, and the constructible
  base type carries the game's full name. Each expectation is written from the game's rule and the input.
  - Which constructible stands for an unlock (for everyone before another culture's, the exclusion list of the
    base Harbour, "is or ever was the starting tribe", the highest level, the later one on a tie), and the frame
    kind through base types.
  - One technology with 24 effects of every kind: the entries and the game's ORDER in one string (no two
    entries of it compare equal, so the string does not depend on the sort's algorithm), then per kind the name,
    the mapper it is looked up by, the title, the image key (with decoy images under every key the game does not
    ask for) and whether the game draws it.
  - Two units of one `SortPriority` behind a bonus: the order the game's `List.Sort` leaves, which is not the
    stable one.
  - The index on real assets of the temporary project: Databases over the reference folder over anywhere else;
    constructible, resource and cost modifier definitions told apart; an asset without an Images list is no
    mapper.
  - The row as a plan (which boxes, which entry in each, the `+N` box, the culture mark) and its rectangles at
    two card sizes; the side strip's heading and lines.
  - The icon copies, by pixels: a pictogram comes out white, transparent outside and solid inside, at twice the
    field's size with mip levels; a colour icon is its own rectangle of the atlas, the right way up, colours and
    alpha as stored; the render target that was active is put back. A control check holds the drill's own pixel
    reading to a known texture.
  - Planted in the reworked code: 94 defects, 93 caught. The one that survived was the largest: with the card's row not drawn at all the drill still passed, because the side strip loaded the same image. That check now draws with nothing selected, and the plant fails it. How the row LOOKS (frame colours, the faint draw of another culture's entry) is in no check; that is judged from screenshots.
  - On the real data (scratch projects under `C:/tmp/haf-build/review4`, not in the repo): the reader against a
    second implementation of the game's rules on all 217 ENC technologies and the game's own 93, an icon census,
    and screenshots of the real window. Numbers in the CHANGELOG entry.
- **Shift** (2026-11-21; the rule to the left and Take it back 2026-12-12; 33 checks, one of them the side strip's
  layout): the cards right of a card move together and the others stay, the opposite number takes a right shift
  back, a card in the anchor's own column is not moved, and the texts. To the left: the move stops where a moving
  card would run into a card that stays (11 of 20 asked, T against A, the two cards ending LEFT of the anchor, where
  the opposite number finds nothing to move); a card in the next column on rows of its own does not stop it; one
  more column and the pair is named; a switched-off technology stops nothing and column 0 does. Take it back: the
  record is still there after a Reload with the shift still staged, puts the cards where the shift found them, does
  nothing a second time, and leaves a card alone that was moved by hand since, including a row-only move across
  serialization. A new editor session drops both a staged and a saved shift's take-back record. Huge right shifts
  stop the whole group at the last representable column and can be taken back. `ShiftLimit` as a function: nine
  cases, including the minimum integer request and extreme coordinate differences. The toolbar's actual control
  bounds are checked at 500, 600, 900, 1100 and 1400 pixels, with the wider Save label for missing technologies:
  Vanilla links and Apply stay inside the window and above the canvas. Not run there: Revert (its dialog answers No in a batch editor) and the button's place in the strip, which
  was looked at in a picture. The plants of 2026-11-21 (including the anchor's column, no limit, moving the rows
  too) were against the rule this replaced.
- **Input through the real `OnGUI`:** a click that slips is no drag, a column of movement is a column, nothing moves
  while a row is under two pixels.
- **Geometry and links:** the card's size and the column and row steps against the game's prefab numbers, six
  link paths against points worked out by hand from the game's routing rule, Frame All below the wheel's floor, the
  opening view, a click on overlapping cards.
- **Images and visibility:** three image references against what the game's `Amplitude.Framework.Guid.ToString()`
  prints, the atlas rectangle's flip, the artwork's rectangle from the prefab, what each button writes for each
  Visibility value, the notes, and the side strip's texts taken from the window's state.
What it does not do: it uses stand-in types and standalone assets, not the game's types and the collection
(sub-asset) shape of the real data; it does not open the game's bundle; no pixel is read. The third review round ran
Save on copies of the real ENC assets with the game's types in a scratch project that is not in the repo (position,
prerequisites, visibility, the rule, a real script reload, Undo). Planted (2026-11-21): a mutation run of 66
defects during the second round found 22 the drill did not notice; 21 of them have a check now (not the artwork
cache being cleared on reload), and nine defects planted after those checks were written were each caught. Neither drill is in the push gate. In a game (2026-11-21, one session): the lock and the queue plan held for one listed technology on
a turn-180 save. Removing and dragging in the queue, the AI and multiplayer still need live game coverage
(Review-Backlog, "Tech Requires All").

**The tech screen's links between close cards (2026-12-12):** `TechLinkRulesTests` (21 cases) holds the pure rule
(`editor/TechLinkRules.cs`): the game's own three cases, returned as the game computes them; the elbow kept four
columns apart (the cards' widths overlap by 14), its limit of one elbow right of the first card's middle to the
unit, the vertical line, the mirrored shapes, overlapping cards, a curviness of 0, below 0 and wider than half a card.
One case sweeps 17 x 25 placements round a card at four curvinesses and requires every link the rule routes to be
level, upright or an elbow, from and to the edges the rule names, and never slanted unless the cards overlap.
The expected points are worked out by hand from the game's code for its card (310 x 116) and curviness (40).
Three cases hold `GameAlone`, what the game draws without the hook and the window's **Vanilla links** box shows:
centre to centre wherever the game gives up, and the plugin's own route everywhere else.
**The tech screen's card images** (`Tests/TechCardArtRulesTests.cs`, 103 cases): the rule
(`editor/TechCardArtRules.cs`) against the game's own anchoring written out in the test from the decompiled code
(`left = cardWidth * Percent - boxWidth - Offset`): the prefab's anchors give the box the rule has, an offset moves
it right and down and scales with the card, the anchors the hook writes make the game's formula give the window's
box (five offsets, the limit both ways), the limit, how much of the box is on screen when the game hides its
card (0 from -300 to 10 and for no other X, to the unit on both sides, never more than the box is wide), how far
inside the screen a box is that goes whole (from 211), and from which X the card's tooltips open beside the card
(-91). And the list as the plugin reads it
(`TechCardArtRules.ParseOffsets`): the file as the editor writes it, a broken file as no offsets plus a problem and never
as an empty list, entries that are not an offset left out and counted, a missing number as 0, a fraction cut off
(as the editor's reader takes it), a far number limited (also one far beyond a whole number, limited before it is
made one), not-a-number and infinity left out, 0 / 0 not kept, a name twice, names that differ in case. The mirror
(2026-12-21): read as the editor writes it, absent (a list from before it) as not mirrored, a mirror alone at 0 / 0
kept, a "mirror" that is not true or false not an entry, the limit keeps it, and the texture scale's X turned over
from what the game gave the image (1.15 stays 1.15). The scale (2026-12-28): the box about its centre at 50 to 150
percent, the size and anchors the hook writes put through the game's formula, the limits, absent as 100, a scale
alone kept, one that is not a number not an entry, and the strip, the range and the tooltip's X at other sizes. Two guards
pin what the docs and the deployed copies rely on: the file's name and its key, and the switch's section, key and
default in `Plugin.cs`.
`bash tools/tech_card_art_game_drill.sh` runs the hook against the **installed game's own code** (the push gate's
step *tech card image game drill*, last on the lane). **On Unity's 64-bit Mono only**, like the link drill and for
its reason; a SKIP without the game or without a Unity editor. A `TechnologyItem` with its two images is built
without constructors and given the prefab's numbers; the hook is entered through the game's `TechnologyItem.Bind`
(its body is replaced by a stand-in that writes the card's new technology name where the real body does: a hook
that ran before the body reads the old name and fails by name), writes through the game's own anchor setters, and
the place is then computed by the game's own layout step (`UITransform.RecomputeLocalPosAndSizeWithAnchoring`).
Most widgets have their sorting range set to Invalid, the state of a widget outside the UI hierarchy: the setter
then stores the anchor and returns, and the drill calls the layout step. In the game a card under the loaded tech
screen has a valid range (it is not tied to being visible); one block gives a box that, and there the game's setter
alone moves it. Eight runs, 89, 10, 10, 10, 11, 10, 10 and 9 checks (the script counts its runs and sums what
they ran):
- the control, unhooked: a card built with its box and backdrop at a place that is not theirs; the prefab's
  numbers through the game's layout put the box 200 right and 60 above, the backdrop centred; an anchor written by
  hand moves the box the way the rule says;
- with `Hk_TechCardArt` applied as `Plugin.cs` applies it and a list file as the editor writes it: three
  technologies read, an entry without a name left out and said; -40 / 12, 30 / 0 and a file's 4000 / -4000
  (limited to 400) each land where `TechCardArtRules.Box` draws them, the backdrop never moves, a technology
  without an offset is not touched and not remembered;
- **which image is the box**: a card with two more images, one hung on the right, the bottom AND the left edge and
  one on the right edge only, still has its one box found; a backdrop that has no transform yet does not stop the
  box from being moved;
- **pooled cards**: one card given B, then a technology without an offset (back to the bit, forgotten), then D and
  A; 200 more binds through the four end at A's place to the bit; a card whose own anchors are not the prefab's is
  moved from ITS place and put back to it;
- **a box in the hierarchy** (a valid sorting range): the game's setter alone puts it at A's, B's and D's place and
  back, with no layout call by the drill and nothing logged; the control beside it, a box with an Invalid range,
  is not moved by the setter;
- **the card's tooltips**: the field the game reads them from (`rightTooltipAnchor`) stays the box for -40, 30 and
  -90, becomes the card's own transform at -91 and -300, and is the box again when the card gets -40 or no offset;
  a card that opens its tooltips elsewhere has that left alone; the left-hand anchor is never touched;
- an image without its transform is asked of Unity (a seam here) and moved; one with none at all leaves that card
  alone with one warning and does NOT switch the feature off; a failure planted in the game's setter leaves the
  card as it was, is logged once by its cause (the cause itself, not the reflection call's wrapper), leaves the
  tooltip anchor alone, and the next bind moves it;
- `[Technologies] TechCardImageOffsets = false` puts a moved image, and a tooltip anchor, back at its next bind and
  touches no other;
- **the mirror**, through the game's own `UIAbstractImage.TextureScale` on its `UIImage`: B mirrored in the list
  file turns both images' X over and leaves A's alone; a mirror alone (0, 0) leaves the box and its anchors
  untouched and the tooltips at the box; a pooled card given a technology without one gets the game's (1, 1) back
  and is forgotten; 201 binds through three technologies end mirrored once; an image the game zooms (1.15, 0.9)
  goes to -1.15, 0.9 and back to the bit; a failure planted on the SECOND image's setter leaves both as they were,
  is logged once by its cause, and the next bind mirrors; a failure planted AFTER the setter wrote, on the backdrop,
  while a mirrored card is given a technology that is not mirrored leaves both images mirrored and REMEMBERED, and
  the next binds give the game's scale back and mirror again (the review of PR #401 found an image forgotten before
  the roll-back put it back mirrored, wrong way round for good); a mirrored technology on a card whose anchor setter
  fails, or on a card of another shape, is not mirrored either; the switch off gives the game's scale back;
- **the scale**, through the game's own `UITransform.WidthHeight` setter: 150, 50 and 73 percent land where
  `TechCardArtRules.Box` draws them with the backdrop and the texture scale untouched; a pooled card goes from one
  size to another and back to the game's to the bit (201 binds, nothing drifts); a box in the hierarchy is laid out
  by the setters alone, also where the offset cancels the growth and both anchors keep their value; the tooltips
  follow the scaled box's edge, including when its starting width differs from the prefab's. A failure after the
  size was written, or in the last anchor setter, puts size and anchors back together. Offset-only binds preserve
  a size set by the game. Scaling starts from that size and restores it when scaling ends or the switch is turned off;
- binding 215 cards, 162 of them listed, is timed and held under 50 ms (measured about 2 ms);
- the other seven runs, each a process of its own: no list file (nothing logged), a list file cut off (named as
  not used, with the reason), and the switch off from the start with a list file in place (the file is not read, no
  count line; switched on, the next bind reads it), each with 2,000 calls of the game's own `Bind`, hooked, that
  must allocate nothing; a list file another program holds at the first bind (one error that names the cause and
  that the file is read once per launch; the game's `Bind` does not see it); a card with two images hung on its
  right and bottom edges, a card with none, and a card class of another shape: one warning each, and every image
  stays the game's.
What it cannot show: the image and the tooltip on the game's screen, and whether a style animation of the game
writes the same anchors. The Tech Tree window's side of it runs in `tools/tech_requires_all_unity_drill.sh` (hidden
Unity, NOT in the gate, so a push holds the editor side by the compile check alone): 98 checks. The Offset row
driven as a person drives it (a digit typed into each field, the 0 button pressed at its drawn place, the row
greyed out and the list's three ways out stacked inside the strip when the list is broken), the note under it,
Shift + drag at two zooms and on a detached image, the image's pixels (also for a card out of view whose moved image is in view), Save with
the deployed file read back by the plugin's parser, every exit of Save for an offset (saved, Y alone changed, the
list unreadable, refused between Save's read and its write, the technology not in the tree, the list's file deleted
while Unity still knows it), a list another program holds (read again on focus, and by Save), a list changed
outside under a staged offset (the first Save preserves it), a concurrent source write, shared parsing of
fractions and oversized integers, the
list's own rules called directly, and a reload without a list timed under 200 ms (measured 23). The Mirror box
(2026-12-21) clicked at its drawn place: ticked, the image drawn with its texture read right to left and, in pixels,
a picture red on the left and blue on the right drawn blue on the left and red on the right in the same box;
unticked, back and nothing staged; a staged mirror through a script reload; saved beside the offset and read back
by the plugin's parser as mirrored; the 0 button leaves it; a mirror alone kept at 0, 0; an offset typed keeps it;
the mirror ALONE changed in the list outside under a staged offset: said, kept by the first Save, the staged entry
applied by the second. The Scale row (2026-12-28): the slider pressed at its left end, 150 and 900 typed into its
number field, the 100 button, the image's reach at 50, 100 and 150 percent read from the drawn pixels, the note under
the rows, an offset or mirror set afterwards keeps it, a script reload, Save, the scale alone changed outside, and a
scale alone kept at 0, 0.
`bash tools/tech_link_game_drill.sh` runs the hook against the **installed game's own code** (the push gate's step
*tech link game drill*, near the end of the lane, before the card image drill): `TechnologyScreen_Links.Link.RebuildCurve` on links and cards built
without their constructors. **On Unity's 64-bit Mono only**, entered through `tools/deploy-drill/MonoHost.cs`: the
game's method names an engine call (`gameObject`, for its log line), and .NET Framework refuses to compile such a
method, hooked or not. Without the game or without a Unity editor the step is a SKIP. Three runs, 32, 9 and 24 checks:
- the control, unhooked: the game's elbow and its level line piece for piece, and for two cards four and two columns
  apart the game's branch "Right-to-left links are not handled" with its one slanted line from centre to centre;
- with `Hk_TechLinkRoute` applied as `Plugin.cs` applies it: the links the game routes itself come out as in the
  control and the hook says nothing; the close cards get the elbow (higher and lower), the vertical line, the
  mirrored elbow and the level line to the left, without the game's branch running; overlapping cards go through
  the game's branch; one link moved 400, 296, 148, 400 gets the game's elbow, ours, the vertical line and the
  game's again (the path is rebuilt, never added to); each piece's place along the path, which the game's `End()`
  sets and the link's gradient follows, is checked with the points;
- **the game's own caller**: `SetCurviness(40)` on a link bound with the default 4 rebuilds from inside the game's
  code and comes out through the hook;
- a failure hands the link back to the game: a card whose rectangle cannot be read, and a failure planted AFTER the
  elbow's pieces were written (in the path's `End()`), both end as the game's one line, each cause logged once
  (the cause inside the reflection call's wrapper, so a second, different failure is not lost);
- `[Technologies] TechLinkElbows = false` gives the game's line from the game's code, `true` the elbow again;
- the second run, a process of its own, hands the hook a link class it does not know before any link was routed: one
  warning that names the missing member, and after it every link is the game's.
- the third run drives the game's actual `RefreshViewport`, with UITransform's managed position/size fields set
  directly, before and after applying `Hk_TechLinkViewport`. The original method hides a mirrored elbow crossing
  x=100..200; the hook keeps it visible. The horizontal leg, vertical leg, incoming edge and mirrored level line
  stay visible as well. Off-screen routes remain hidden, the game's own routes retain their visibility across five
  viewports and repeated scrolling updates visibility. A changed method with zero or two visibility assignments
  is refused before emitting any IL. The switch is judged by what is drawn: turned off with no rebuild, the
  mirrored elbow is still drawn and still kept visible; rebuilt with the switch off it is the game's line with the
  game's visibility and nothing remembered; on again, the same in reverse. The game refreshes the viewport
  every frame while the screen moves, so the hook answers from the extent the last REBUILD wrote and the run holds
  it to that: a refresh reads no card's rectangle (a planted failing one is not touched); a link rebuilt as one the
  game routes itself, and a link whose rebuild failed, get the game's visibility back and not their old route's;
  the game's own `Link.Unbind` (with `Hk_TechLinkUnbind` applied) clears the path and the link is forgotten with
  it; a session re-arm (`SessionState.Reset`) leaves what is remembered alone; and 2,000 refreshes over 334 hidden
  links allocate nothing, for links the game routes itself, for links routed here, and with three of those in view.
  The collector's counter moves in 4 KB blocks, so that is "under 2 bytes a refresh": a planted object per link
  kept visible (three per refresh) fails it with 28,672 bytes, where the first form of the check, batches of 25,
  passed it. The first form of the hook planned every hidden link again at each refresh: 0.62 ms and 54 KB per
  refresh on that tree, against 0.004 ms and nothing for the game alone (0.008 ms now); on it five of these
  checks fail. 35 checks.
What is not the game's code there: a card's rectangle (a table; the game reads the live widget) and the engine reads
of the game's log line. Twelve planted faults on 2026-12-12 each failed a named check (see the step's comment in
`tools/check.sh`). The Tech Tree window's side is in `tools/tech_requires_all_unity_drill.sh` (eleven placements through
`TechTreeWindow.LinkPath`, six of them close cards, and two more through the path the window's **Vanilla links**
box asks for; the box itself, its default and that the canvas passes it on were looked at in pictures, not
checked; a Unity boot, not in the gate). **Not verified in the game:** no pixel is drawn in either
drill; that the line shows on the tech screen with its colour and fade is judged in the game. Viewport visibility
is checked against the game's method without rendering.

**Yield icons, small amounts as icons (2026-12-10):** `YieldClusterRulesTests` (79 cases) holds the pure rules:
the recode of a packed tile (expectations written from the game's own packing, not from the rule), the cell layout
of the cluster sheet, where the icons sit (the rim included), the pixel work (the rim's shape against a plain
reference), which file is which yield's picture, the `clusters` object of the file, and **Defaults** (the seven
sliders back at the guide's figures, each one alone seen as moved, the two boxes left, nothing to put back for a
change smaller than the file holds).
`bash tools/yield_cluster_drill.sh` runs the game side against the **installed game's own assemblies** (the push
gate's step *yield cluster game drill*, after the TechRequireAll drill on the same lane). It runs **twice, on .NET
Framework and on Unity's 64-bit Mono**, the game's runtime, entered through `tools/deploy-drill/MonoHost.cs`; each
run must report 61 checks. Without the game it SKIPs; with the game and no Unity editor the first run judges and
the step is still a SKIP, because the Mono run is the claim. The checks:
- tiles packed by the game's `EncodeTileValue` go through the game's `SetTileEncodedContent` with
  `Hk_YieldClusterRecode` applied as `Plugin.cs` applies it, and what reaches the buffer is read back the way the
  kernel reads it. Controls: without the hook, and with the hook while the feature is off, the buffer gets the
  game's own array; the game's array is never written; another renderer object and a replaced type table pass
  untouched; a failure inside the hook lets the game's own call go on;
- **the game's own caller**: `PresentationFimsController.CopyToEncodedFims`, built without its constructor, calls
  that 13-byte method directly, as the game does, and the buffer gets the recoded tiles. The first form of the
  drill reached the hook through reflection only, which a JIT that inlines the method into its caller would not
  show (the review of #357). A Unity object built without its native half is "null" to Unity's own `==`, and the
  game's method returns at its first line then: the drill gives it a non-zero native pointer, which nothing reads;
- HAF's table of cells is consumed by the game's own `FxComponentTextureAtlasManager.AddMapping` and
  `GetAssetIndex`, and every cell comes back at a place of its own holding its rectangle, compared with the
  layout written out in the drill;
- the shapes the game side relies on (the buffer's constructor, a row's 44 bytes, the controller's type constants
  against the rule's table of names, the packing constants);
- session guards: losing the renderer or atlas manager stops recoding and uploads the original tiles; a failure
  stays latched for the same renderer, clears before a new renderer's icon-loading attempt, and clears when a
  destroyed renderer is left behind at the menu. These use real game fields and the upload stub, with icon loading
  skipped before any native graphics call. The wait for uncached stock glyphs after removing custom PNGs also
  restores original tiles so the native layer can request its full sheet. Five checks failed before the review fixes;
- what painting the sheet costs: 22 ms at the defaults, 87 ms at the sliders' ends, 144 ms at the file's ends, on
  Mono, 2026-12-10; with the seven large icons of HAF's shader, which are painted only while its box is ticked,
  61 ms at the defaults. (As first pushed in #360 the large icons were painted for everyone: 78 ms.)
- for HAF's shader: with the hook's "numbers" state set, 865 small amounts become cluster types carrying the mark
  900 and 871 larger ones their yield's large icon with the amount kept; amounts of 900 and 923 stay the game's.
- the shader downgrade guard refuses a missing controller array or upload buffer, retaining the previous
  upload's shader state. Once uploading is possible, large amounts return to the game's types before the guard
  permits repainting or swapping; with recoding stopped it uploads the original tiles instead.
The kernel's size rule was misread until the review of #360: the disassembly's `exp` is a power of two, so the
rule is 1.6 * (1 - 2^(-1.038741 * amount)), 0.82 for an amount of 1 and not 1.03. A cluster slot's amount (9 then,
900 now) gave the kernel's largest size either way; the test that said so held the wrong formula and passed.

The GPU upload, `ReadWriteBuffer1D.SetData`, is replaced by a stub that keeps
what it is handed. One recode call on 13,200 tiles costs 0.27 ms on Mono with that stub. Six faults planted on
2026-12-10 each failed the drill; four of them (a cell of 0 x 0 pictures, the game's array written, another
renderer's tiles recoded, a replaced type table not noticed) failed no unit test. **Still needs the running game:**
the copy of the layer, its registration with the renderer, the swap of the type table, the materials, and the
transitions between those resources. The drill sets the hook's ready state by reflection and exercises Step's
session guards; it does not prove that Step creates working graphics resources.

**Yield icons, HAF's own shader (2026-12-10):** `YieldShaderRulesTests` (30 cases) holds the pure rules of level 3:
the recode when HAF's shader draws (a cluster's mark, a larger amount to its yield's large icon, the amounts that
stay the game's), the seven large icons and the ten digits on the sheet (each digit's shape, its box, its pixels
where the shader is told they are), where the number is written, the four settings, and that the DLL carries the
bundle the stamp names.
`bash tools/yield_shader_build.sh` is the shader's own drill: **a Unity 2021.3 editor with graphics, no game
started**, about half a minute, 45 rows (seven of them the icons turned with the map: see **The yield icons turned with the map** near the top of this page). Not in the push gate. It copies the shader source, the plugin's DLL and a
small fill kernel into a temporary project, and:
- builds the source into its bundle (the source must compile without a warning);
- gets the shader **through the plugin's own loader, from the bundle inside the plugin's DLL** (`YieldIconShader.Ready`);
- runs the plugin's sheet repainting with real Unity textures: shader toggles bypass the delay so a newly
  enabled shader has its large-icon cells immediately; size sliders still use the delay;
- draws the **game's own shader**, read from the installed game's `instancingandfx.assetbundle`, and HAF's exact
  variant (its additions compiled out) from the same made-up particles, written in the layout the game's kernels
  write (a particle texture of words, the index buffer, the table of cells, the encoding camera), and compares
  every pixel: three camera views and a narrower icon window, and a second set of particles a yield never is
  (depth steps 1 to 3, the district preview's wider quad, also at an amount of 0, directions of their own and
  under the map, a width that is not the height). A row passes only when not one of 196,608 pixels differs by one
  step. Without the game these rows are a SKIP, and `--write` refuses;
- has the plugin's own `YieldIconShader.Swap` put HAF's shader on that material of the game's and take it off: the
  game's shader must then draw what it drew before, with its `ICON` keyword enabled;
- holds HAF's own variant to its exact one: inside every shape the same pixel, no pixel left out, the soft edges
  brighter;
- stands one particle up: round on the screen at 1, seen from the side at 0, between the two at 0.5, in the same
  place, its top at the top; the same with the camera matrix's rows the other way up, from the far side of the
  map, and with a projection off its centre (as wide and as tall as with a centred one);
- writes amounts of one, two and three digits, and none on a cluster cell;
- paints the plugin's real sheet with the plugin's rules, draws ten amounts (ten different pictures, an 8 with more
  white than a 1, and that 8 as wide for its height as the plugin drew it), 18 and 81 lying and standing (the thin
  1 on the left, then on the right: the order of the digits, and no mirror) and three tiles' worth of yields.
`--images <folder>` saves what was drawn, `--icons <folder>` draws the look pictures with seven PNGs, `--try` draws
with a new build and writes nothing. `--write` puts a passing build into `Patches/Resources` and writes
`tools/yield-shader-stamp.txt` with the digest of the source **as it was copied into the build** (it refuses when
the files changed meanwhile), then runs the plain form: the plugin is built again and its own loader gives the
shader from the bundle now inside the DLL. In `--write` and `--try` the first pass draws with the bundle file and
hands the shader to the plugin by reflection; only the plain form runs the loader. The push's steps *yield
shader stamp* and *yield shader stamp drill* (`tools/check-yield-shader-stamp.sh`; the first is a CI step too)
compare the source and the bundle with that stamp, and plant a changed source, a changed bundle, an empty and a
missing stamp on a copy. A build from the same source is not byte for
byte the same bundle twice, so the stamp holds the source's digest and the bundle's, not a rebuild.
The comparison with the game's shader earned its place on its first run: the port unpacked a particle's direction
with two terms swapped, the two compiled programs had the same instruction counts, and every flat icon lay on its
edge. A second defect was found by reading the diff, not by a row: the shader squeezed each digit's whole picture
into the narrower step between two digits, two thirds of its width, and every row passed, because none measured a
digit's shape. One does now. Twenty-three faults planted on 2026-12-10 were each caught by a named test or row. Fourteen before
the review: five in the rules by the unit tests (a cluster without its mark, a larger amount at the next yield's
icon, an amount at the mark recoded, the digits' boxes in the wrong row, a sheet without digits), the first three
and a hook that ignores the shader by the game drill as well, and eight only the shader drill can see (both
defects above again, the camera's up left unsigned, standing along the world's up, a number on a cluster cell,
every digit read from the first one's place, the game's shader not put back, the exact variant averaging like
HAF's own). Nine after it, for what the review of #360 said nothing held: the units and the hundreds changing
places, a number written from right to left, a mirrored standing icon, the forward part left in the camera's
right, three ways for the exact variant to differ from the game's on particles a yield never is (the depth step,
the district's wider quad, width and height from each other's word), and in the rules the large icons painted
without the shader and a sheet key that ignores the shader box. A first run of the first fourteen reported all
of them caught while no check had run (the runner had started another `bash`, without `dotnet` or the game): a
plant counts as caught only when the output names the failing test or row. Not held by a row: that the rims of
two neighbouring digits join without a cut (looked at in a picture of "44"), and the order of things in
`YieldIconClusters.Step` (the shader on the material before a tile is recoded for it, off only after those tiles
are gone), which only the game runs.
**In the game (2026-12-10, one session on one map, read from the user's screenshots and the BepInEx log):** the
restyle's sheet with seven pictures from the folder, the second layer (layer 842, the table grown from 14 to 56
rows), 267 yields as clusters with **Up to** moved 5 to 2 and back, the shader loaded from the DLL (21,119 bytes, one
pass), 382 yields on HAF's layer with it, icons standing and larger amounts as one icon with a number, the box
ticked and unticked five times with the sheet painted at once each time (74 to 82 ms with the large icons, 15 to
48 ms without), no error. So the game's renderer does hand HAF's shader what it hands its own.
**Still not looked at in the game:** an end of turn and a placed district, the settings after a relaunch, the
shader across the game's reloads, the placement preview with the shader on, **Stand up** at 0 against the game's
own placement, and the rows of **Disc and number** one by one.

**Yield icons, the editor's window (2026-12-11):** `Tools > HAF > Yield Icons` edits the game's own file with the
game's own rules: `YieldIconRules.cs`, `YieldClusterRules.cs` and `YieldIconFile.cs` live in `editor/` and are
compiled into the plugin (linked) and into the editor package, so there is no second parser to hold to the first.
What holds that: three cases of `YieldIconEditorRulesTests` fail when a rule file is copied back to `Patches/`,
loses its `.meta` or its link in the plugin's project; the push's *editor scripts compile (Roslyn)* step compiles
the three files the editor's way (C# 9, Unity's references) and `dotnet build` the plugin's way.
`YieldIconEditorRulesTests` (81 cases) holds the window's pure half: which file is a yield's picture (the
game's own matching, the game's exported icon for a yield without one), the icon folder rule the game and the
editor now share (including a picked drive root, which must stay absolute), the preview's cells cut from
`PaintSheet`'s sheet pixel for pixel, the number laid over the
single icon (its place worked out in the test from `NumberPlace`, the shader's own inputs, for one, two and three
digits at three sizes; the order of the digits), the file's version (bytes, not dates; unreadable is neither
absent nor any readable file; the version of a text is the version of the file Save leaves for it, also for text
that is not ASCII), "% of vanilla" (the game's picture as 0.608 of its quad, worked out in the test from the
game's icon size and cell and held against the guide's 0.97 of 1.6; the quad's size for an amount against the icon
program's own constant; a cluster icon as a span against the game's icon for the same amount, including whole-pixel
rounding measured on a painted square; the single icon as one figure of the icon as painted; blank where the game has no value), the mouse-over help (61 texts; each
slider's range and start as the guide gives them; four rows' game values written out and all twelve built from
the table; the window's source uses every text and draws no control with a bare label), and that every preview
square fits a narrow row. `YieldIconStyleFileTests` holds the game's
side of the two writers: a file saved elsewhere since the game's dialog read it is kept as `.bak` by the game's
Save, and the game's own Save is not "elsewhere" at the next one.
**The Nation Flags window (2026-12-16).** `Tests/NationFlagRulesTests.cs` holds the rules and the folder store on real
temp folders: the 87 built-in nation ids (pinned by a digest of the table as it was read from the game's assets), an
id that is safe as a file name, the id in words, the stored size, the search, a write that replaces a flag and one
that fails and leaves the old flag with nothing beside it, what lies in the folder and is no flag (a file of no bytes
among them), a file name in other letter case, and the copy to the game that writes what differs, removes nation
flags the pack dropped and leaves the rest. `bash tools/nation_flags_unity_drill.sh` drives the real window in a
temporary Unity project (hidden, with graphics, 62 checks, outside the push gate): the pack's and the game's flags
folders are temp folders through the window's seams. It chooses a PNG (stored as the file it is), a 2,400-pixel JPG
(stored as a 1,024 x 683 PNG with its stripes' colours and order kept), a 2,000-pixel PNG with a see-through half
(stored at 1,024 x 512 with the half still see-through), a small JPG (stored as a PNG of its own size) and a lossy
WebP with a see-through end, under its own name and under a PNG's (canton at the top left, the end still clear); replaces a
flag and sees the new picture; is refused a text file, a missing file and a name that is no nation's; searches by the
game's title; removes with and without a yes; brings the game's copy in step; stores with the game not found; meets
files put in the folder by hand (no bytes, misspelt, other letter case); and draws at its smallest size.
**A recompile:** the drill cannot reload scripts, so it holds the rule that makes a reload safe instead - every field of
the window is one of the six view fields or `[NonSerialized]` (a script reload restores private fields too; the first
version came back with its nation list and no flags) - and that the six are what Unity's serializer carries.
`--picture <png>` saves the window as the editor drew it. Not covered: the real project's nation definitions and
translations (the drill gives the window its nations and titles), a real script reload, and a click or a drag by hand.

`bash tools/yield_icons_editor_unity_drill.sh` drives the **real window in a temporary Unity 2021.3 project**
(hidden, with graphics, about half a minute, 57 checks, not in the push gate): the window's own methods are
called and its `OnGUI` is drawn between the steps. The game's config folder is a temp folder through the window's
seam. Every file the window saves is read back by the **plugin's build** of the rules, loaded from the plugin DLL
beside it, and must give the settings the window held. Also: nothing is written by opening; the preview is painted
with and without pictures (red pixels of a red picture, more of them for three icons than one, white digits on the
single icon and none on a cluster); **Choose** does not replace a picture without a yes; a file saved by another
writer is read again when nothing is unsaved, and otherwise Save asks, writes nothing without a yes, and keeps
the other file as `.bak`; a file with an unknown entry, that is no JSON or that cannot be read at all is kept as
`.bak` at the first Save, and the Save after it leaves that backup alone; a window Unity builds anew (its
`OnDisable` and `OnEnable`, as a script compile calls them) still holds its unsaved changes, and asks at Save when
the file changed meanwhile; changing the config folder also asks before Save, even with identical file bytes and
across a window rebuild, and keeps the new target's original as `.bak`; a missing config folder is not made by
Save, by a picture or by drawing the window (the
**Show** button's own click is not driven). Seven hover checks invoke the production drawing methods in a small
probe window, set the repaint event's mouse position over the cluster slider track and number field, a look slider,
a colour swatch, both position sliders and the preview amount field, and read Unity's `GUI.tooltip` there.
`--picture <png>` also saves the window as the editor drew it, to look at; no
check reads it. What it does not do: no button is clicked (the dialogs behind **Choose…** and **Browse…** are not
opened), the colour fields and sliders are drawn and not moved (the preview's wait while a slider is held never
runs), and it does not start the game. Planted (2026-12-11): twenty-nine faults, each caught by a named test or row;
a version not followed after the window's own Save had no row until the plants were listed, and neither had a
backup replaced by the second Save after a file with a wrong entry.

**Flag and Banner tint.** `bash tools/flag_tint_unity_drill.sh` runs the bake step (`EmpireFlagBake.Apply`) in a hidden
temporary Unity editor. It checks hand-built skinned meshes and atlases through the mask's asset save and reload, with a
face of absurd UVs that must not hang the bake. The manual drill restores recent projects when its launch accounts for the
change. `Tests/ParseModelsTests.cs` covers `tintMask` on the object parser and verifies that fallback recovery preserves position
and bake dates. The checks use synthetic assets and registry fixtures. Since 2026-12-15 three of the checks hold the Banner
role: a `Banner` bone is found and masked with the box clear, a converted rig's `b013_Banner` with the box ticked, and a
`Flag` bone with the box clear leaves the atlas alone. Two shared-UV fixtures check whether the warning suggests
enabling Flag tint. The drill also runs the static Factory bake with SDK stand-ins and the shipped converter. It bakes a
Banner GLB, bakes a plain source for the same resource, and re-bakes with the Model file empty. It checks that a failed
conversion preserves edited albedos, a locked source fails even with a reusable cache, and a refused registry save leaves
the extraction selection in place. Unit tests cover the material stamps, the stored selection, and the Banner joint probe.
Since 2026-12-27 the drill holds that a banner is PLAIN: on the animated step a banner's texels and its two-texel
gutter are white where a flag's are the pale grey, a flag and a banner side by side under the box each keep their own
look, and overlapping gutters take the colour of the closest cloth. Texels the two faces share are white. On the
static step a banner's cell holding a two-colour picture is white throughout beside a pale flag cell. The static
Factory bake of the Banner GLB saves an atlas that is white where the banner samples. With
`HAF_FLAG_DRILL_GLB` and `HAF_FLAG_DRILL_EXTRACT` set, every banner cell of the real
extraction is counted texel by texel before and after (the texels a cell covers whole; an edge texel of a cell off
the texel grid is not looked at). `Tests/EmpireFlagMaskTests.cs` covers `PlainSet`, its gutter round the atlas edge,
and `TintBase`. `Tests/StaticBakeStepsTests.cs` covers the static bake's two rasters. Not reached by any check:
the argument guards of `ApplyCells` and a face with corners on
both the Banner and the Flag bone (pale, not plain; the Lab makes one part per bone).

The same drill checks baked preview cutouts. A static unit baked with the Model Factory configuration saves its atlas
and full-size picture materials in Standard cutout mode at 0.5 with depth writing. The shared static bake defaults to
opaque preview materials even when the picture keeps its source alpha. Re-baking with **Solid atlas (ignore texture
alpha)** removes alpha from the full-size picture. The animated material is created through `GeneratePreviewPrefab`,
the preview step of the animated bake. The drill renders it and the Model Factory's tinted flag preview against
texels with alpha 127 and 128, then compares them to the opaque rendering. The first texel shows the camera background
and the second remains visible. The 0.5 cutoff is based on disassembly of the game's lit unit shader.

**A nation's flag on the Flag part (2026-12-16).** Three test files and two drill sections; the flag in the game itself
is not among them. `Tests/NationFlagCutTests.cs` holds the bake's kernel (`editor/NationFlagCut.cs`): a face is the
flag's when all three corners lie in a flag material's atlas cell, each material shows the whole picture on its own
(the frigate's pennant, mapped on a thin band, got the white stripe of the tricolour while both parts were stretched
together), a mapping inside one tile is carried without the bake's fold, and a part with no mapping is projected.
`bash tools/flag_tint_unity_drill.sh` bakes five flag models through the Factory's static path in the temporary Unity
project (flat colour, textured edge to edge, textured on a part of its picture, no mapping, a mapping across a tile
edge), each four times: the owner's-colour box alone, both flag boxes, this box alone, every box clear. Against the
bake with the owner's-colour box (which marks the Flag part the same way, so the atlas is the same one) body and
flag piece together must be its mesh face for face and coordinate for coordinate (for the flag mapped edge to edge:
face for face, its texture coordinates on purpose not folded onto one side), the atlas and the mask unchanged.
Against the bake with every box clear - another atlas, the flag not marked - the faces must stand in the same
places. Also: the picture copy 0..1 with the picture's top on the cloth's upper edge; the model's prefab without the
copy and the skeleton baked from the second prefab with it; nothing of it left after the box is cleared; and a
sixth model that is nothing but its flag, whose cut the bake refuses, baked whole to the coordinate (planted: without
the step that pins a flat cell back, that row fails by name). No fixture has two flag materials, a banner beside the
flag, or the cut together with double-sided, the winding fix, faceted normals or the multi-mesh split; the kernel's
tests hold two materials, and the real frigate below has two and a split of five.
With `HAF_FLAG_DRILL_NATION_GLB=<file.glb>` (and `HAF_FLAG_DRILL_NATION_PICTURE`, `HAF_FLAG_DRILL_NATION_OUT`) the
same bake runs on a real Vehicle Lab file and draws the unit with the picture copy in place of its flag, from both
sides: the picture to look at before a game run. On the run time side `Tests/NationFlagDescriptorsTests.cs` holds the
arithmetic for owner colours, variant allocation and descriptor snapshots. `Tests/NationFlagRuntimeTests.cs`
checks that variants preserve the game's temporary pawn entries and that a missing owner snapshot or full renderer
falls back to the baked flag. It drives the plugin's own code
(`UniversalInject.NationFlags.cs`) from the pawn hook's call to the descriptor the pawn ends up with, on stand-ins
that carry the member names the plugin reflects on: a pawn manager with its two tables, an add-on with its fragment
entries, a pawn entry with its colours. What does not run there, behind two seams: the engine's clock, and the step
that clones an output layer and reads a picture file; the read of the game's empires is replaced by the function it
hands its result to. The four calls that connect the code to the game (the repoint, the pawn hook, the texture tick,
the re-arm) are held as text, since deleting any of them left every other test green. `tools/check-bindings.sh` resolves every game member the feature names against the installed
game. **Not checked by anything here:** that the game draws the variant (a pawn's descriptor id honoured per pawn was
seen in the game in July, with an existing descriptor; a variant this code wrote has not been seen).

**Flags on a static bake (2026-12-15).** `Tests/EmpireFlagGlbTests.cs` holds the marking of the Lab's Flag part in a `.glb`
(`EmpireFlagGlb.Mark`): the flag's pieces on copies of their materials, the binary chunk byte for byte, the rest of the JSON
equal with every float to the bit, a piece judged by the faces it draws, and the two shapes set aside by name (a piece only
partly on the Flag bone, a mesh two nodes use). `Tests/EmpireFlagMaskTests.cs` holds the cell rule (`CellCoverage`): whole
texels for the flag, a flat 8 x 8 swatch cell tinted whole and its neighbours not at all, in both alignments; and the
animated path's flat-colour flag (faces with no area mark the texels a filtered sample reads, so the mask at the cell's
centre is full). The Unity
drill above runs the static step too (`EmpireFlagBake.ApplyCells`, 11 checks on cells from Unity's own packer, three of them the plain banner cell of 2026-12-27, the mask read as
the game's sampler reads it), and with `HAF_FLAG_DRILL_GLB=<file.glb>` it marks a real Vehicle Lab file on Unity's Mono;
`HAF_FLAG_DRILL_GLB_SHA256` holds the hash the marked file must have. Set `HAF_FLAG_DRILL_EXTRACT=<folder>` to the converter
extraction of that marked file (the `.mtl` and its albedos) to run the baker's packer call at 4096, 2048 and 1024 and
reads the mask at every cell's centre - the SailFrigate's 61 albedos shrink the flag's 8 x 8 swatches to 4 x 4, on the texel
grid, with a full mask. Run once on the SailFrigate's file: 4,202 flag faces in
2 pieces, the marked file identical on the .NET Framework and on Unity's Mono, and the converter's output for the original
and the marked file equal line for line in geometry, with the flag's faces under the two marked materials. A separate
Model Factory run in Unity 2021.3.1f1 baked the SailFrigate with the Amplitude SDK at atlas size 1024 and checked the mask
against the baked triangle UVs. All 4,202 flag faces sampled full tint and the other faces sampled zero. An untinted rebake
removed the mask asset and a later tinted bake reused the marked extraction with the Model file field empty. With texture
reuse enabled, the animated bake kept its own material table and preserved the static flag extraction. Stripping the
`Mesh_Sail` part and baking static again still tinted all 4,202 flag faces. In-game verification is pending.

**The preview's stand-in colour (2026-12-15).** The same drill runs the Model Factory's preview code on a saved prefab
and a posed fixture in Unity. It checks grey hull and pink flag pixels in the first frame, live material edits, alpha
cutoff, and the lifetime of the temporary material. It also checks that a mismatched or unregistered atlas or mask
leaves the preview untinted. The temporary project supplies a stand-in for the SDK's asset GUID lookup.

**F8 Units table (PR #297 review, 2026-11-19):** `UnitTableTests` covers adjustment-only retextures (desaturate,
brightness and each tint channel) using the same rule as injection, including pending/in-use status and a baked-model
control. Five cases failed on the original PR. Two window-result cases hold the returned title-bar position together
with a resize callback's requested dimensions. `bash tools/unit_table_unity_drill.sh` renders the plugin's actual
Units frame in a hidden, graphics-enabled temporary Unity editor, without BepInEx startup or a game. Twelve checks
hold rendered and retained sizes at 600x350, 500x250, 420x160 and 1000x600; the summary wraps to avoid imposing its
own minimum width. The original summary widened a requested 600-pixel frame to 825 pixels in the probe. This tests
layout and the size/position rule; mouse routing and dragging in the game's host are not exercised by this runner.

## The fast gates — two lanes, `check.sh` and CI

The fast guards used to be separate scripts you had to remember to run. They're now one in-repo command
(`tools/check.sh`), wired as a **pre-push hook** — and, since 2026-08-23, the guards that need nothing but source also run
in **GitHub Actions**. Both lanes matter, and for different reasons:

- **The hook** runs the push mode, including the guards that need a Unity install or the game. Blender parity runs
  separately through Bake Tests or the parity command below.
- **CI** runs the source-only subset. A hook is **per-clone config** (`git config core.hooksPath …`) that a
  contributor may never have set, and `git push --no-verify` — or a GitHub web edit, which runs no hook whatsoever —
  walks straight past it. CI is the lane that survives all three.

**A step has three verdicts, and SKIP is not PASS (2026-10-11).** A step exits 0 when its claim held, **3** when a
prerequisite was absent and its claim was therefore *not tested* (its own `SKIP —` line says what did run: the C# side
of a parity drill, the fixtures without the registry population), anything else when it failed. The gate prints a
skipped step as `[SKIP]`, records `SKIP` in `PROGRESS.md`, lists every skipped step under the summary, and **fails the
push**: on this machine every push prerequisite exists, so a SKIP means a required check lost its inputs. Blender is
required only in parity mode. `HAF_ALLOW_SKIP=1 git push` accepts a partial gate
on purpose and says so in the summary (`CHECK: PASS WITH n SKIP`); a `[FAIL]` beside a skip still fails. Until 2026-10-11
eight of the 26 steps printed `PASS … Blender not found, so NO parity comparison` and exited 0 — the general review's
verification pass counted them — so the gate reported 26/26 while eight claims were untested. `Tests/test_parallel_gate.py`
drives the real gate functions through a skipped worker, a skipped serial step, a skip beside a failure, a skip with lost
completion metadata (still a FAIL) and `HAF_ALLOW_SKIP`.

**The parity drills are not in the push (2026-10-30; user: "for pushes to github it should no longer use any
blender!!! ... it should only be part of the bake test to verify if it still behaves correctly").** Nine gate steps hold
a C# port to Blender's own output - the GLB reader and writer, the Workshop's compaction, the vehicle probe, the mesh
layout, the prep, the deploy conversion, rig_anim and vehicle_rig - and every one of them ran Blender on every push
until 2026-10-28, then replayed a RECORD of Blender that went stale with every script change and asked for Blender
again to refresh it. The push now runs none of them. `tools/check.sh` has three modes (`HAF_GATE`): **push** (the
default, the pre-push hook: the build, the unit tests, the source guards, the Unity-backed drills - no Blender, no record
of Blender, a few minutes), **parity** (ONLY the nine drills, with Blender: `bash tools/blender_parity.sh`, and the Bake
Tests row *Do the C# ports still match Blender?* runs exactly that from Unity through Git's bash, reading the gate's
own `[PASS]`/`[FAIL]`/`[SKIP]` lines back as the row's lines), and **all** (both, the gate as it was). The parity mode
takes the gate's lock like any gate, so a push started meanwhile waits for it, and takes about 25 minutes.
The hook explicitly selects `push`, even when its parent shell has `HAF_GATE=parity` or `all` set. The Bake Tests row
requires a complete successful CHECK verdict and no skipped steps; Cancel asks the gate to stop its workers and release
its lock. A cancelled waiter leaves the active gate's workers running, and a cancelled holder lets the next gate in
the same checkout acquire the lock. `bash tools/parity_row_unity_drill.sh --self-test` exercises its
verdict and cancellation regressions in a temporary Unity project without running Blender.

**The parity stamp connects the two (2026-10-31).** For a day nothing did: a ported script or its C# port could change
and push green with the parity claim untested (the 2026-10-31 review, P1 "nothing enforces parity"). A parity-mode PASS
with every drill run now writes `tools/parity-stamp.txt`: a digest of every file the parity drills compile, run or read
(150 at the time of writing: the Blender scripts under `editor/Tools~`, the ported `editor/*.cs` the drills compile,
the drills' own folders with their fixtures and dumps, the oracle wrapper and its `oracle.py`, the native kernels DLL),
each hashed as git stores it so CRLF and LF checkouts agree. The set is derived from the drill scripts in
`tools/check.sh` and followed transitively through every script it reaches, not hand-listed, and the guard FAILS
rather than guards nothing when it loses a known anchor or when a drill references a file git does not track. The
digest is taken BEFORE the drills start and the write refuses a different one, so a covered file edited during the
run gets no stamp. The push's step `parity stamp` (the push mode's alone: in the combined mode the drills
themselves are the claim) compares the digest with those files as they are now: equal is `[PASS]`; a changed covered
file, or no stamp, is `[SKIP]` with the changed files named, which the verdict counts as a FAIL unless
`HAF_ALLOW_SKIP=1` says, meaning it, that the push goes without the parity claim. The remedy is a parity run (`bash
tools/blender_parity.sh` or the Bake Tests row) and committing the stamp it writes beside the change. What the digest
cannot see, said: the recipes, registry sources and sample files in the Unity project. Its drill, `bash
tools/check-parity-stamp.sh --self-test` (the push and CI), proves in a shared clone, under the hook's own `GIT_DIR`
(which the guard drops: inherited, it had pointed the clone's every git command at the author's branch), that the
guard refuses a changed Blender script, C# port, fixture and `oracle.py`, ignores an uncovered file, refuses a change
made during the run and a missing stamp, and leaves the author's repository as it found it.

**Not by hand (2026-12-21, review 8).** Until this date `bash tools/check-parity-stamp.sh --write` from any shell wrote
a current stamp: a STALE stamp became a PASS with no drill run, and the stamp said `oracle live` whatever ran. The write
now needs the parity run's pass record (`HAF_PARITY_PASS`), which only `tools/check.sh`'s verdict writes after a full
parity PASS with Blender running: the digest taken before the drills (equal to the one given and to the files now), and the gate's pid, which
must hold the gate lock at the write. The stamp records the oracle, the Blender and the mode from that record, and the
push's message keeps a `+dirty` commit (a stamp written from uncommitted edits) instead of cutting it off. The
self-test adds refused writes (by hand with and without a digest, a record for another digest, a record whose
gate holds no lock, and a replay record), each before the covered set is built, and checks the stamp is left byte for byte. This refuses a
shortcut, not a forgery.

**What ran, and with which Blender (2026-12-26, review 9).** The stamp says what its run held:
`population vehicle_rig recipes <run>/<found> capped <n> fixtures <jobs> cap <all|<n>MB>` (the drill's own line, carried
by the pass record),
`blender_version <x.y.z> <build hash>` and `blender_exe <bytes> <mtime>`. The gate fixes the executable path at
the start and checks its size and timestamp when it writes the stamp. A changed executable, missing version or
inconsistent vehicle_rig population prevents a stamp. The push prints a NOTE for a stamp that predates these
fields, a capped run, a missing Blender installation or a different executable. It compares file metadata
without launching Blender. What the stamp cannot prove is that the run happened: after an edit to a covered file, a
`digest` line replaced by the output of `--digest` passes the push. Every saved recipe is the vehicle_rig drill's
default since this date (14 of 69 were over the old 40 MB sample; the step takes 1,290 s with them, about 820 s
without, and the gate's step limit is 2,700 s); `VEHICLERIG_MAX_MB=<n>` asks for a cap. The rig_anim, deploy and
probe drills keep size samples of their own.

**Bakes against master (2026-12-26).** `bash tools/bakes-vs-master.sh <pack.json> [<ref>]` reads each model's
`bakedRev` against the clone's history and prints, worst first:

- `NEVER LANDED`: a non-merge commit of the bake's revision is not on the ref, and its `editor/`, `Patches/` and
  `shaders/` are those of no commit on the ref's own line. The editor checkout's local merges do not count, nor do its
  local commits whose code landed under another id.
- `UNKNOWN REV` covers malformed IDs, missing commits and commits without `editor/`.
- `LANDED, BAKED EARLIER` (one verdict): everything landed, but the three folders differ from the merged state and
  from every other commit of the ref's line - a bake made before a branch's review fixes.
- `NO REV`: no `bakedRev` - baked before the key existed, or a bake whose commit could not be named.
- `OK`: the three folders are the merged state's, or those of a commit on the ref's line, which is named.

`bakedRev` is the commit of the editor code at the bake: the id read when Unity loaded the code and the id read at the
bake, when they agree. It stays empty when the checkout moved or an embedded copy has no checkout of its own.
The report includes older models without either stamp field and exits 0 when it can read the registry and ref.
It cannot see uncommitted edits at bake time, the modding project's own
copies of the Blender scripts, or a stale ref (it never fetches). `Tests/test_bakes_vs_master.py` builds a small
repository for each verdict.

The recorded oracle remains an OPTION of the parity mode, nothing more: `tools/blender_oracle.sh` wraps every Blender
invocation of the drills in `HAF_ORACLE=live` (the default in the parity mode: Blender runs, nothing stored), `record`
(`tools/refresh_blender_oracle.sh`: Blender runs and each invocation's raw output, exit code and written folders are
stored under `HAF_BLENDER_ORACLE`, default `<modding project>/Tools/blender_oracle`, keyed by the inputs' bytes, the
scripts and their import closure, `tools/blender-oracle/oracle.py`) and `replay` (no Blender; a missing or stale record
is that drill's SKIP, which fails the run and names what changed). A record made on one machine replays on another
without Blender. Replay leaves the push stamp alone, and the push accepts stamps from `live` and `record` runs.
`Tests/test_blender_oracle.py`
(46 cases, the parity mode and CI) holds the record's key, relocation, integrity and the wrapper's modes.

**One gate at a time, and no step runs forever (2026-10-12).** Two gates on one machine — two sessions pushing, or a
push beside a drill run — failed each other for weeks: the reader-gate drill's plant vanished under the other gate, and
this file's own timing test missed its three-second deadline under the other gate's thirteen drills (two rejected pushes
on 2026-10-11). The gate now takes a **lock** — a directory under the user's temp folder, so every checkout and worktree
shares it (`HAF_GATE_LOCK` overrides) — and a second gate prints `another gate is running (…); waiting for it`, notes the
same in `PROGRESS.md`, and polls until the first finishes (up to 45 minutes, then it fails and names the holder). The
holder heartbeats every 20 s; a holder that stopped (a killed shell) is taken over after 3 minutes, and only the holder
ever removes the lock. Every step runs under a limit (`HAF_STEP_TIMEOUT`, 45 minutes since 2026-12-26): a hung Blender or Mono is killed
and reported as `[FAIL] … timed out`, where before it blocked the push with no message. `Ctrl-C` stops the workers, drops
their logs, frees the lock and notes `DONE ABORTED` — and it stops what the workers spawned, which is the part that
needed a drill: Windows keeps no usable parent chain for what Cygwin `exec`'d (every drill script, Blender shard and
Mono run has a parent that is already gone), so `taskkill /T` stops at the worker's shell and the drills ran on
underneath (a gate killed 60 s into its drills left eleven processes still starting Blender a minute later). Every
step's `mktemp` now lands under the gate's own temp directory (`TMPDIR`), whose random name is on the command line of
everything a step runs, and the abort kills by that name — plus any shell or `timeout` whose command line names this
checkout's `tools/`, which is how the drill scripts themselves are reached (so an abort also stops a drill of the same
checkout started by hand; another checkout's are untouched). The step limit's own `timeout` reaches only the step's
shell, so a Blender shard a timed-out step had started finishes on its own. The main checkout's gate now reports to the worktrees' `PROGRESS.md`
too (its own parent folder has none), and the hook and CI run the same source-only steps again (the vehicle-rig math test
joined the hook, the exit-status gate joined CI). `Tests/test_parallel_gate.py` drives the lock (a waiter, a stale
takeover, a non-holder's unlock) and the step limit through the gate's real functions; the lock itself was drilled by
starting two gates at once and interrupting the first.

The gate removes its temporary directory at exit (`gate_unlock`) and runs `tools/temp_sweep.sh` first in both modes.
`HOST_TMP` captures the host's temp root before `TMPDIR` is redirected. New gate directories use `haf-gate.XXXXXXXXXX`,
so an interrupted gate and its nested drill files have an identifiable owner.

The sweep accepts only known HAF producers' generated names, including their random suffix formats, plus
`riganim_inproc_<32 hex>.glb`. Generic `tmp.*`, legacy `vr.*`, manual `haf-pr*` scratch directories, near-miss names and
`haf-gate.lock` stay untouched. Empty directories, numbered logs and common payloads such as `Newtonsoft.Json.dll`,
`jobs.txt` or `fixtures` cannot establish ownership. Older leftovers without a project-specific generated name require
manual review. The pre-review dry run's 28 GB estimate included ambiguous names and is not this automatic sweep's scope -
those 28 GB (3,634 entries: 1,165 empty gate directories, 9 killed drills' `tmp.*`, 31 `vr.*`, the Unity drills' `haf-*`, 2,239
`haf_checkedreplace_*`) were swept once, by the PR's first form in its own push gate, which still inferred ownership from
contents; the dry run before it had listed exactly that set. So that no new anonymous leftover can form, every temp directory
`tools/*.sh` makes is namespaced `haf-<producer>.XXXXXXXXXX` since the same PR (the gate as `haf-gate`, `vr.*` became
`haf-vehiclerig`, the fifteen `TMPD="$(mktemp -d)"` drills their own names, the goldens, parity-stamp, docs, reader-gates
and probe-performance scripts too). The sweeper enumerates the actual producers: a name such as `haf-manual.checkpoint`
has the same shape but is not owned. `test_every_script_temp_directory_is_namespaced` refuses an anonymous `mktemp -d`
in `tools/`; another test proves every script's generated name is accepted by the sweeper. Under the gate a drill's
directory nests in the gate's and goes with it.

Every entry in a candidate tree must be at least two days old: the parent directory's timestamp misses writes to
existing files and deeper directories. The age check runs again after sizing, so a write during a lengthy `du` preserves
the directory too. Symlinks are not followed; failed age/size inspections preserve the entry.
Modification time is a best-effort activity signal, not proof that no process is using old files. `--dry-run` lists
candidates; `--age-days` adjusts the cutoff. Housekeeping errors and a 120-second timeout report and let validation
continue. `Tests/test_temp_sweep.py` runs on the lane in both modes and in CI, with isolated fake roots for deletion and
argument tests and the real gate helpers for namespace, exit cleanup and timeout behavior. Its own limits on those
shells are hang guards sized from the cost it measures as the run begins (see "The state came back the next day"
below). `Tests/test_parallel_gate.py` also exercises the edited gate.

| Surface | `tools/check.sh` (pre-push hook) | also in CI | ~time |
|---|---|---|---|
| **Runtime + shared contract** | `dotnet build` · `dotnet test` · the gate's own tests · GPU buffer hook drill · TechRequireAll game drill (the hooks against the installed game's assemblies; SKIP without the game) · yield cluster game drill (the same, for small yield amounts as icons, on .NET Framework and on Unity's Mono; SKIP without the game or the Unity editor) · tech link game drill (the tech screen's link hook, on Unity's Mono; SKIP without the game or the Unity editor) · naval stealth game drill (the second detection value on the game's own stealth rule, on Unity's Mono; SKIP without the game or the Unity editor) · docs guard · yield shader stamp and its drill · binding-catalog surface · hot path · parse shape · member shape · worker thread · reader-gate drill · schema parity · parity stamp and its drill | all source-only checks (the stamp's drill; the stamp itself is the push's) | the build and tests first (seconds); the guards on a lane beside the drills |
| **Editor package** | Roslyn editor compile-check · registry engine drill · backup dedup drill · FBX reader drill (the binary record tree against an independent reader) · native kernels drill · hand-list gate · package meta · golden checksums | hand-list; compile check and drills stay local | the drills AT ONCE, the lane beside them: a few minutes |
| **Blender parity** (`HAF_GATE=parity`: `tools/blender_parity.sh`, the Bake Tests row *Do the C# ports still match Blender?*) | GLB reader drill · GLB writer drill · Workshop compaction drill · vehicle probe drill · mesh layout, prep and deploy drills · rig_anim and vehicle_rig drills · blender exit drill · the oracle tests | never (Blender) | about twenty minutes, NOT in the push |
| **Unity drills** (`HAF_GATE=unity`, 2026-12-21: `HAF_GATE=unity bash tools/check.sh`, the Bake Tests row *Do the Unity drills still pass?*) | the 17 `tools/*_unity_drill.sh` (the parity row's as `--self-test`), `riganim_unity_import_drill.sh`, `vehiclerig_unity_generate_drill.sh`, `camera_view_game_drill.sh` and `max_drill.sh`: 21 steps, one after another, each on a throwaway Unity project | never; the push's `drill wiring` step (and CI) fails a `tools/*drill*.sh` that no mode and no CI job names - named, not run: nothing starts this mode but a person (the row is in the Bake Tests' Everything preset), and it has no stamp | about 37 minutes, NOT in the push |

The FBX reader drill compares every selected good file and requires both readers to refuse 21 malformed fixtures on
Unity's Mono. It checks the generator, reader and timing exit statuses. Source discovery includes `srcFile` and
`srcFile2`, BOM recipes and project-relative paths; unreadable recipes/scans fail, and unavailable optional sources
are named as not drilled. Its five source-discovery regression tests also run in CI. Its second step (2026-11-01) holds
the object layer, `editor/FbxScene.cs`, to **ufbx** (the reference reader, vendored under `tools/fbx-drill/ufbx/`, built
with GCC): every node's local transform and matrices as bits, every mesh's faces and vertex streams as hashes, every
material, equal text on every project file and recipe source. The C# side runs on Unity's 64-bit Mono through the
deploy drill's host (the stand-alone mono.exe is 32-bit and its x87 doubles land an ulp off), and the oracle takes its
sin and cos from ucrtbase, the library `FbxMath` P/Invokes. Ten generated scenes cover property defaults, numeric
identifiers/arrays, layer order, primary tangents, parenting and textures; both readers must refuse two cyclic
hierarchies. `Tests/test_compare_fbx_scene.py` tests that matching output cannot hide failed processes, incomplete
populations or refusal rows; these seven comparator tests run in the drill and CI. The control fixture has a Unicode
filename outside the Windows ANSI code page, guarding the oracle's wide-argument to UTF-8 conversion. Its third step
(2026-11-01) adds every face's triangles to the same comparison: `editor/FbxTriangulate.cs` against
`ufbx_triangulate_face` (the quad's shorter-diagonal rule with its crossing test, the n-gon's ear clipping in the
plane of its Newell normal with the reflex corners in a KD tree), hashed per mesh as corner indices in order. Seven
generated polygon scenes reach what the real files do not: a dart whose shorter diagonal is crossed, twisted quads,
L and U shapes, stars (one of 320 corners, past the KD tree's cached levels), reversed windings, a tilted star, a
near-degenerate strip, repeated corners, and finite tiny coordinates whose ear-weight products underflow. The last
scene guards the oracle's C99 `fmax` NaN handling: comparison-only wrappers produced different triangles from stock
ufbx. Planted deviations (no reflex check, no crossing rule, no ear weighting)
each changed the fixture dump; a plain scan of the reflex corners did not, and the tree is kept for the cases where
its pruning decides. Its fourth step (2026-11-01) adds the skins to the same comparison: every skin deformer's
clusters, its per-vertex weights sorted as ufbx sorts them (hashed), every cluster's four binding matrices and its
world transform as bits, every bind pose's bone matrices as bits, every bone's radius in the exporter's unit, the
exporter itself (from the header's Creator string) and each mesh's instance order. The real population carries 521
skins with 11,383 clusters and 7.3 million weights, 521 bind poses and 4,408 bones; 22 generated skin scenes add the
shapes it lacks: clusters without matrices (filled from the bind pose, the binding computed from its inverse), the
root in a pose, duplicate and bone-less clusters, NaN and tied weights (the stable sort's own order), the four
skinning methods with dual-quaternion weights, the quaternion branches of `ufbx_matrix_to_transform` with a negative
determinant, a zero column and a singular bind matrix, the exporter strings, a node with two bone attributes and a
mesh with two instances, property-free OP/PO/PP connections (including texture property routing), a cluster bound to
the synthetic root, named-property links excluded from bindings, and non-string property fields skipped. A
45-influence list with NaNs and ties reaches the merge sort; an allocation regression guards sorting ordinary
four-influence lists in place. Three malformed scenes (mismatched cluster arrays, short matrices) must be refused by both
readers. Ten planted deviations (an unstable sort, no pose fill, no geometric transform, the wrong axis flipped, the
exporter undetected, the first mesh or bone instead of the last, the root entry skipped, poses unsorted, and the
identity multiply skipped) each changed a dump; the last changed nothing on the fixtures but 26 lines on the real
files, where Blender's negative zeros become positive under ufbx's multiplication, so the multiply stays. Its fifth step (2026-11-01) adds the animation: every stack's time range and layers, every layer's
blend settings and animated properties (hashed by element, key and name), every value's defaults and curves, every
curve's keyframes with ufbx's float tangents (hashed) and thirteen samples of its evaluation across and beyond its key
range (hashed), and every node's transform evaluated at thirteen times of every stack (hashed). The review run compared
238 files with 164 stacks, 168 layers and 44,098 curves containing 1,247,971 keyframes. This includes 13 generated
animation scenes for shapes beyond the real-file corpus: constant, linear, cubic auto, user, TCB and weighted tangents with
the clamp and bias flags, every extrapolation mode with its repeat count, additive, blended and override layers with
composed rotations and scales and an animated weight, connected properties (a driver, a two-hop chain, a cycle),
properties synthesised for animation with and without a template, an animated rotation order, 32-bit key times and the
FBX 8000 time code. Review scenes also cover a template that omits an animated or connected property, a property
driven by the synthetic root, and Unicode property names with equal four-byte keys but different UTF-8/UTF-16 order.
Five malformed curves (mismatched, short or exhausted arrays) must be refused by both readers. Managed regression
tests reject indirect property-evaluation cycles through composed rotation/RotationOrder and chains over 128 nested
property dependencies before stack exhaustion. The cycle crashes stock ufbx 0.23.1, so it is excluded from good-file
oracle comparisons; ordinary direct connection cycles retain ufbx's own fallback behavior.
Sixteen planted deviations each changed a dump (the first layer blending instead of assigning: 10,022 real lines; the last value winning a shared property; constant-previous and -next swapped; a weight of exactly one third instead of ufbx's 0.333333f: 1,686 real lines; the Bezier solve stopped after three Newton steps; the mirror parity skipped; the packed weights swapped; the reference range ignored; a synthesised scale of zeros; a connection cycle left connected; the time code ignored; the auto tangent always time-independent; the additive rotation added instead of composed; a tangent's negative zero lost; the max of a tie taken from the last; the property flags never set). Two of them (the negative zero and the tie) changed nothing on the fixtures and 286 and 284 lines on the real
files until a curve of signed zeros joined the scenes.

**`tools/max_drill.sh`** (the native 3ds Max reader, 2026-11-21): compiles `editor/MaxDocument.cs`, `MaxScene.cs` and
`MaxModel.cs` outside Unity and holds them to a second reader of the same files in Python
(`tools/max-drill/max_world.py`). Per mesh part it compares the name and the triangle count, and — in world space —
the area, the bounding box, and the two measures that change sign with the winding: the signed volume about the
part's own centre (a closed part) and the vector area (an open sheet); per file, the number of parts whose file holds
UVs. Each file is then converted and the written `.glb` is read back and held to the report (parts, triangles,
pictures, the generator line). Run 2026-11-21: 4 files, 257 parts, 244,337 triangles, all equal within the tolerance
(2e-4 of a part's size); the two winding measures of every one of the 257 parts lie far enough from zero that their
sign is held by that tolerance (before the review those of 12 parts were not). **Not in the push gate**: the
population is four files of one 3ds Max generation on the author's disk.

- **Usage:** `tools/max_drill.sh [file.max ...]`. Without arguments it takes every `.max` under the folders of
  `HAF_MAX_ROOTS` (separated by `;`, default `D:/3DModels;D:/3dmax`) and says so when a folder gave nothing.
  `HAF_MAX_BUILD` is where the executable and `out/N.*` go (default `C:/tmp/haf-build/maxdrill`; `N` is the file's
  place in the list, and the next run overwrites them); `HAF_UNITY_EDITOR` is Unity's `Editor/Data` folder.

What this drill is not:

- **Not an independent reading of the format.** The Python reader shares no code with the C# one and every reading of
  the format with it (which chunk is what, the inverse quaternion, the scale's axis system, hidden faces, the re-wind of
  a mirrored part). It catches a slip in one of the two implementations. The check of the reading itself is looking at
  renders of the converted files (assembled, textured, faces outward); no picture of the models as 3ds Max shows them
  was at hand to compare with.
- **Not a check of UV values, normals, materials, pictures, pivots, parent links or the report's text:** none of those
  is compared. Round 2 of the review changed eleven rules in the reader with this drill still passing and the four
  models' output changed: ten of those kinds, and one in the transform arithmetic whose effect stayed inside the
  tolerance. `Tests/MaxReaderTests.cs` holds each of them, on files built byte by byte.

**`Tests/MaxReaderTests.cs` and what was planted against it** (100 tests, 104 cases). The review of 2026-11-21 planted defects
in five passes:

| Who, against which tests | Planted | Caught by a test | Not caught |
|---|---|---|---|
| Round 1's reviewer, the 19 tests of the first version | 13 | 0 | 13 |
| Round 2's reviewer, the 41 tests after round 1 | 141 | 82 | 59 (the drill caught 1 of them) |
| The author, round 2's own fixes against the tests written for them | 22 | 20, then 22 after two more fixtures | 0 |
| The author, round 3's own fixes likewise | 23 | 22, then 23 after one more fixture | 0 |
| The author, the fourth review's two fixes against its six cases (both source files put back as one plant) | 1 | 5 of the 6 cases fail | 0 |

The fourth review came from a second reviewer after the three rounds: a mini-sector chain that returns to a sector it
used (the old check counted steps against the whole table, and a small stream ends after at most 64, so it never
fired), and a BMP whose pixels start inside its header or palette or whose palette size wraps the size check. The
sixth case (a palette of 257 colours) was refused before the fix too, as "the palette runs past the file": no test
holds the 256-colour limit on its own.

30 of the round-2 reviewer's 31 fixtures for its survivors are in the test file, two of them adapted. Its 141 plants
were run again against the final tests: against the tests after round 2, 132 were caught, 3 survived and 6 no longer applied as written; those nine against the final tests: 7 are caught in their present form, 1 went with its rule (a list of names is no longer cut at twenty), 1 survives (the TGA size check below).

Held by no test, each exercised once by a crafted file of the review: the early size check of a TGA (with and without
it a cut file is refused in the same words; only the memory asked for first differs); the file's 1 GB limit; the
64-megapixel limit of a TGA or BMP; the 200-times ratio of a packed stream past 64 MB (the test holds the 64 MB floor);
the 67-megapixel bound of a decal's canvas as a whole.

One rule was decided by measurement, and decided twice. A scale chunk carries a quaternion: the axis system the three
factors apply in. The first version left it out (on the torpedo boat's anchor more right angles survive without it); the
review showed that test cannot tell the readings apart, because a diagonal scale keeps the right angles of a part's own
axes whatever the file means. The measurement that can: how far each part's stretch in the world sits from the world's
axes (the largest off-diagonal of A·Aᵀ over its largest diagonal entry; 0 = on the axes). The rule changes twelve
parts, eleven of them on the boat:

| Parts | Left out | Applied | Applied the other way round |
|---|---|---|---|
| The boat's PIEZA CORAZA 01 and 02 | 0.075 | 0.004 | 0.107 |
| PIEZA CORAZA 03 to 06 | 0.130 | 0.011 | 0.177 |
| PIEZA-156 and 157 | 0.891 | 0.015 | 0.131 |
| PIEZA-74 | 0.814 | 0.093 | 0.227 |
| PIEZA-75 | 0.137 | 0.495 | 0.495 |
| The anchor | 0.210 | 0.361 | 0.544 |
| The armoured car's D9013Tp2 | 0.005 | 0.000 | 0.010 |

It is applied, on the strength of the first three rows (eight parts, which are three distinct scale records of one
file), of PIEZA-74's, and of one more observation: PIEZA-74 and PIEZA-75 are the same fitting on the boat's two sides,
and with the axis applied their boxes are 30 x 167 x 54 and 35 x 163 x 54, without it 46 x 50 x 54 and 39 x 206 x 54.
The armoured car's part lies on the axes under every reading and decides nothing. The anchor and PIEZA-75 sit further
from the axes with it than without; nothing here says how 3ds Max itself shows them.

**`tools/max_unity_drill.sh`** (the `.max` door inside Unity, 2026-11-21): builds a temporary Unity project, copies each
sample file's folder beside it and runs `MaxImport.Picked` / `Convert` there in batch mode
(`tools/max-drill/UnityMaxImportDrill.cs`), with Unity's own image decoder. Held to the `.glb` the stand-alone drill's
executable writes from the same copy with System.Drawing's decoder: positions, normals and UVs bit for bit, every
picture's size, and each composed picture's pixels within a mean difference of 2 in 255 (and never nearer to the
reference turned upside down than to the reference). Also: a 5 x 3 picture through Unity's decoder byte for byte (row
order and channel order); the same file converted again leaves the copy untouched; the Convert button's deferred half
outside a GUI pass; a file cut to a third, a text file named `.max` and a missing file are refused without an exception
and leave no `.glb`. The drill also rewrites a converted GLB with an edited node name and verifies that cancelling
replacement preserves its bytes and timestamp, even though its generator still names the `.max` reader. The initial
run on 2026-11-21 used 4 files and 61 checks (the run prints the
count), none failed; the 16 composed pictures equal the reference pixel for pixel (15 come from JPEGs through Unity's
decoder, one from a TGA through the reader's own). **Not in the push gate** (same population).

- **Usage:** `tools/max_unity_drill.sh [file.max ...]`, the same `HAF_MAX_ROOTS`. `UNITY` is Unity's `Editor/Data`
  folder, `UNITY_EDITOR` the editor's executable. The temporary project is removed after a pass and kept after a
  failure; its path is printed either way.
- Batch mode exercises the cancellation path. `MaxReaderTests` exercises the write after confirmation, on .NET. The
  dialogs' appearance, the window layout, the keyboard focus and the pickers require a live editor session to inspect.
- **The write after confirmation on Unity's Mono** (the replacement of an existing copy through a temporary file) runs
  in no drill: the editor's dialog cannot be answered Yes in batch mode. It was run by hand on 2026-11-21 with the
  stand-alone drill's executable under Unity's own `MonoBleedingEdge/bin/mono.exe`
  (`mono maxdrill.exe convert file.max copy.glb`, which replaces without asking): a new copy, a copy with other bytes
  (replaced, equal to the first, no temporary file left) and an unchanged copy (write time kept), each also at a copy
  path of 238 characters. That length is the case the first form of the temporary file failed: its name was 37
  characters longer than the copy's, so a copy of 224 to 259 characters was refused (`DirectoryNotFoundException` on
  Mono, `PathTooLongException` on .NET) where the plain write before it had worked. The temporary file's name is now
  no longer than the copy's own (`MaxModel.TemporaryBeside`), and two tests hold it: the name's length with a
  conversion at 249 characters, and a taken temporary name that must fail the conversion and delete nothing. Each fix
  put back fails a test.

**The tools after the door, driven in a batch-mode Unity editor** (round 3 of the review, a harness of the reviewer's
own, not kept in the repository): on copies of the four converted files, the Cutter's and Fuser's analysis, split and
fuse, the Vehicle Lab's Probe and Generate on both routes, and the Factory's converter, object list, unit-fix guess and
static build up to its atlas. Every tool saw the report's part count (62 / 28 / 152 / 15) and none threw. What it
found is fixed in this entry (names ending in a space; UVs that no picture uses). Not driven: the Factory after the
atlas (it needs the game's SDK), any window's on-screen drawing, the Animation Lab and the District Factory.

**A registry file the reader leaves by name (2026-11-30).** The GLB reader, GLB writer and vehicle probe drills take
their files from the live registry and the Lab's saved recipes. Two units built on 2026-11-29 made all three fail, and
with them every push:

- **`BARBAROS_FBX_Spin.glb`** (PreDreadnought) is Blender's own export and *requires* `KHR_texture_transform` (the
  wood repeats six times). The reader refuses a required extension it does not implement, by design, and the Lab and
  the Factory take Blender for such a file. The drills called that a damaged registry. Now the refusal is named
  (`GlbReader.IsRequiredExtensionRefusal`, `RequiredExtensionRefusal(path)` from the JSON alone) and counted as a
  **LEFT** row, as an `.fbx` the reader leaves already was: the reader drill prints it and leaves it out of the Blender
  sample, the writer drill does not write it, the probe drill has no rows for it. Each result line says how many were
  left. A fixture or a readable Khronos sample that comes back LEFT is a FAIL in all three drills: the population may
  not narrow silently. (The probe drill only since the review of PR #329: its count took a LEFT row from any file.
  The reader drill under `FULL=1` now leaves a LEFT file out of the Blender sample, as its default sample did.)
- **`Alfa+III+spearhead+torpedo+boat.glb`** (SparTorpedoBoats): its `Flag` mesh carries `JOINTS_0`/`WEIGHTS_0` and its
  node names no skin. The reader drill's consistency check called that a skinned mesh without a skin. glTF has a
  client ignore such attributes, Blender's importer makes no armature for the node, and `HafTransforms` already placed
  the mesh by its node. The check now passes over such a node with a NOTE row, and the new `skinless_joints` fixture
  holds the shape to Blender in every drill that takes the fixture library.

The writer drill asks the reader which files it leaves before its source guard runs (`Drill.cs --left`, from each
file's JSON). In the first parity run that question came back empty without a word, its errors sent to `/dev/null`,
and the guard failed on the Barbaros copy again. The same step returned the file in every run by hand, alone and
under the gate's environment. The query now answers every file or prints an ERROR row and exits 1, and the script
checks the count it was answered for: a question that did not run can no longer pass for "nothing is left".

**Codex's review of PR #329** (its commit `ca4dff4b`, 2026-11-30) added two things here.

- **The query checks the container before it answers LEFT:** the GLB's version, its declared length and every
  chunk's end, seeking over the binary chunk without loading it. A damaged file that names an unsupported extension
  is damaged, not LEFT. Four damaged containers answered LEFT before and throw now
  (`The_extension_query_rejects_a_damaged_glb_before_leaving_it`); three plants were caught (the version, the
  declared length, a chunk's end not checked). That the query decodes no buffer is no longer held by a test: the
  case that held it, a cut binary chunk still answering LEFT, is the one reversed here. It is a matter of cost;
  the answer is the full read's.
- **`Tests/test_parity_preflight.py`, a step of the push gate,** runs the drills' own shell blocks with stand-ins
  for the programs. LEFT files leave the reader drill's `FULL=1` sample and its registry list while a readable
  fixture stays (one filter now, where the review round and Codex had each written one). The model drill does not
  go on to Blender unless the texture-search question exited clean, answered every file and gave its count. Six
  plants were caught: the exit status not read, the count line not asked for, the rows not counted, an ERROR row
  taken for an answer, LEFT files kept in the sample, LEFT files kept in the registry list. As first written the
  test caught two of the six: each of its failing cases broke two conditions at once. Three cases that break one
  each, and one with an ERROR row, were added. Its limit of 120 s for a shell call is a hang guard: five calls took
  30 s together beside a parity run.

The model drill's question now tells a refusal from a fault: a file the reader says it cannot read
(`InvalidDataException`, an I/O or access error, not supported) is UNREAD and gets its row from the comparison; any
other exception is an ERROR row and exit 1. Asked of the 20 `.fbx` files under `D:/3DModels` and in the repository
on 2026-12-01: 19 CLEAR, 1 CUT, none UNREAD, none ERROR.

The same parity run showed the gate could not pass on this fix alone: the FBX model drill reached the destroyer of the
next section and stood in its texture search until the step limit (1,800 s). The two fixes go in together. The
vehicle_rig drill, 1,771 s when it passed that day, also ran into the limit (1,803 s) with the registry's new recipes.

**A source that changes under the drill (2026-11-30).** The registry is live: its files are rewritten while a parity
run reads them. In the parity run of the review round of PR #329 the user fused `ship_ee_split_fused.glb` again
between the writer drill's write and its read of the originals, and the drill blamed the writer (`tris C# 907121 vs
Blender 907264`, the second number being the written copy's). Alone, minutes later, the same drill passed on the same
code. The writer drill now takes every source's size and write time before the write and after the read of the
originals. When one differs, it names the file and does both again, three times at most; after three it fails saying
the writer was NOT judged. A difference with every stamp the same is the writer's, as before. Tried on a throwaway
project with one model swapped every 0.2 s (`Box.glb` and `Duck.glb` in turn): the old script failed as above, the new
one named the file in each of three attempts and failed by that name, and with the swaps stopped after the first
attempt it passed, the result line saying a source had changed.

**Not covered here:** the other drills read the same live files and have no such check; a file rewritten while one of
them reads it can still fail that drill. A change between the drill's first questions (which files are left, the
source guard) and the write is not caught either. The oracle tests failed in the same run on a 120 s limit for one
shell call, with the user's fuse and thirteen drills on the machine; alone they ran in 412 s and passed. That limit
is a hang guard and was not widened.

**Slow shell starts that night.** Measured on 2026-12-01 00:57, ten starts each: `bash.exe` 822-941 ms, `sh.exe` (the
same program under another name) 42-51 ms. Every `$(...)` in a gate script pays the first figure. The push of the
review round then failed its gate on the temp sweep tests: one sweep of 40 directories ran into its 120 s limit
(alone, on the idle machine, 107 s), with side work of mine on the machine. The parity run took 41 minutes and the
push gate 51. No limit was widened; the state is the machine's, and a restart cleared it the last time it was seen.

**The state came back the next day, and the temp sweep tests no longer fail on it (2026-12-02).** With the machine
up 248 hours and idle, eight starts each: `bash.exe` 490 ms, `sh.exe` 24 ms. A push gate failed twice in a row on
the temp sweep tests alone (34 of 35 steps passed both times) and the push went out with `--no-verify` on the
owner's decision. After a reboot both start in 16 ms. What changed in `Tests/test_temp_sweep.py`:

- **Its limits are hang guards sized from a measurement.** As the run begins it times an empty sweep and a sweep of
  four entries (healthy: 0.05 to 0.06 s, and 0.10 to 0.11 s an entry). Each shell then gets four times the cost
  expected from that, and never less than the old 120 s.
- **The guard ends what it guards.** The old limit did not: Git's `bin/bash.exe` starts `usr/bin/bash.exe` and waits
  for it, and Python's timeout kills the first and then waits for the pipes the second still holds. A 1 s limit on
  `sleep 8` raised after 8.0 s. So the old limit failed a slow sweep after it had finished, and a hung sweeper would
  have run until the gate's step limit. Now the whole process tree is stopped at the guard.
- **The failure says what was measured,** and when `bash.exe` starts over five times slower than `sh.exe` beside it
  (and over 100 ms), the file writes one `NOTE temp sweep tests:` line into the gate's log that names the state and
  the reboot.

Drill: the state itself was gone after the reboot, so it was imitated by making every `find`, `du`, `rm` and `cut`
of the sweeper 0.7 s slower. The file as it was failed as in the gate: the same case, the same `TimeoutExpired`
after 120 s. The new file passed in 223 s (that sweep took 122.5 s of it). Fifteen defects planted in the new helpers, one at a time: fourteen
caught; the fifteenth showed a check in the measurement that nothing reached, and it went out. Six cases were added
(14 to 20).

**Not covered:** a sweeper that became slower by itself passes; the file never held its speed. The `NOTE` line was
not seen on a machine in the real state, only its condition against the figures measured in it. The other test
files that run shells under a fixed limit keep it, with the same flaw on Windows: `test_blender_oracle.py`,
`test_parallel_gate.py`, `test_deploy_time.py`, `test_tech_drill_script.py`, `test_culture_override.py` and
`test_parity_preflight.py`.

**Not covered:** the reader still cannot read a file that requires `KHR_texture_transform`; LEFT only says so
truthfully. What the LEFT file looks like after the Blender route is not held by these drills. Why the first query
came back empty is not known.

**`tools/fbx_model_drill.sh`** (step 6a of the native FBX reader, 2026-11-01: the FBX path into the Factory): Blender imports
every static FBX source and fixture with its FBX importer's defaults and exports a GLB (`tools/fbx-drill/fbx_to_glb.py`);
`editor/FbxImport.cs` reads the same file as that importer builds it (the global matrix from the file's axes and unit, every
Model's transform chain in float32 mathutils, the hierarchy from the OO links in file order, objects created depth first and
named through Blender's pools, `obj.matrix_basis` applied through the object kernel's Euler round trip, the meshes with their
polygons, edges, layers, validation and per-corner custom normals - `VehicleProbe.PolygonNormals.cs` generalises the corner
normal kernel from triangles to polygons, with the sharp edges a fan's differing custom normals add) and `editor/FbxModel.cs`
writes the HafModel its glTF exporter would (the node order, `ExporterTrs`, `Mesh.loop_triangles`' quad rule and ear clipping,
`BlenderExport.MeshPrimitives` with the polygon mesh's corner normals). The drill holds the two on every node (name, parent,
children order, mesh, every written translation, rotation and scale as bits), every mesh (name, each primitive's material
name, vertex count, positions, normals, UV sets and indices as bits) and the material names; a file with bones, deformers,
animation curves, cameras or colour layers is left to Blender by name (sub-steps 6c-6d) and counted as a SKIP. Three sources
(the Bradley, the balloon, the light mech) and fourteen generated scenes (every polygon size with the arrowhead quad that flips the
split, by-edge smoothing through an Edges array, pivots, offsets, pre/post rotations and every rotation order, Z-up metres and
Y-up inches, Blender's name pools with an empty name, a 70-byte name, numbered twins, a shared datablock, siblings whose case
and bytes decide their order, degenerate polygons, normals by polygon, by vertex through an index and mixed per corner,
last-root parent overrides, invalid vertex faces repaired by Blender, negative material indices, non-LL links,
late shared-mesh material slots and duplicate material IDs) are
identical. Fourteen planted deviations (the quad never flipping, a fan instead of the ear clipping, no sharp tagging, the world
taken from the basis without the Euler round trip, ordinal sibling order, the Edges array ignored, float trig in
eulO_to_mat3, the quaternion normalized before quat_to_eulO, the first parent winning, PreRotation without RotationActive,
duplicate faces kept, no default mesh name, UV indices clipped instead of skipped, a fan's first normal instead of its average)
each failed the comparison. The measurement corrected the exporter tree's `BLI_strcasecmp`: unsigned bytes, a non-ASCII
name last. The Blender path starts from the raw record graph, before ufbx's distinct validation and property synthesis.
The drill refuses failed input/fixture generators, nonzero Blender exits even with output, incomplete comparison
transcripts and skipped fixtures. The comparator returns SKIP when it compares no file, never PASS. Recipe-only discovery includes
sources inside Assets without adding generated project outputs. Blender live only: a parity-lane step; the push runs
no Blender or recorded Blender comparisons.

Sub-step 6b (2026-11-02) adds the materials, textures and images: `editor/FbxMaterials.cs` reads every Material through
the importer's PrincipledBSDFWrapper (DiffuseColor, SpecularFactor x 2, 1 - sqrt(Shininess) / 10, the alpha from
TransparencyFactor then the material's own Opacity then TransparentColor, ReflectionFactor, BumpFactor, EmissiveColor and
EmissiveFactor, each clamped into its float32 socket; a property read from the Material then the KFbxSurfacePhong template
with a 'U' flag skipping it, and Blender's type assertions declining the file), every Video and Texture through
blen_read_texture_image (RelativeFilename under the file's directory, FileName, Filename, the element's name; load_image's
variants and its recursive case-folded search; a placeholder without pixels; a Content block packed over the loaded buffers;
the image named after the element's base name through Blender's image pool), and the texture links in connection order into
the wrapper's slots (the eight link families, the alpha slot's Alpha-or-Color output by the image's channels and depth, the
Mapping node and EXTEND from the Texture's transform and wrap properties, the diffuse image of depth 32 copied into the
alpha slot, and the wrapper's colourspace rule that COPIES a datablock another node already holds when a Non-Color slot
takes it - the rule behind Blender's re-encoding of every textured hull with an alpha channel; a later element's Content
packed over a shared image; bytes no reader takes packed as no pixels). The exporter side writes the
material fields, KHR_materials_specular and KHR_materials_emissive_strength, the textures per slot (the base colour from
the base and alpha slots, the metallic-roughness composition, emissive, specular, normal with its scale), a sampler per
value, and the images: a file passed through when its bytes are the MIME type's (JPEG by extension, PNG forced under an
Alpha reader), else COMPOSED from the pixels Blender holds (`editor/PngCodec.cs` decodes every 8-bit PNG colour type as
OpenImageIO expands it, and encodes the new PNG), named by the file's stem or the Blender names' stems; extensionsUsed in the
exporter's fixed registration order. The drill compares every material field as bits, the extensions structurally, the
textures, the samplers, the images' names, MIME types and bytes - or the decoded PIXELS of a composition, since Blender's
PNG encoder is not reproduced. Three sources (the Bradley with its metallic-roughness compositions over grey PNGs, the
balloon with its alpha compositions, the light mech) and thirteen material scenes (every property and its clamp, the template
and the U flag, every link family, twins and names, missing files, embedded Content, a JPEG, every PNG colour type, wrap modes)
are identical; ten scenes are named fallbacks the drill requires as SKIP rows (a property type Blender asserts on, a short
property in an object's own block, a texture transform, a JPEG or a 16-bit PNG inside a composition, a JPEG under a .png name,
images of different sizes composed, a TGA, a TIFF).
Twelve planted deviations (the roughness without its square root, the specular not doubled, the alpha copy ignoring the
depth test, no datablock copy for a used image, metallic into G, an averaged luminance, the file stem for every name, JPEG by
magic, extensionsUsed in traversal order, no white fill beside a lone metallic, the emission strength never applied, the template's
Opacity read) each failed the comparison. 25 material/codec tests cover Blender's answers and malformed-input bounds.

**TGA textures and empty takes (2026-11-28, the `.fbx` door of the Model Cutter and Fuser).** A TGA is no longer a named
fallback: `BlenderTga` (in `editor/FbxMaterials.cs`) reads it as Blender 5.1 does, and the exporter's happy path writes
its pixels as a new PNG. The drill holds such an image to Blender's exporter decision ("not composed": its *re-encoded*
set) and compares its pixels and PNG colour type. The fixture `textures_tga_fallback` became `textures_tga`. Three scenes
were added: `textures_tga_shapes` (all 37 TGA shapes below as diffuse maps), `textures_tga_compose` (TGA pixels inside
the alpha and metallic-roughness compositions) and `textures_tga_content` (a packed TGA, and one packed over a file).
All three are identical to Blender. A file whose curve nodes hold no curve at all and has no bone (Maya's empty take) is
read as no animation: `anim_empty_nodes` and `anim_empty_nodes_two_stacks` are identical to Blender, while
`anim_empty_beside_keys_fallback` and `anim_empty_bone_fallback` stay named fallbacks. The Sultanhisar torpedo boat under
`D:/3DModels` (a 24-bit TGA, an empty take, 243,801 triangles) went from SKIP to PASS.

**`tools/tga_drill.sh`** (parity mode, 2026-11-28): `tools/fbx-drill/tga_fixtures.py` writes 37 TGA files covering image
types 1/2/3/9/10/11; 8, 15, 16, 24 and 32 bits; alpha bits declared or not, zero alpha, the five alpha types of a TGA 2.0
extension area; the four origins; colour maps of 15/16/24/32-bit entries, one starting past entry 0, an index past the
map; packets crossing a row end; and truncated files. `tools/fbx-drill/tga_oracle.py` has Blender load each one and save
it with its glTF exporter's own encoder (`make_temp_image_copy` + `_encode_temp_image`), and dumps the buffer Blender
holds. `TgaDrill.cs` holds the reader to that: refused where Blender holds no pixels, else equal in size, planes, every
held pixel, PNG colour type and every PNG pixel. 37 of 37 are equal. What Blender showed: 15/16-bit channels widen by bit
replication (not ×255/31: 213 vs 214) and lose the attribute bit; 32 bits keep their alpha whatever the header says;
a colour map's 32-bit entries lose theirs; grey is saved as a grey PNG; an offset map, a stray index and a truncated file
leave Blender no pixels. Four plants were each caught: ×255/31 widening, right-to-left ignored, a map entry's alpha kept
(caught only by the held buffer, which is why the oracle dumps it), and the map offset accepted. `Tests/FbxConvertTests.cs`
pins the same rules in the push gate (20 tests: the TGA rules, and the door's rows, picks, sidecar, declined overwrite and
named fallback, and the Texture folder lookup). Five plants in the door and the decoder were each caught by them.

**A texture's repeat in the door (2026-11-30, the Barbaros).** A texture's Translation or Scaling becomes a Mapping
node in Blender, and its exporter writes `KHR_texture_transform`, which `HafModel` cannot carry: a named leave on every
path held to Blender, and so it stays. The Cutter's and Fuser's door (`FbxModel.BuildForDoor`) instead applies the
transform Blender would write to the UVs (`FbxMaterials.Placement`, `FbxModel.ApplyPlacements`): `uv' = offset +
scale * uv`, with scale = the FBX Scaling and offset = (-translation x * scale x, 1 - (-translation y * scale y) -
scale y). Measured against Blender 5.1's own export of the same file, per vertex, the door's UVs against Blender's UVs
moved by Blender's own extension:

| File | Material | Vertices | Largest difference |
|---|---|---|---|
| `BARBAROS_FBX.FBX` | `BARBAROS:Wood` (scale 6) | 250 | 7.8e-7 |
| `BARBAROS_FBX.FBX` | the 5 other materials | 242,433 | 0 |
| a generated quad | moved (0.25, 0.5) | 4 | 0 |
| a generated quad | scaled (6, 3) | 4 | 1.8e-7 |
| a generated quad | moved and scaled | 4 | 1.8e-7 |

The differences are float32 rounding (UVs reach 24). `Tests/FbxConvertTests.cs` pins the rule in six tests; twelve
plants were each caught (the offset left in Blender's UV space, the scale not inverted, the translation's sign, a
differently placed texture kept, a rotation taken, the UVs not moved, the parity path baking too, no line in the
report; and after the review of PR #329: every primitive moved whatever its material, no placement without a written
texture, any two placements taken for equal, UV set 0 moved only when one of the material's texture fields reads it).

The review of PR #329 changed the rule in two places. The placement is the colour texture's whether or not its file
is found, as the `.max` reader has it: before, a missing colour texture gave the material no placement, and the file
the user picked for it was drawn once. And UV set 0 always moves for a placed material: a material whose only
texture is the specular one (kept in `KHR_materials_specular`, not in a texture field) was skipped. The price: a
found texture of the material that is placed differently from a MISSING colour texture is left out by name, where
before it was kept. Each primitive now gets a UV array of its own when moved. **Not covered:** a texture turned by an angle (still a named leave: no measurement of the rotation's
conventions); the comparison above was a one-off run, not a drill in the gate; the Cutter's and Fuser's windows on the
converted Barbaros were not drilled on screen; the GLB reader still refuses a `.glb` that requires the extension.

**The texture search's budget (2026-11-30, a bought destroyer).** `image_utils.load_image(recursive=True)` walks the
directory of the path the FBX names, and the file's own directory, for a texture it has not found. The destroyer's
`cgtrader_optimized_ddg125_fbx.FBX` names nine textures `../../../../../贴图 #N` (3ds Max procedural maps, no files):
that directory resolves to `D:\`, and the reader walked the drive once per texture. The Vehicle Lab stood at "reading"
for over an hour. Blender's importer does the same walk; Python's `os.walk` of that drive had passed 1.8 million files
after 17 minutes and was not done. `FbxMaterials.TextureSearch` now does two things:

- **One listing per directory, per search folder and read.** The first file of every name is kept as the walk reaches
  it, in `os.walk`'s order, so a later texture is answered from what is already listed. This changes the cost, not
  the result. Each search folder is a tree of its own with a budget of its own. `ReduceDirs` drops a folder that lies
  inside another, except under a drive's root (it compares against `D:\` with a second separator, where Blender's
  `is_subdir` drops the inner one): there the inner tree is listed a second time. Same result, more listed.
- **A budget of 20,000 files and folders per directory tree.** A name not met by then is read as not found and named
  in `Scene.SearchCut`. Here the reader knowingly stops short of Blender. The result differs only when a file of that
  name lies further on.

What chose the number: with the budget lifted, the 15 other FBX files under `D:/3DModels` list 1,375 entries at most
(the SchnellBoat; the next is 115). The initial destroyer run read in 4.7 s (20,216 listed, 9 named).

**The budget inside one folder (Codex's review of PR #329).** `GetFiles` and `GetDirectories` list a whole folder
before the budget can be looked at, so one very wide folder overran it without bound. The listing is now lazy and
stops inside a folder: its files first, then its folders (`EnumerateFiles`, `EnumerateDirectories`). The budget is
exact since: a file is found only among the first 20,000 entries listed, where before the folder in which the
budget ran out was still listed whole. Measured on 2026-12-01, each three times, with a parity run on the machine:

| | .NET Framework | Unity's Mono |
|---|---|---|
| A folder of 60,000 files, budget 10: before | 60,001 listed, 168-172 ms | 60,001 listed, 257-310 ms |
| The same: now | 10 listed, 0.1 ms (first call 2.6 ms) | 10 listed, 0.1 ms (first call 20.7 ms) |
| The destroyer's question (`--search-cut`): before | 3.2-3.7 s | 2.4-3.4 s |
| The same: Codex's first form | 4.1-4.8 s | 4.3-4.6 s |
| The same: now | 3.2-3.6 s | 2.8-3.2 s |

Codex's first form asked every entry for its attributes (`EnumerateFileSystemEntries` and `File.GetAttributes`),
20,000 questions more. Its very first run on the destroyer took 44 s; why was not isolated. Files first and folders
second needs no such question. What holds it:

- `Tests/FbxMaterialsTests.cs`: the bound inside one wide folder (two plants caught: no stop inside a folder, a
  stop there not reported as a cut; a third, subfolders pushed after a stop, changes nothing a caller can see),
  one listing for three textures, the cut and its line, `os.walk`'s order with the first file of a name kept, folders ordered without regard to case (`B` and `a`), and a stopped search of
  the first folder not taken up again in the second. `Tests/FbxConvertTests.cs`, one test: the WARNING in the door's
  report and the MISSING row. Eight plants were each caught: no shared listing, the budget ignored, subdirectories
  walked last-first, a later twin replacing the first file, a cut not named, no warning in the report, the folders
  sorted by ordinal, no stop after a cut.
- `tools/fbx_model_drill.sh` asks the reader first (`--search-cut`) and does not send such a file to Blender: its row
  is a SKIP that says NOT DRILLED, and the PASS line counts it apart from the files left by name. Without that the
  drill, and the push gate with it, would stand in Blender's walk. The question answers every file (CUT, CLEAR or
  UNREAD) and closes with the count; the script reads its exit status and both counts, so an answer that did not
  run is a FAIL at once and not Blender's walk until the step limit.
- **Not held to Blender:** the model of a file with a cut search. Blender's result for it costs hours and depends on
  what else is on the drive.
- **The Vehicle Lab's refusal** (`HafModelLoader.BlenderSearchRefusal`) stands before every start of Blender's probe,
  also with an `.obj` or `.blend` as the other model. The loader keeps the last read's answer with the file's size
  and write time and reads again when either changed. `Tests/HafModelLoaderTests.cs` holds the answer, the notice,
  the re-read and both texts on two fixtures (`search_cut.fbx`, `search_cut_leave.fbx`); three plants were caught (a
  changed file keeping its answer, every question read again, the door advised for a file the door refuses).
- **Not covered:** the Model Factory, the rig route and the deploy route still hand such an `.fbx` to Blender when
  the reader leaves it by name (animated, skinned, a named limit). The Lab's window itself is compile-checked, not
  drilled on screen. A texture that appears on disk without the `.fbx` changing is seen by the next read, not by
  the remembered answer.

**A colour texture the FBX does not name, and the question at the first conversion (2026-12-29, the Sd.Kfz. 251).**
The door (`editor/FbxConvert.cs`) gives a material without a colour texture the picture named like its other
textures, and asks for the texture folder at the first conversion when a colour is still unknown. Neither is held to
Blender: Blender shows such a material in its flat colour, and the reader's model still does. The rule is the door's
own, so its tests are its only gate.
- **`Tests/FbxConvertTests.cs`, thirty-eight cases (49 to 87):** the picture found and used, with nothing kept in the
  sidecar; None and a pick over it; twenty-two names for the colour word; which picture belongs to a set (the map word
  after the shared name, another slot's picture never taken, a name a path cannot hold, two sets that are not told
  apart, the same name in two folders); a damaged picture found (the conversion goes on and the row says why); a
  colour under the FBX's opacity picture, found, picked and picked for a part, and a found picture's own alpha left
  out; None on such a material and on one part of it; a colour of another size, a 16-bit PNG and a JPEG (not used,
  by name; a pick says what is lost and the report carries the line); the question asked once, before anything is
  written, and not for a known colour, a second conversion, handed-in picks or kept picks; the folder search for a
  colourless material, alone and beside a missing texture, with a name a path cannot hold and with a damaged twin
  in the folder next door; a kept pick gone stale on a found row (the found picture stays on); a 16-bit PNG with
  an alpha channel (it replaces the opacity, with a WARNING); a part's colour under the opacity after its
  material's row lost it; a size and a UDIM tile at the end of a name, and which of several is taken; a texture
  folder over a found colour (replaced), over a pick and None (kept), with the same file, with nothing and with two
  not told apart; a folder's picture that cannot go under the opacity.
- **Thirty plants, each caught by a named test, and fourteen more for the review of the open pull request (below).** The first run of twenty-one left two alive (the separator after
  the shared name, and another slot's picture taken as the colour): the map-word rule hid both. Each has a case of
  its own now. The others: the factor not turned white; the question asked with a copy present; a damaged found
  picture failing the conversion; the opacity check left out; the alpha not copied; two sets not refused; a noted
  row asked for a folder; the extension ranked before the colour word; None not refusing the found picture; any
  next word taken as a map word; a short map word taken as a prefix; two folders not refused; a found picture's
  alpha kept; None taking the opacity out; the warning missing from the report; a 16-bit PNG taken to have an
  alpha; a name read through `System.IO.Path` (in the read and in the folder search); a row without its list of
  names; a part's None keeping the white factor; a stale kept pick leaving a found row flat; an unreadable alpha
  channel not said; a part left opaque; a single letter taken as a map word anywhere; two spellings in one folder
  refused; a damaged twin refused as a tie; an unclear row left out of the folder search; a damaged found picture
  said twice.
- **Two independent reviews** (one reviewer each, on the built test assembly in a scratch folder): the first, before
  the push, found nine defects in the first commit; the second, of the fix commit, found eight more. The root
  `CHANGELOG.md` lists both. Each fixed one has a test above, except the drive-root listing (read, not run: no
  fixture writes to a drive's root) and the dialog's wording and order (`FbxDoor.ShortReport`, compile-checked).
- **A third review, by the author on the open pull request,** ran the folder search on the real half-track: with
  every colour found in `Texture`, **Texture folder…** on `4K Texture` answered "no texture is missing" and changed
  nothing; and four usual names (`Hull_BaseColor_4K`, `hull_diff_4k`, `T_Tank_BC`/`_D`, `Hull_BaseColor.1001`) were
  not recognised, so the question could not be answered with the right folder. Both are fixed in the fourth commit.
  Its plants: found rows left out of the search; a pick, and a None, replaced; the opacity size not compared, and
  the reason not said; the same file taken as a pick; a tile not compared; the texture's own tile, its own size, and
  the largest size not preferred; a size not set aside in the texture's name; a short code read across a separator;
  two sizes stripped; a number past 1099 taken as a tile. The own-tile plant passed the first run (the path's order
  gave the same file) and has a case of its own now.
- The follow-up review brought `FbxConvertTests` to 90 cases. It added coverage for `Roof_Metal_Normal` matching its own set, unreadable candidates hiding
  valid colour maps, preserving opacity when a discovered TGA changes size, and withholding inferred colours
  when the selected folder exceeds the search limit. It also checks the first-conversion prompt after a stale pick
  or an ambiguous search, two materials sharing a texture found in the selected folder, and keeping the FBX's
  opacity for a colour inferred from a folder after reopening the model. A material that refers to multiple UDIM
  tiles can still use an untiled colour and requires a manual pick to select one tile.
- **On the real file** (`D:\3DModels\HalftrackTransport\Sd.kfz. 251 FBX.fbx`, a one-off run outside Unity through
  the test assembly, not in the gate): three of three colour pictures found; the decal's picture is
  `Decal_Base_color.png` with `Decal_Opacity.png` as its alpha, equal in every decoded pixel; a second conversion
  leaves the copy untouched.
- **Not covered:** the dialog itself (`FbxDoor.AskFolder`), the short report and the rows' drawing are
  compile-checked (`tools/editor_compile_check.sh`), not run on screen. The cap of 20,000 files in one folder
  (`MaxBesideFiles`) and a TGA as the colour under an opacity picture have no fixture. No Workshop golden holds a
  converted `.fbx` with a found colour.

**A repeated edge under custom normals (2026-11-28, the SchnellBoat's deck).** Blender 5.1's `mesh.validate`
(`mesh_validate.cc`) repairs a corner's edge with its index among the unique edges, then maps every corner's edge through
the old-to-new table again, so a corner past the first removed edge is left one too low. Modelled, that matched Blender's
post-import corner edges on 16,441 of 16,444 corners; the other 3 read a table entry Blender never set. The import is
consistent with itself, and the reader equals it. But the glTF exporter validates again and moves the sharp edges
`normals_split_custom_set` added (931 of 3,648 on that deck), so its normals and vertices differ (8,734 vs 8,732). The
reader names such a mesh (`Scene.ImportOnly`): the drill shows a SKIP, and only the Cutter's door takes the import's state.
The fixture `edges_duplicate_custom_normals_fallback` is a named SKIP. With the rule planted away, Blender's export of it
differs (24 vs 22 vertices). `cube_edges` (a repeated edge whose custom normals add no sharp edge) still PASSes. Test:
`FbxModelTests.A_repeated_edge_under_custom_normals_that_add_sharp_edges_is_named_import_only`.

**The PR #328 review (2026-11-28)** found two gaps in that rule, both measured against Blender:
- **The file's own hard edges count too.** With ByEdge smoothing on the top ring of a cube, normals that split exactly
  there, and a repeated edge, Blender's export differs (a normal of -0.5773836 against -0.5772836), although the custom
  normals add no sharp edge. Fixture `edges_duplicate_byedge_fallback` is now a named SKIP; `edges_byedge_split`, the same
  cube without the repeat, PASSes.
- **A face edge missing from the list** makes validate rebuild every corner's edge (`mesh_calc_edges`), so nothing shifts
  and the mesh is not flagged. That is why `cube_edges` stays a PASS.

The same review moved the TGA refusals the drill never measured (16-bit grey, 8-bit true colour, 16-bit indices, a colour
map past the file, the size limit) from "Blender holds no pixels" to a named fallback. The door got four changes: a kept
pick that went stale is ignored rather than fatal; None on a missing texture shows the FBX colour; a texture the reader
cannot write is left out with an UNSUPPORTED row; a sidecar that cannot be written no longer reports the conversion as
failed. Eight tests pin these (`FbxConvertTests`, `FbxModelTests`), and four plants were each caught.
Review fixtures also hold corrupted PNGs and a JPEG frame without scan data to Blender's placeholders, including packed
Content over a loaded file and a missing metallic image's white fill. A missing IEND and excess decompressed PNG data
remain accepted as Blender accepts them. Decoder tests reject overflowing chunk/dimension claims, invalid filters and
checksums, and verify bounded allocation for both excessive compressed output and a huge header with too few scanlines.
A cached-image fixture verifies that the custom-property pass is skipped only on a cache hit.
The Blender exporter observer also writes `.images.json` beside each GLB: actual composition decisions bound to each
image's name, MIME type and SHA-256. The comparator requires this evidence; it cannot infer pass-through from matching
bytes in an unrelated unused image. A dedicated fixture holds that case, and the drill rejects eleven damaged/missing
evidence records through the actual compiled comparator before accepting the intact record again.

Sub-step 6c (2026-11-02) adds the armatures, bones, skins and colour layers: `editor/FbxArmature.cs` ports the importer's
helper-node passes (a Null or Root with bone children becomes the armature, any other parent of bones gets an "Armature"
inserted, a non-bone with bones below becomes a fake bone with a data helper of its own; bind matrices from every BindPose
and from the clusters' TransformLink, made local; the meshes an armature's bones drive moved under it; edit bones built
depth first from `parent_bone_matrix @ bind.normalized()` through ED_armature_ebone_from_mat4 - the head, the tail along the
matrix's Y column at the mean distance of the bone children with Blender's 0.01 floor, the roll as mat3_vec_to_roll's
full twist (quat_split_swing_and_twist returns twice the half angle: the one bone of the Ehrhardt that turned on it found
the first port's omission) - and bone.matrix_local through VehicleProbe.RestFromEditBones; objects under bones parented
to the armature with the bone's tail correction; a skinned mesh's matrix_parent_inverse from the cluster's and the
armature's bind matrices under the global matrix; vertex groups per bone in bone order, weights REPLACE and clamped, an
index outside the mesh ignored - both measured) and the exporter's writing of them (joints after their children, an
object under a bone against its joint under the rest-position rule, the skin per armature with its inverse bind matrices
column by column, the neutral bone, unused skins last, skinned positions, normals, joints and weights through
`BlenderExport.MeshPrimitives` with a Skin). Colour layers read as BYTE_COLOR corner attributes (round_fl_to_uchar_clamp
of the float times 255; an AllSame layer or a ByVertice Direct layer with an index array stops Blender's import, declined)
and written through the exporter's colour plan (a forced COLOR_0 beside materials, the active layer with alpha for a
material-less slot, every layer as normalized shorts). The drill now compares every node's skin, every skin's name, joints
and inverse bind matrices as bits, every primitive's joints, weights and colour sets. The Ehrhardt (an armature of 14 bones,
a skin of 51,393 vertices with two bones at most, two colour sets) and five scenes (a Null turned armature with every weight
shape - five bones on a vertex, a tiny weight, a weight of 1.5, an index past the mesh and a negative one - and a neutral
bone, an inserted armature with twin and empty bone names and bind poses from a Pose, a cluster and none, objects under
bones with a fake bone, a bone of 1/128 (under the 0.01 length floor), a second root bone and an unused armature, rotated
and scaled bones with a PreRotation, colour layers under every mapping beside a material-less slot) are identical; two
scenes are named fallbacks (an object under a posed bone - the pose evaluation is 6d's -, an AllSame colour layer carrying
an index). Fourteen planted deviations (the half twist not doubled, the bind matrix not normalized, no minimum bone length,
the parent's bone size ignored, the mesh not moved under the armature, the parent inverse left identity, a second cluster
adding its weight instead of replacing, a cluster's TransformLink not the bind, the neutral bone omitted, joints normalized
and snapped like objects, the unused skin omitted, the root bones reversed, colour bytes truncated, the colour default not
255) each failed the comparison - three of them only after the scenes grew the shape they bend (a plant no fixture sees is
a fixture gap, not a pass), and two first plants were equivalent mutations (the exporter clamps weights as mesh.validate()
does; a material-less slot takes layer 0 with alpha whether named active or not) and were replaced. 15 test cases cover
Blender's answers and the named reader limits. Eight review fixtures also cover ignored ByPolygon colour mappings,
colour data compacted with removed faces, shared skinned geometry, several meshes moving under one armature and
int32/double PoseNode identifiers (Blender requires int64). The shared/multiple-mesh limits are enforced in `FbxArmature`,
before a partially built skin can omit a later mesh's neutral joint; these fixtures require named fallbacks.
Quiet normal mapping probes suppress ordinary unsupported-mapping notes, while fatal AllSame/ByVertice index-array
assertions still decline the file, as Blender does; two fixtures and tests hold that distinction.

Sub-step 6d (2026-11-02) adds the animation: `editor/FbxActions.cs` ports the importer's animation block (the frame rate
from TimeMode with RenderSettings RNA clamps on fps and fps_base, the ktime from the version and a 1004 header's TCDefinition; stacks, layers, curve nodes and curves through
their links, the first curve per channel; per animated object or bone one action named "<object>|<stack>" or with the
layer, the first assigned; each transformation curve read - strictly increasing times, else the invalid-curve path -, the
curves' times combined with np.interp in float64 and the static value before a curve's first key, then per time the local
matrix as _blen_read_object_transform_do_anim builds it from float32 mathutils products, decomposed, a bone's quaternion
flipped against the frame before, an object's turned into an XYZ Euler compatible with the frame before; the keys LINEAR at
t * fps / ktime + 1 as float32) and the exporter's sampling (export.py's frame 0 for every node's static transform, the
pose evaluated there - the posed-bone case 6c left by name now compares; the actions of an object sorted by their
lower-cased names, a lone armature taking every bone action; the range int() of the action's frame range; the sampling
cache: the first (object, action) sampled fills it for every object in the scene's state of that moment, the active actions
hit it afterwards, another action of an object is recomputed for that object alone after reset_bone_matrix; per frame every
object's matrix against its parent's - a bone parent's pose through the armature - and every bone's against its parent's
pose and its rest; the keep of constant channels, STEP for two equal samples, the values through transform and swizzle_yup,
the times over fps * fps_base) with the importer's `use_connect` (build_skeleton child_connect: a child whose head sits on
the parent's tail within similar_values_iter has its head snapped there and its location ignored by BKE_pchan_to_mat4 -
found by the robo1A, whose Blender-exported chain connects) and an unused skin's inverse bind matrices gathered after the
animations from the scene the sampler left (tree.py get_unused_skins). The drill compares every animation's name and
order, every channel's node, path and interpolation, every sampler's times and values as bits. The robo1A (an armature of
31 bones under a keyed empty, 3 actions of 195 channels, its skin unused) and twenty-one scenes (objects keyed on every
property with curves of different times, a rotation past 180 degrees, a constant channel, a single key, one curve node on
two models; bones keyed beside a posed one, an empty under a keyed bone, the armature object keyed, meshes under the
armature keyed - skipped as Blender skips them; two stacks on one armature, two layers in a stack; 30 fps, 29.97 fps, a
custom rate; a 7700 file under both ktimes; unsorted and fractional keys; a connected chain static and keyed; the armature
keyed in the stack that sorts last; an unused skin under a keyed empty; low and high custom frame rates and the fps_base clamp; invalid-curve float32 cancellation) are identical; five scenes are named fallbacks (a
stack without its AnimStack class, a curve without keys, and NaN, infinite or overflowing frame rates). Nineteen planted deviations (the frames not offset by one, the fps not rounded, fps_base ignored, TCDefinition ignored,
np.interp's left value the first key's, degrees to radians in double for a lone curve, the quaternion's sign never
flipped, the Euler not made compatible, unsorted times merely sorted, a bone's bind matrix not taken out, the actions
not sorted by name, a switched armature not reset, every action recomputed without the first fill, a constant channel
keeping every sample, two equal samples LINEAR, object values not swizzled, a connected bone keeping its location, no
bone connected, an unused skin from frame 0, the rest rule with the rest pose) each failed the comparison - three of them
only after the scenes grew the shape they bend (a scale key differing from the static value, a bone rotation past 180
degrees between keys, the bind matrix of a keyed bone), and one first plant (the identity pre-matrix always multiplied)
was an equivalent mutation and was replaced. 15 test cases hold Blender's answers and its mathutils and NumPy measurements. Review regressions include the
float32 subtraction before invalid-curve interpolation (a repaired value of 8 rather than 9.25), RenderSettings RNA
clamps (fps 1..32767, fps_base 1e-5..1e6), and named declines for frame rates Blender cannot assign.

Sub-step 6e (2026-11-02) wires the reader in: `editor/HafModelLoader.cs` is the one loader of a model source for every
in-process port - a `.glb`/`.gltf` through GlbReader, an `.fbx` through FbxImport + FbxModel -, and an `.fbx` the FBX
reader leaves by name comes back as the port's "use Blender" reason (an expected fallback for the vehicle acceptance:
`BlenderVehicleRigInProcess.ExpectedFallback`), so the deploy conversion, the rig slim, the Vehicle Lab's probe and
Generate, the clip range picker, the Model Reader, the Factory's in-process prep and its static bake (the reader's model as
a GLB through the same conversion as a `.glb`; Unity's FBX importer for a file the reader leaves) read an `.fbx` as they
read a `.glb`. The Bake Tests rows that hold the ports to Blender take `.fbx` sources: the probe preview row against the
Blender preview FBX of that source, the rig-slim row with Blender's script run on Blender's own GLB export of the `.fbx`
(`Tools/fbx_export.py`) - the convention the native model is held to; `rig_anim.py`'s direct FBX import builds a rig of
another convention, which is why the rig route acceptance row stays on `.glb`/`.gltf` entries. The parity drills keep an
`.fbx` recipe or registry source LEFT by name until their oracle runs on Blender's own GLB export of it (step 6f). 9 test
cases hold the loader's routing, actual static and skinned/animated FBX files, and expected-fallback rules.

**The skin math (2026-11-03, `editor/SkinAdjust.cs`, 4 test cases in `SkinAdjustTests`):** the plugin's AdjustSkin order
(gamma, then the pull toward each pixel's luminance, then the per-channel tint, clamped), shared by the Retexture window's
live preview and the Animation Lab's `Skin` preview toggle. Held: unchanged adjustments leave every byte and the alpha
alone, full desaturate gives the luminance, tints add and clamp, the gamma LUT's ends and a mid value, the brightness
clamp to 0.2..4, and the three steps in order on the mech entry's values (1.5, 0.85, +50/+50/0).

**Animation Lab previews in Unity:** `bash tools/animationlab_unity_drill.sh` creates a fresh temporary Unity project,
compiles the real editor sources and exercises both preview loaders. No Blender or user project is used. Its 43 checks
cover valid atlas clones, different bind poses/weights/vertices/topology, missing weights, nonfinite bind poses, a
valid candidate after an equally-sized incompatible one, and the shape every real multi-material clone has: a two-submesh
rig whose clone is the submeshes MERGED into one in order (worn), against the same triangles merged in another order
(skipped). That pair was added after the review's submesh-by-submesh check rejected 4 of 4 real entries' clones in a fresh
project (AssaultInfantry, OrganGun, UniversalTanks, Zeppelin - 2026-11-03), a shape the single-submesh cases could not
see. Each playing renderer must have one material slot per selected submesh, including after accepting a merged clone
or rejecting an incompatible one. A further fixture calls the actual `BuildMultiAtlasAndRemap` writer, samples both
material islands' colours in the returned atlas, persists its merged clone and loads it through both preview paths.
This keeps the positive control tied to the Factory's output: restoring the old submesh-count rule in a private
compilation fails five checks, including both loaders with the actual writer's clone. The material-slot regression failed before its fix;
four isolated real-entry probes also reproduced the mismatch (2/3/100/2 material slots for one submesh), and now
use one material each. They also hold the shared material alive across skin refresh,
restore the atlas on a locked PNG, retry after it becomes readable, and retain the rest preview's missing-skin note.
The Color32 adapter is compared to the pure transform, and 381 brightness values to Unity's runtime gamma math.
PR #248's initial reproduction failed nine checks before its review fixes; the complete set passes afterward. Missing Unity
is an explicit SKIP (exit 3), never preview validation.

**Bake commit and the preview clone set in Unity:** `bash tools/bake_commit_unity_drill.sh` runs the production
`Transact` against real files in a fresh temporary Unity project (snapshot, refused and unsettled commits, locks,
cancellation) and, since 2026-11-05, the preview-prefab step itself: two stale `<name>_PreviewMesh*.asset` clones are
planted and the single-material animated route must leave the set empty while still writing `_Preview.prefab`; then
three are planted and the multi-material route must leave exactly its own clone. The first of those rows fails on the
baker before the fix, which swept the set only on the multi-material branch. Not in the push gate (a Unity boot per run);
run it for any change to `GeneratePreviewPrefab`, `LoadPreviewSubstitutes` or `Transact`.

Review of 6e keeps skinned or animated FBX sources (including a second model) on the Vehicle Lab's named Blender
fallback: a direct FBX import and its glTF round trip do not give the same vehicle pose. A generated skinned fixture
measures centre X 0.0309 directly in Blender versus 0.0305 through the glTF model. Static FBX remains native. The preview
acceptance reports a named FBX decline as a SKIP. The Factory's animated multi-material extraction now includes FBX,
using a temporary native GLB or Blender's export for a named reader limit. FBX reader revisions invalidate the relevant
static extraction and material stamps, and rig/deploy cache keys; previous extension-based rig fallbacks retry. Temporary
FBX GLBs have unique names and are cleaned up after conversion. Cancellation from the FBX oracle export propagates.

Sub-step 6f (2026-11-02) puts the parity drills on `.fbx` sources. The C# side of the vehicle probe drill, the vehicle_rig
drill and the rig_anim drill reads an `.fbx` recipe or registry source exactly as the Lab and the Factory read it (the vehicle_rig
drill's Blender side has imported the `.fbx` itself since 2026-12-09 - see the direct-import paragraph below; the rest of this
paragraph holds for the probe and rig_anim drills)
(`HafModelLoader.ReadForVehicle` for the probe and vehicle_rig - a skinned or animated `.fbx`, or one the reader leaves by
name, is LEFT by name, as the Lab leaves it to its Blender route; `HafModelLoader.Read` for rig_anim); Blender's side runs
its script on Blender's OWN GLB export of the file (`tools/blender_oracle.sh: oracle_fbx_glb`, through `Tools/fbx_export.py`
under the recorded oracle like every other Blender run), the convention the native model is held to by the FBX model drill,
so the comparison judges the port and not Blender's two importers. The shards and the probe's sample carry the converted
path, the jobs file and the C# side the `.fbx`; `recipe_check.py` judges `.fbx` recipes and notes a left one. Today's
populations: the Bradley recipe (static, probed and rigged in C#), the Ehrhardt recipe (a skinned FBX: LEFT by name on both
vehicle drills), the light assault mech's registry entry (skinned and animated: stage 1 compares from FBX, then stage 2
hits the named shared bone-hung mesh limit; later stages/export are not claimed). An `.obj`/`.blend` source stays LEFT by name.

**The vehicle_rig drill's `.fbx` oracle is the direct import (2026-12-09).** The user's Bake Tests run failed the Generate
backend acceptance on Bredley_Low, the one static `.fbx` recipe the C# took: the C# read the `.fbx` as the glTF round trip
(vertices split at every UV and normal seam, quads triangulated, two edge-only curves turned into empty nodes) while
`vehicle_rig.py` imports the file itself (control points welded, polygons kept). The tread then subdivided 2,508 vertices
against 1,320 and the export held 53,007 triangles against 35,039; the vehicle_rig drill passed because its Blender side ran on
the round trip too (6f above). Now the drill's Blender side runs the script on the `.fbx` itself, and the C# builds the direct
import's scene from `FbxImport.Scene` (`editor/BlenderVehicleRig.FbxDirect.cs`): objects linked to the collection after their
children (post-order, as `build_hierarchy` links them), XYZ Euler rotation (a `matrix_world` written back goes through an Euler),
each mesh as control points and polygons with the file's edges after `mesh.validate`, corner UVs, colours and custom normals,
and `sharp_edge` wherever the smoothing layer or `normals_split_custom_set` wrote it (also on an edge-only mesh). The join takes
polygons. The export takes the materials of Blender's glTF export of the same import (`FbxModel`) with their image names as
written (a composite's `X.png-Y.png`). Measured: Bredley_Low equal to Blender's direct import at all five stages, GLB byte-identical
but for the two metallic-roughness images the FBX reader composes (another PNG encoder; equal by every pixel, as the drill and now
the Unity acceptance judge them). The Bake Tests' backend acceptance confirmed it on 2026-12-21 (`a97bb216`: "Bredley_Low:
backend outputs match", the first Blender golden captured). A mirrored object's flip at `transform_apply` walks polygons (each face keeps its first corner, the rest
reversed). Left by name: an armature, an object on a bone, a parent inverse, a hidden node, a single mesh of polygons that the
loose-part split would cut, meshes with conflicting UV layer names or order (the C# join tracks UVs by ordinal, while Blender
joins them by name), a mesh whose edges `mesh_calc_edges` makes (no Edges list, or one lacking a face edge), brightness, a
second model when either model is an `.fbx`, and at stage 5 the Two-sided pass, the winding flip and the part shell of a polygon part. Only
Bredley_Low takes this route among the saved recipes: the split, the flip, orientation and placements through the Euler
`SetWorld`, a shared mesh with object-level slots and nested empties hold no drilled population yet (review of #355).
`VehicleRigFbxDirectTests` covers the named UV-layout refusal (including reordered layers), supported matching prefixes,
post-order linking, polygon corner data and sharp edges through loose separation (one connected part and multiple loose
parts). Marked sharp edges survive the edit-mode round trip, bound the custom-normal fans and follow reordered edges in
copied parts; only an all-false sharp-edge attribute is dropped. A Blender 5.1 FBX export/import/join reproduction confirms that `HullUV` and
`TrimUV` on separate meshes become two layers; the two refusal tests fail without the guard.

**What a rig_anim drill PASS on an `.fbx` job does and does not say (2026-11-03, the light assault mech's first GLB-route
bake).** The drill's Blender side runs the script on Blender's own GLB export of the `.fbx`; the Factory's FBX route runs
the script on the `.fbx` directly. A PASS holds the port equal to the round trip, not to the FBX route. Measured on the
mech (`blender_riganim_dump.py` on the `.fbx` against the Factory's in-process call on the same file): the direct import
keeps 9 material slots and a placeholder image for the texture the file names by a path that is not there, the round trip
8 slots and no image; the direct scene's placement lifts the model 0.04, the round trip's 1.63 (its "grounding lifted this
model by 34.6%" warning); the exported root bone rests at 0.38 against 1.6 and the round trip's mesh is 4.3x its bones -
the GLB route baked scattered pieces where the FBX route bakes the mech, and the drill, its export rows equal, could not
see it. So the rig route now has the vehicle route's limit: `HafModelLoader.ReadForRig` leaves a skinned or animated
`.fbx` to the FBX route by name (`FbxRigLeavePrefix`, an expected fallback for the Factory's route bookkeeping, the
in-process cache revision bumped so an earlier GLB-route slim of such a file is made again on the FBX route); a static
`.fbx` is read as before. The deploy conversion (`BlenderDeployInProcess`; deploy_convert.py imports an `.fbx` directly
too) takes the same leave, its cache revision moved with it. The drill keeps comparing the stages and the export of `.fbx` jobs through `HafModelLoader.Read`
(the reader's own parity with the round trip, which the FBX model drill holds); the Factory does not take that route for a
rig until the drill's route row holds the direct import and the round trip equal for the file. That row exists since
2026-11-06 (step 6g, `tools/riganim-drill/route_rows.py`, thirteen regression checks in `test_route_rows.py`): Blender runs
`blender_riganim_dump.py` once more on every `.fbx` job with the `.fbx` itself as the input, and the comparison holds
the script's stage 4 and export rows on the two inputs against each other as multisets per row kind (LOG rows counted,
never in the verdict; stages 1-3 counted beside). A job the in-process wrapper leaves to the FBX route by name (its
INPROC line) may differ - the ROUTE lines are the measurement of why the leave stands - and an equal one is a NOTE
that the leave could be lifted for that file; a job the wrapper TAKES must be equal, or the drill FAILS. The direct
dump against itself must be EQUAL for every job (the comparison's own control). Review of PR #254 closes a false
equality: empty or early-exit dumps previously had no final rows to differ, and could recommend lifting the fallback.
Both sides now require four completed stages with scene rows and a successful GLB export. The direct dump also runs
through the existing C# structural validator against the requested jobs before comparison. Duplicate jobs (including
across round-trip shards), rows outside their block and malformed framing are errors, rather than overwritten or merged
evidence. The wrapper report parser preserves colons in job keys (`LEFT:...`), which the shell previously truncated.
The thirteen tests cover these failures as well as all verdicts, row multiplicity and unrelated stopped fixture jobs.
The mech, measured 2026-11-06: 3,863
rows of stage 4 and the export differ (every row kind: a different joined mesh - 9,967 vertices against 32,388, the
glTF exporter's split vertices -, every bone's rest, the pose bones, the actions' fcurves, and the exported channels:
STEP interpolation with 2 keys against LINEAR with 160), 5,271 at stages 1-3. Two unit tests hold the limit
(`HafModelLoaderTests`: the shape rule per extension/skin/animation, and the fixtures: static reads, skinned-animated
leaves before any stage runs - no file, no RIGANIM line).
The wrapper verdict is mandatory for a restricted FBX, not an optional acceptable outcome: a native write fails even
when its bytes equal the round-trip oracle. `RigInProcessResultCheck` derives the required reason from the source/model
policy and requires that exact reason, no output file, no script exit and no stage log; applying this guard to an allowed
source fails too. Eight unit cases cover these verdicts. A live mech mutation that bypasses `ReadForRig` passed the
original drill but is rejected by this check; the unmodified wrapper still passes with a named decline.

**The placement on a connected chain (parity mode, `bash tools/riganim_connected_drill.sh`, 2026-11-03):** Blender's
edit bones share a point between a connected child's head and its parent's tail, and rig_anim.py's placement moved
every head and tail by the delta - one move per name, so a connected chain stretched by one delta per link while the
mesh moved by one (the light assault mech's hanging legs; 19 of its 31 bones are connected by the FBX importer, and no
other animated recipe has a connected bone - all `.glb`, the glTF importer connects none). The rig drill cannot hold
this shape: its Blender side for an `.fbx` job is the glTF round trip, which strips the connection, and the C# port
holds its own points per bone. So `tools/riganim-drill/connected_placement_fixture.py` builds the shape - a three-bone
connected chain, a skinned mesh around it, both off the origin and above the ground so the placement must move them -
exports it as FBX and confirms the importer retained the connected chain. It runs `editor/Tools~/rig_anim.py` as the
Factory does, reads the slim FBX back and holds 14 checks: expected objects/bones, all three absolute heads and
lengths at the fixed clean-unit export scale, every parent and connected joint, finite geometry, and absolute mesh
bounds centred and grounded at the expected size. Leaf lengths compare to the imported input because FBX infers the
leaf's tail. Nothing derives the expected scale from an output bone. The original relative-only checks passed with
placement disabled or export scale doubled; both now fail. Every run also requires three planted regressions to be
rejected by the output checks: the old incremental bone loop, disabled placement and doubled export scale. A crash
or missing output does not count as a successful rejection. SKIP without Blender (exit 3) is a gate FAIL in parity
mode, like every parity drill.

Review regressions require a fresh nonempty FBX oracle GLB, retain nonzero Blender exit codes, and cover record/replay
with external FBX image dependencies (including a previously missing recursive basename match). Named-left probe files
and recipe jobs are removed before conversion; absent conversion mappings fail explicitly. A recipe-specific LEFT is
not compared against primary-only rows. The vehicle stage drill follows production's pre-import argument failures
(`int(inf)` of a flag-fold count), and carries a skinned FBX fixture under the frames-argument failure
(`DIES:1:fx_d_fbx_before_import`): the reader leaves a skinned, animated vehicle `.fbx` by name and Blender, importing
it, dies at `int(argv[7])` AFTER its import - production does the same - so its verdict is the named leave with the death
recorded, not an argument failure compared before the import (the review's wording, corrected 2026-11-02 after reading the
drill's own verdict row).

**Since 2026-10-11 the drills run concurrently, and since 2026-10-29 the source guards run on a lane beside them.**
The drills are independent (each works in its own temp directory and builds its own exe), so `check.sh` starts them
together (`run_bg`), each into its own log, and prints the logs in declaration order. Each worker records its elapsed
time and reports progress as soon as it finishes; the wall time is the longest step's. Measured on the deploy port's
branch: 870 s where the sequence took about 1,500. Until 2026-10-29 the source guards still ran in sequence BEFORE the
drills started - nine minutes of `check-member-shape.sh`, `drill-reader-gates.sh` and their kin on a tree of 340 C#
files - and the gate's wall was those nine plus the deploy drill's ten. The build, unit tests, and timed gate
regressions run first. This keeps the two-second subprocess controls clear of the Unity and native drills' startup
load on Windows. The other guards and small Python tests run in sequence on ONE background lane
(`run_lane` / `run_lane_go`, each step judged like a `run_bg` step) while the drills run at once. Each launch clears
its previous log/metadata first and fails if that cannot be done, so a later phase cannot reuse an earlier success.
Missing or unreadable queued commands fail their own step instead of replaying a preceding command. A lane, not a block:
the guards are shell scripts that fork for a living, and twenty-five such steps at once queued on Windows process
creation instead of overlapping (the member-shape gate took 544 s beside the others where it takes 99 s alone, and
the block outlasted the sequence it replaced). The two shape gates also stopped forking per file: `tools/shape-scan.pl`
runs their regexes over every file in one perl (member shape 99 s to under 5, parse shape 67 s to under 5,
and the reader-gate drill, which runs the member gate three times, 226 s to well under a minute). BOM-marked UTF-16
source is decoded before matching; unreadable or malformed source fails the scanner rather than disappearing from it. The reader-gate drill,
which plants a wrapper in `Patches/` and runs the catalog and member-shape gates against it, plants in a COPY of the
tree (`git ls-files` of the C# sources and `tools/` into its temp folder) so it runs beside the very gates it tests and
no gate ever sees its plant. Inside the deploy drill the ~160 single-job
tamper replays (one drill run per mutated dump) run eight at a time up front (`prerun_tampers`, `DEPLOY_PAR`), and
every loop requires an exact exit code from `$PAR/<dump name>.rc` plus its expected diagnostic. The fork-free status
reader removes only trailing LF; spaces, tabs, embedded lines and NUL cannot turn a malformed status into a valid code. Jobs and dump paths
are passed as NUL-delimited arguments, preserving spaces and quotes. `Tests/test_parallel_gate.py` runs 29 cases covering these
contracts, ordered output, failure propagation and delete-only pushes in both the hook and CI, without Unity or
Blender. Every gate step appends `HH:MM gate PASS/FAIL <step> (N s)` to
`PROGRESS.md` beside the worktrees (`HAF_PROGRESS` points it elsewhere; nothing fails on its absence), so a run can
be watched without asking. A push that only deletes refs (`git push origin --delete`) skips the gate: the hook reads
the refs on stdin and exits when every local sha is zero. Not done: skipping a drill whose inputs did not change.

The one guard CI cannot run is **`tools/editor_compile_check.sh`**: it needs a licensed Unity 2021.3.1f1 install
(`UnityEditor.dll`, the MonoBleedingEdge 4.7.1 profile, every `UnityEngine` module), none of which is
redistributable or present on a hosted runner. It stays in the hook, where the Unity install already is. So the
editor's compile check is the one check a `--no-verify` still gets past — worth knowing before you use one.

**`tools/registry_engine_drill.sh`** needs the same install. It runs the real `editor/SingleSourceRegistry.cs` (the
district, formation and sound registry engine) against real files on Unity's Mono, with tiny stand-ins for the few
Unity APIs it touches (`tools/registry-engine-drill/Stubs.cs`): one scenario per row of the engine's exit table — `{}`
and 0-byte sources, a hand-emptied source beside a full deploy, a lock versus corruption, a concurrent edit, a stale
snapshot, a failed deploy finished later, git recovery that must not touch the working copy.

**`tools/backup_dedup_drill.sh`** runs the real `editor/BackupDedup.cs` the same way over a scratch tree: identical bytes
hard-link, a file rewritten with new bytes under the same size *and* the same last-write time is copied ("unchanged" is
decided by content — PR #105), two snapshots of the same bytes sign the same, and a previous snapshot without a
content index links nothing.

**`tools/blender_exit_drill.sh`** runs the real Blender (newest install under Program Files; `BLENDER=<exe>` overrides; SKIP
when absent) with the head `BakerRules.BlenderScript` builds: a script that raises exits 1, without the flag it exits 0 (the
hole), a clean script exits 0, and the real `rig_anim.py` clears the previous run's role clip before touching the model
and fails the process on a missing input.

**`tools/glb_reader_drill.sh`** (2026-09-30, step 1 of replacing Blender) reads every `.glb` the modding project's registry
names with the real `editor/GlbReader.cs` on Unity's Mono, checks what a file cannot say about itself (skinned vertices weigh
to 1 over the skin's joints), and compares each file with Blender's *evaluated* import of the same file: the counts
(triangles, materials, images, joints) and, order-independent so vertex merging cannot move them, the world-space
bounding box, the total triangle area, the area-weighted centroid, the area-weighted sum of face normals (winding and
mirrored nodes), the bone names and each animation's span (earliest first key to latest last key over every channel —
what a Blender 5.1 slotted action spans) — through both transform chains, in Blender's Z-up frame.

**What else goes through both GLB drills** (the round-trip diversity PR, 2026-10-02 — every registry file is a Blender
or Sketchfab export, so a reader that only ever saw those had not met the rest of the specification):

- **The fixture library**, `tools/glb-reader-drill/fixtures.py`: twelve small, deterministic files, one per shape the
  registry lacks — normalized integer attributes (ushort UVs, ubyte colours and joints, ushort weights), an
  interleaved buffer view with accessors at byte offsets and `uint` indices sharing one view, every primitive mode
  (non-indexed triangles, strip, fan, lines, points), a `.gltf` with its `.bin`, a `.png` beside it and a data-URI
  image, CUBICSPLINE/STEP/LINEAR keys with three animations on one node (one unnamed), two scenes with the default
  the second plus an orphan node and a mirrored matrix child, material variety (MASK/BLEND, double-sided, textures on
  `TEXCOORD_1`, occlusion strength, normal scale, `KHR_materials_emissive_strength` / `specular` / `unlit`, a sampler
  with all four settings, a texture without one, two textures sharing an image, extras of every JSON type), eight
  influences over a joint chain with no inverse bind matrices and a skinned node under a translated parent, a
  72,541-vertex grid (`uint` indices), names (empty, duplicate, unicode, JSON escapes, a material no primitive
  uses), and two scenes with no default (the specification's "show nothing at load", kept absent on the round trip). Each goes through the reader against Blender, the writer round trip field by field, and Blender again.
- **The Khronos glTF-Sample-Assets** named in `samples.txt` — other exporters' output (Box, Duck, CesiumMan,
  BrainStem, InterpolationTest, NegativeScaleTest, Unicode❤♻Test, …) — once fetched with
  `python tools/glb-reader-drill/fetch_samples.py References/gltf-samples` (12 MB, git-ignored; the drills say when
  they are absent and run without them). A line may carry an **expectation**: a stage that must refuse the file by
  name — `SimpleSparseAccessor` (the reader: sparse), the two morph-target samples (the writer), `TextureTransformTest`
  (the source guard: a texture-info extension the model does not carry). The "no" cases drilled like the "yes" cases.
- What the diversity found, fixed on the way: the drill measured area for TRIANGLES only (strips and fans now unroll
  through `HafPrimitive.Triangles()`, one definition for the drill and the preview); a joint with no name is
  `Node_<index>` in Blender; Blender creates a material only when a primitive uses it and **invents one** for a
  `COLOR_0` primitive that has none (the C# line states that count as `blendermaterials`); Blender imports every
  node, other scenes' and orphans' too; Mono printed an emoji file name as `??` under the console code page.

The Blender comparison in the gate covers every fixture and sample (small) plus the registry's largest, smallest and
four animated files: 43 files; `FULL=1` for every file.

**`tools/vehicle_probe_drill.sh`** (2026-10-02, step 3: the Vehicle Lab's probe in C#) compiles
`editor/VehicleProbe.cs` and `editor/BlenderNames.cs` with Unity's Roslyn and probes, on Unity's Mono, every fixture,
every registry source, the Khronos samples **and the sources of the Lab's saved recipes** — the probe's real inputs,
the unreduced originals (925 MB, one of 398 MB). Then Blender runs the REAL probe (`vehicle_rig.py probe`, in one
process, posed at the first clip's start by its opt-in `posestart=1`) on a sample and the rows are compared per file:
the part **names** — the key every saved recipe holds — and their order, vertex counts, world boxes (tolerance
0.0002 + 2e-6 of the model's extent), **visibility verdicts** (since step 3b, 2026-10-02: exact — 10,498 parts, 1,171
of them interior, agree; two fixtures hold a part inside a closed box, a 1,681-vertex grid Blender separates from a
single mesh, and a triangle whose only escape is its file normal's direction), **inside-out verdicts** (since step 3c,
2026-10-02: exact — 14,020 of 14,023 parts on 119 files agree; the three that differ are skinned parts with zero-area triangles
whose normal is decided by the float32 ulp Blender's importer adds when it skins them, named in the Review Backlog;
the `insideout` fixture holds strips facing the axis and away, the same under a mirrored node and under a turned one, two
islands in one mesh, faces sharing only a vertex (two islands), a nonmanifold edge joining three faces (one island), a
collinear triangle and a skinned strip), dominant bones, the RIGBONE rows, and — since 2026-10-03 — each part's
**matrix_world bit for bit** (MATRIX rows: 14,003 of 14,023 on 119 files; the 20 meshes Blender parents to a bone were
counted in the PASS line, not held, until the bone chain reached the probe on 2026-11-08 - see below) and **vertex 0 of every part's position bit for
bit** (VERTEX rows: `matrix_world @ co` — the float32 matrix and the importer's numpy float32 skinning in one number;
the row's normalized world normal is counted, not held: Blender's two-short custom-normal pipeline is reproduced to
about 1e-5, not to the bit). The sample positions, the normal ray and the
ray cast are Blender's float32 arithmetic (`VehicleProbe.BlenderWorld.cs`, `VehicleProbe.BlenderSkin.cs`,
`VehicleProbe.CustomNormals.cs`, the ray test in `VehicleProbe.Visibility.cs`), proved by the Dragon's grazing rays: 12
verdicts off with the double chain, 0 with this; every inside-out verdict agrees (14,023); the Ehrhardt's spin output
keeps 6 visibility verdicts where Blender's binary contradicts its own box test (Review Backlog). The `custom_normals`
fixture holds a leaning and a flat quad whose vertex normals are read off Blender to the bit.
**The bone chain reaches the probe (2026-11-08).** A mesh node below a joint becomes, in Blender, an object parented to
the BONE, whose matrix_world is the armature's @ `ob_parbone` (the pose bone's matrix moved to its tail) @ its own
transform. The probe composed it as the plain node chain and the drill counted those rows without holding them; the
chain itself was already in C#, `VehicleProbe.BlenderWorldMatricesPosed`, which the rig_anim port is held to Blender by.
`VehicleProbe.BoneChain` now takes that function's matrix for every node below a bone - at the probe's reference pose,
the first clip at frame 0 with the NLA tracks dropped (`posestart=1`), through the deploy port's action import; at rest
when unposed - and derives the boxes' double matrix from it (`FromBlender`); every other node keeps its matrix bit for
bit as before. A mesh ON the joint node itself, the importer's `.mesh` child under the bone, stays counted: the rig_anim
port leaves it to Blender by name too. The rows say which: `bone` (held) or `under-bone` (counted), and the drill's PASS
line gives both numbers. `FULL=1` with live Blender: 171 files compared, 0 failed, **20 bone-hung parts held bit for bit**
(the dug-out canoe's 19 cloth and rope parts and the `export_skin_bonechild` fixture's lamp, which the drill had left out),
1 counted (`mesh_on_bone`'s turret, on its joint). The plant (the node chain back) fails it on the canoe's 19 matrices and
vertices and the fixture's box, matrix and vertex. The Lab's in-process probe followed: `InProcessFallbackReason` handed
any model with a bone-parented mesh to Blender; a mesh below a bone now stays in C# on a plain probe, while a mesh on a
joint node, a placement on such a model and a first clip the action import does not model still go to Blender. The same
`FULL=1` run on master confirmed what the backlog had not crossed out: all 14,023 inside-out verdicts agree, the three
skinned parts included (`VehicleProbe.BlenderSkin.cs`, 2026-10-03), and the Dragon's grazing rays read 0 off.
**The joint node's own mesh followed the same day.** `vnode.py` `fixup_multitype_nodes` moves a mesh off a joint onto a new
`<id>.mesh` vnode under the bone with `VNode()`'s default base transform, and `node.py` treats it as any object under a
bone: the bone child's `rotation_after`, moved back by the bone length (`ImportRig.JointMeshProperty`). Its matrix is the
armature's @ `ob_parbone(the joint's pose)` @ that, kept per joint (`JointMeshB`/`JointMeshD`) because the joint node's own
world entries feed the skinning. Only a joint WITHOUT a skin gets the split: `move_skinned_meshes` runs first and takes any
node with a skin off the joint, whatever its primitives carry. A placement on a split-off child detaches nothing, since
it has no children: a mesh on the armature node (`fixup_multitype_nodes` splits it the same way) and a skinned mesh (moved
whole only when it has no children, else split onto a `.skinned` child while the node keeps them). A joint's `.mesh`
child needed no rule: what hangs below a joint is never the joint's object child. Held by
the drill on two new fixtures and five new jobs: `mesh_on_bone_animated` (a mesh on an animated joint and one below it, the
first clip starting turned and shifted, a second clip that must not leak into frame 0), `mesh_on_bone_far` (the joint
turned, the turret 500 units out, a turned child on the armature node), a joint mesh merged as the second model, under an
orientation, and placed on the joint, on the armature node and on the animated joint. `FULL=1` live: **178 files, 0
failed, 30 bone-hung parts held, 0 counted**. Each fix has a plant that fails its own job: the child's matrix computed but
not used (`mesh_on_bone`), the joint's animation ignored (the animated fixture and the canoe), the detach not skipped (the
far fixture's placement: its Lamp's matrix after a wrong detach), the second model's target without the joint mesh (the
merge: its baked turret vertex). A first set of those jobs could not fail - near the origin a merge's bake rounds the bone
chain's few ulps away and `mesh_on_bone`'s armature node had no child to disturb - which is why the far fixture exists.
`VehicleProbeJointMeshTests` embeds the two fixtures' GLBs and holds the turret's and the barrel's MATRIX and VERTEX rows
to the ones Blender printed for them, as float32 bits (planted: the 4 turret rows fail, the 2 barrel rows do not). A clip
the action import does not model (CUBICSPLINE) leaves those parts counted and the model to Blender; a skin whose
primitives carry no joint weights - the reader accepts it, `move_skinned_meshes` moves it under the armature unskinned, and
nothing here models that - is counted wherever it hangs and sent to Blender by the Lab (unit tests on a joint and below a
bone). An independent review of the change (a reviewer given the code and the importer, not these conclusions) confirmed
the importer model and every matrix read, and found the last two: the unweighted skin below a bone was still held, and a
skinned part's placement still detached its node's children (`Placing_a_skinned_part_detaches_nothing`). Across the 72 real
sources (1.6 GB) no mesh sits on a joint and no skin lacks weights: the Lab moves no real model either way, and the probe's
time on the canoe is unchanged (11.7-12.7 ms). The rig_anim port followed the same day (the rig_anim drill, step (b):
a mesh on a joint node).
The comparator requires each part's MATRIX and VERTEX rows to agree on the bone flag and rejects duplicate diagnostic
rows on either side. A conflicting `under-bone` row previously exempted both diagnostics, even when the other row said
`bone`, so changed matrix and vertex values could pass and a part could count as both held and unheld. Overwriting a
duplicate row could leave the same exemption behind. `Tests/test_compare_vehicle_probe.py` covers those refusals,
valid held/count-only rows, and changed values on held bone-chain parts (10 cases).
**Since 2026-10-03 (step 3d) the drill also runs JOBS** — probes with the Lab's other inputs, a second model (`merge2=`),
per-part placements (`parttx=`) and an orientation (`proberot=`), from one JSON both sides read
(`tools/vehicle-probe-drill/probe_jobs.py`, `ProbeDrill.cs @jobs.json`, `blender_probe_many.py @jobs.json`): ten on
the `second_model_a/b/c`, `placement_nested`, `placement_split`, `placement_shear` and `insideout` fixtures (a turned second-model root
with a per-axis scale, a mirrored node, leaning normals, a skinned part, a bone shape, a clashing name, a single-mesh
second model's split, a first model's split beside a second model and both splitting at once, placements on a parent with children, on a loose
part, with a per-axis scale on a turned part, on a missing name, with a zero scale; the orientation about Z and about X),
and one per saved recipe that sets any of these, with the recipe's exact arguments formatted as the Lab formats them
(`Tests/test_probe_jobs.py` holds the formatting to the Lab's). Every job's MATRIX and VERTEX rows are held bit for bit
like a file's; `recipe_check.py` judges a recipe with inputs on its job's rows — its B_ parts and placed parts included.
**`tools/decimate_drill.sh`** (step 5 milestone a, 2026-10-03: the exact port of Blender's Decimate begins with the ORDER its
heap sees) compiles `editor/BlenderMesh.cs` with Unity's Roslyn and lays out every fixture, registry and recipe mesh as
Blender's importer and `mesh_calc_edges` do - each primitive's used indices ascending, the line primitives' pairs first in their
own orientation, then per face per corner the (previous, current) pair as (low, high), deduplicated in insertion order inside
1 bucket (under 1,000 faces) or 8 (the lower vertex index masked; the machine's thread count as a power of two, at most 8),
then validate's removals - and Blender imports a sample in one process and dumps `mesh.edges`; the lists are compared per
object, exact (hash of the whole list, counts, the first edges on a mismatch). `FULL=1` on 2026-10-03: 137 files, 6,912 mesh
objects, 21,137,582 edges equal. `BlenderMeshTests` hold each rule on a hand-made case.
Milestone (b), the same day, adds `editor/BMesh.cs` - Blender's BMesh kernel as far as the collapse walks it: the disk
cycle (a new edge is appended before the head; a removed head passes to its next), the radial cycle (the LATEST face's
loop is the head), LOOPS_OF_VERT (edge by edge around the disk from the head edge's loop at the vertex - or that loop's
NEXT, on another edge, when the head's loop sits at the far end - then along each radial cycle), the kills and splices
(the head, repeatedly), element numbers = creation order = `BM_ITER_MESH` order (creation after a kill is refused rather
than modelling the pool's free list). The same drill builds the BMesh of every object and holds every link list - per
vertex its edges and its loops, per edge its ends and its loops, per face its loops and vertices - to `bmesh.from_mesh`'s,
then on objects of at most 3,000 edges runs a scripted sequence of vertex kills, edge kills and vertex splices (a fixed
generator seeded per object, the same sequence on both sides; Blender's Python refuses a splice across a shared edge or
face, so the sequence kills the edge first, as the collapse does) and holds the lists after every step. Gate sample:
2,284 objects' links and 7,059 steps equal; `FULL=1` on 2026-10-05 (the population as it stood then): 110 files, 4,312
objects, 19,453,528 edges and 38,510 steps equal. `BMeshTests` walk each rule by hand.
Milestone (c) adds the collapse: `editor/BlenderDecimate.cs` (`BM_mesh_decimate_collapse` without symmetry, weights or
triangulation - the double quadrics, `BLI_heap` whose equal values pop last-inserted first, the costs and the topology
fallback, the degenerate checks, the collapse with its UV / colour / vertex-group blending), `editor/BlenderReduce.cs` (the
mesh as the importer stores it - the bind pose, the custom normals, sharp faces, material slots per material AND vertex
colour, UV layers with gaps filled (0, 1), colour layers per domain, vertex groups with the zero-sum rule - then the
modifier, then `modifier_apply`'s `merge_customdata`, which snaps a vertex's UVs within 12 ulps together) and
`editor/BlenderColor.cs` (Blender's SSE linear-to-sRGB with the `rsqrtps` table read off this machine's Zen 4; another
CPU keeps Blender for coloured meshes) and `editor/BlenderTrig.cs` (`cosf`/`sinf` as the 64-bit Windows C runtime computes
them - Blender's, and an ulp off the rounded double cosine on 1 float in 2,000, enough to reorder the heap among equal
costs). The same drill collapses every object of more than 3 faces at three ratios (1, a half, prep_model's ratio for a
third of the file) and compares positions, faces, UVs, custom normals, material and sharp flags, vertex groups and colour
bytes with Blender's own, exact. Its C# side runs as a 64-BIT process (the exe directly, on the .NET Framework: a 32-bit
process has no `cosf` to call), then once more on Unity's 32-bit Mono over the meshes without normals, because Mono
evaluates an uncast float product in double and only that run shows it. Gate sample: 141 reductions (42,208 faces)
equal, 102 of them under Mono too, in 15 s; `FULL=1` on 2026-10-05: 6,099 reductions of 19,194,169 faces on 110 files
equal, none declined, in 15 minutes (C# under 5 of them). The vehicle probe drill runs 64-bit for the same reason
(`PROBE_MONO=1` for the old way).
`BlenderDecimateTests` hold the heap order, the quadric, the stop count, the UV merge and the colour path (values from
real SSE on the same CPU); the `decimate_attrs` fixture carries the attribute combinations no population file has.
**`tools/prep_drill.sh`** (step 5 milestone d, 2026-10-05: the mesh as Blender's glTF EXPORTER writes it after the reduce,
`editor/BlenderExport.cs`) lets Blender run the REAL `editor/Tools~/prep_model.py` - by `runpy`, with the Factory's command
line - twice per file: with a target of a third of the file's triangles, and with a target of all of them (nothing
collapses; importer, apply and exporter still run). The C# side reduces every mesh object of the source at prep_model's
ratio (`BlenderReduce`), lays it out as the exporter does and holds each primitive to the one Blender wrote for the node of
the same name, bit for bit: the vertex count, positions, normals, every UV set, every colour set, the indices. The rules,
each read from `io_scene_gltf2/blender/exp/primitive_extract.py`: the exporter first runs `mesh.validate()`, which
removes the later of two faces on the same three vertices - the collapse leaves such twins where a small closed solid (a
bolt, a rivet) closes onto itself, and the normals of the faces that stay change with them; one "dot" per corner (vertex
number, normal, UVs, colours); the normal is `Mesh.corner_normals` (`VehicleProbe.BlenderCornerNormals`: by the mesh's normal domain) rounded
to 4 decimals in float32, renormalized, a zero made "up"; every -0.0 becomes 0.0; triangles are bucketed per material
slot and each bucket's unique dots are SORTED as raw 32-bit words (numpy sorts the records as strings: a negative float
comes after a positive one); the colour sets follow the first material slot in use - a material built with the vertex
colour gives COLOR_0 as linear RGB floats, a face without material ahead of it gives COLOR_0 with alpha, materials
without either give a forced COLOR_0 of 255s - and every further layer follows with alpha as normalized shorts. The C#
side prints which rules its compared objects exercised (`COVER` rows) and the script FAILS on a row at zero: three were
at zero on the first run (the forced set, alpha first, the zero normal) and the `export_layout` fixture now carries them.
The validate step was MISSING until the first `FULL=1` run: the gate sample was equal, five fused ships were not (a few
triangles too many, one normal made "up"), and the fixture's closed solids now hold it in the gate. The fixture's
triangle of no area could not tell "a zero normal is made up" from "an invalid space keeps the fan's normal" - its fan
points up anyway - so a fan whose angle-weighted normal runs along its own edge, +X, stands beside it (its own `COVER`
row): Blender's corner normal there is zero, and the rival rule, planted, fails the drill on that object alone.
It runs 64-bit like the decimate drill. A file `prep_model.py` itself fails on (several scenes: "not in View Layer")
passes only as that known failure. A SKINNED object (second part, 2026-10-06) hangs from its armature without a
transform of its own: its positions go through the armature's `matrix_world`, its normals through the armature's 3x3 times
the inverse transpose of `armature^-1 @ object` (the identity plus float noise - an ulp or two that shows), both by
numpy's float32 `matmul` (numpy reads a mathutils matrix as FLOAT32; the first version computed in double and the
turned, unevenly scaled armature of the `export_skin` fixture showed an ulp where the simpler rigs of the sample had
agreed); per vertex the groups over 0.0001 by weight (a stable sort), four kept, divided by their float32 sum; the joints
are the armature's bones depth-first (`BlenderNames.BoneNodesInOrder`), and a vertex left without a bone gets the
exporter's "neutral bone" - only a vertex whose weights do not sum to 1 reaches that, so the fixture for it,
`export_skin_badweights`, says so in its name and the reader drill's weight contract lets that name through. The neutral
bone is the ARMATURE's: Blender appends it to the shared skin when any mesh of that armature needs it, so a fully
weighted mesh beside the boneless one lists it too (review of PR #127; that fixture's second mesh, listed first). A coloured
material WITH alpha (third part, 2026-10-06): its set is written with alpha when the importer wired the vertex colour's
alpha into the material (`pbrMetallicRoughness.py` `base_color`), which it does for every alpha mode and cutoff except
OPAQUE (or no mode) and MASK at a cutoff of 0 or over 1 - so BLEND, MASK in (0, 1] and below 0, and a mode string the spec
does not know are wired (`BlenderExport.VertexAlphaWired`). The population has 48 such primitives, all BLEND and one of
them textured; the `export_layout` fixture carries the rest: MASK at 0.5, 0, 1.5, 1.0, without a cutoff and at -0.5, "Blend",
the wiring through a base colour texture, unlit BLEND and MASK, and a BLEND solid that loses a twin face (its slots' alpha
modes must survive validate's rebuild - they did not, in the first version: the review of PR #128 found it, and the rule
above, which the first version had as "BLEND, or MASK in (0, 1]"). The cutoff is kept as the JSON DOUBLE through the model (the review's
fixtures: MASK at 1.00000001 and at 1e-50, which float32 would put on the wrong side), so a boundary is decided as the
importer decides it. Base colour factors also retain JSON double precision: a non-unit alpha such as `0.99999999`
creates a factor node whose float32 value rounds to 1, so the exporter detects OPAQUE and writes RGB. Exactly 1
creates no factor node and keeps RGBA; MASK's clip nodes also keep RGBA. The regression fixture exercises plain,
textured, unlit and specular-glossiness materials, with coverage required for both sides of the near-one decision.
Specular-glossiness uses its diffuse alpha factor; unlit takes precedence and uses the core base colour factor.
Not probed: `KHR_animation_pointer` (an animated cutoff keeps the socket). Nothing is
declined any more. Gate sample: 50 runs on 25 files, 154 object runs (219 primitives, 31,884 vertices) equal, in 10 s;
`FULL=1` on 2026-10-06 (late, with the Espana just fused and rigged - 1.1 million triangles over 3,500 objects): 154 runs on
77 files, 11,344 object runs (12,505 primitives, 17,449,348 vertices) equal, 0 declined - 534 of them skinned, 166 under an
armature not at the identity, 132 with a wired alpha, 29 with twin faces removed, 42 with a zero normal on a fan that points
elsewhere; Blender needed an hour for it, the C# side a few minutes. `BlenderExportTests` hold each rule alone, the rounding and the short quantizing against
values numpy gave, the skinned arithmetic against matrices and results read off Blender; thirty planted defects, one
per rule, each failed them but one that changes nothing (`<` for `<=` at the weight threshold: no float32 equals 0.0001);
sixteen planted under the drill each failed it on the fixture built for that rule. Three planted defects cannot fail the
drill, because no imported file reaches them, and are held by the unit tests alone: that equivalent threshold, validate's
clamp of a weight outside 0..1, and a vertex group whose bone is no joint.
**The written file's structure** (milestone d, part 4a, 2026-10-07: `editor/BlenderExportTree.cs`, judged by a structure
stage of the same drill): which nodes Blender's exporter writes, in which order, under which parent, with which transform,
and which materials in which order - what the Factory's converter walks. Measured first (an `order_try` file of roots and
children named to tell the rules apart, the fixtures' outputs dumped), then read in `tree.py`, `nodes.py` and
`exporter.py`: the scene's root objects in creation order; an object's children by name as `bpy.data.objects` sorts them
(`BLI_strcasecmp`: signed bytes after an ASCII tolower - "a10" before "a9", a non-ASCII byte before every letter); an
armature's object children before its root bones, bones' children in creation order; the index order is the
serializer's walk - a node's members alphabetically (children, then mesh, then skin), the node appended AFTER them: every
child before its parent, a joint reached through a skin before the mesh that uses it, a root last; the dummy root's
armature holds every top-level object. A transform is mathutils' float32 decomposition of `parent.matrix_world.
inverted_safe() @ matrix_world` (the matrix alone for a root), the quaternion normalized, turned Y up, each component
within 2e-6 of its identity snapped to it, an identity property left out (the names fixture's 0.99999994 and
0.707106829). A skinned mesh hangs from its armature with the identity; a mesh of lines or points alone is a node
without a mesh; a mesh needing the neutral bone adds the joint "neutral_bone" after the armature's bones. Materials: the
importer makes one per (glTF material, has COLOR_0) variant on first use, in mesh creation order, named after the glTF
material - "Material_<index>" when the file has none, Blender's default "Material" when it is there but empty -, a
"DefaultMaterial" per mesh for a coloured primitive without one; the exporter lists them at first use along its walk.
`BlenderNames.Objects` and `MaterialOf` carry what the tree needs. **The bones** (part 4b, the same day;
`VehicleProbe.BlenderArmature.cs`, `BlenderEigen.cs`): a joint's written transform and a skin's inverse bind matrices
come out of a chain the importer and Blender run on every rig - the bind translation and rotation per bone; the
BLENDER bone heuristic (every edit bone turned by a quarter about X, its children turned back - mathutils' mul_qt_qtqt
and mul_qt_v3 -, a bone length from the nearest bone child over 0.004, else the parent's, else its own, else 1 - a
double square root); the edit bone's head, tail (mathutils' double sums), length (divided by the armature's largest
scale) and roll (ED_armature_ebone_roll_to_vector: angle_v3v3 by asinf); then leaving edit mode -
armature_finalize_restpose: head and tail relative to the parent's tail through Eigen's 4x4 inverse of the parent's
`arm_mat` (`BlenderEigen.InvertM4`: Intel's SSE block algorithm with a true division, since Blender's build has no FMA)
and mul_mat3_m4_v3; where_is_bone with roll 0 (vec_roll_to_mat3, the parent's length added along Y, mul_m4_m4m4's SSE
association); the roll that brings that matrix onto the edit bone's (invert_m3_m3, mul_m3_m3m3, -atan2f) and
where_is_bone once more: `bone.matrix_local`. The exporter then takes armature.matrix_world @ matrix_local @ the
basis change as the joint's world, decomposes it against the parent joint's or the armature's WITHOUT the
normalization and the snapping object nodes get (joints.py), writes a -0.0 as 0 (__fix_json), and the inverse bind
matrix (basis @ armature.matrix_world @ matrix_local).inverted_safe(); the neutral bone is the basis change decomposed
with (basis @ armature.matrix_world).inverted_safe(). Found on the way: `mathutils.Matrix.inverted()` is NOT
Blender's C invert_m4_m4 (it is the adjugate), so measuring Eigen through it misled the port for an hour - the C call
is reached through `bpy.ops.object.parent_set`, which stores it in `matrix_parent_inverse`; five matrices measured
that way, bit for bit. A tilted joint chain in the skin8 fixture tells Eigen's inverse from the adjugate; eight planted
defects in the chain each fail the drill on it. NOT compared: an object parented to a bone (its transform needs
Blender's pose evaluation; the dug-out canoe's eleven parts, the `export_skin_bonechild` fixture) and an animated
file's object transforms (Blender's posed import state; the Factory preps static entries). Gate sample: 48 node
lists, 176 object and 46 joint transforms, 26 skins' inverse bind matrices, 2 neutral bones and 24 material lists
equal; `FULL=1` on 2026-10-07 (after the review below): 160 runs on 80 files, 158 node lists, 50,872 object and 990 joint
transforms, 538 skins' inverse bind matrices, 2 neutral bones and 128 material lists equal; an earlier run found the walk
appending an armature before its bones when no mesh uses the skin (the dug-out canoe; fixed, unit-tested) and the one file
still named is the canoe, whose eight joint transforms differ by ulps because the probe's world matrix for the armature's ancestor `Canoe` (a quaternion 2.9e-8
off unit, components of 1e-33) is not Blender's - an existing gap of `BlenderWorldMatrices`, now in the backlog;
the canoe's edit bones and `matrix_local` are equal. `BlenderExportTreeTests`, `BlenderArmatureTests` and
`BlenderEigenTests` hold each rule on the measured values.
The review of PR #129 (2026-10-07) added three checks. The prep-only `export_skin_lines` fixture (`fixtures.py --prep`;
the reader and writer drills do not see it) is a lines-only skinned mesh under a turned Holder with a transform of its own:
the exporter writes its node without a mesh and without a skin, still under the ARMATURE with the identity, and indexed
before the joints because the serializer does not reach them through it (measured; a first fixture with Body already
under the armature and without a transform could not tell that rule from "it stays with its parent"). A negative row
removes a skin's non-identity `inverseBindMatrices` accessor from one of Blender's outputs (`tools/prep-drill/missing_ibm.py`)
and requires the structure stage to fail on the implicit identity (the stage had skipped such a skin). And the writer keeps
a material's empty name (`"name": ""`, which the importer names `Material`; an absent one is `Material_<index>`), with
`HafModelDiff` telling the two apart (`GlbWriterTests`).
The skin-wiring regression uses the prep-only `export_skin_twins` fixture: two armatures have
identical joint names and inverse bind matrices. The structure stage derives each mesh's ordered
joint indices from its source armature, including the neutral bone when needed, before comparing
matrices. `tools/prep-drill/wrong_skin.py` constructs two negative exports: a mesh redirected to
the other skin, and a skin with the other armature's joint indices. Both must fail the prep drill.
A review of that fix found the same hole one field over: nothing compared WHICH material a written primitive uses (the
list held names and order, the mesh stage the vertices). The structure stage now compares each primitive's material
index, with a negative row of its own (`tools/prep-drill/wrong_material.py` swaps two primitives' materials in one of
Blender's outputs). The joints a skin lists are the tree's now (`BlenderExportTree.Node.SkinJoints`, the rule the writer
will use - the drill had its own copy), and the stage holds the exporter's one skin per armature: nodes of one armature
share a skin index, nodes of two never do. Each node's mesh INDEX is compared too (every object's mesh written once, in
the order the serializer reaches them: `Result.MeshVisitOrder`, which nothing had consumed). `FULL=1` after it (188 runs on 94 files): 5,885 mesh indices, 5,861 material assignments and 558 skins' joint indices equal, 474 nodes sharing their armature's skin.
A second review the same day (two independent readers against Blender's and Eigen's sources; every finding run through
Blender before it was believed) found four shapes the 80 real files do not have and the tree got wrong, and a branch of
the bone chain that was not ported. Fixed and held by prep-only fixtures: a camera is not exported (`export_camera`; the
filter of `tree.py`), an object parented to a bone hangs from the first node that BEARS THE BONE'S NAME in a depth-first
search - an object hung earlier can come before the joint (`export_bone_name_clash`), a material named JSON `null` has no
name (`export_material_null`), and an edit bone no longer than 1e-6 is elongated on leaving edit mode - along itself, or
along Z when it has no length (`export_bones_tiny`, `export_bones_nolength`). Left to Blender, each NAMED by the tree
(`BlenderExportTree.Result.Problems`; the drill prints a NOTE and does not compare that file's structure): a camera with
children (their matrices carry the importer's camera correction, which the world matrices do not model),
`KHR_lights_punctual`, a skin on a mesh without weights (Blender writes its positions through the armature and joints of a
bone it never adds; `BlenderReduce.FallbackReason` declines the object too), and a material read with two different
sets of UV indices (the exporter writes it once per set). A file with a declined object is left to Blender as a whole.
The bone chain's branches the sample did not take now have a fixture and a `bones:` COVER row each, counted only when
the file that took the branch compared equal: a bone of length 1, a bone child nearer than 0.004, a bone along -Y (the
mirrored matrix) and almost along it (the series), two root bones, a skeleton that is not a joint on a skin with inverse
bind matrices. Ten planted defects each fail; two were NOT caught at first and changed their fixtures - a lone bone's
length shows only in a child's matrices, and 200 km out the 2e-6 elongation is itself lost. The structure stage now also
compares every node's children ARRAY in order and requires a skin without a `skeleton`; its COVER rows count after the
comparison, not before. `FULL=1` after it: 186 runs on 93 files, 176 node lists, 50,960 object and 1,026 joint transforms, 554 skins' inverse bind matrices and 130 material lists equal; no real file is left to Blender by the new rules, and real files do take the -Y and length-1 branches; the canoe remains the one file named.

**The prepared file, written** (step 5 d, part 4c, 2026-10-08): `editor/BlenderPrep.cs` assembles the ports into the file
`prep_model.py` writes and `GlbWriter` writes it. The prep drill calls that production code for everything it compares
(`BlenderPrep.Prepare(diagnose: true)`; it no longer has an orchestration of its own) and gained a WRITTEN stage: the
file is written, read back, and held to Blender's three ways - the assembled model field by field (scene roots; every
node's name, children, mesh, skin and transform as the JSON doubles; every skin's joints and inverse bind matrices), each
material (the base colour factor as doubles, the base colour image's bytes, metallic and roughness, and whether its JSON
has a `pbrMetallicRoughness` object at all - the converter makes a white swatch of a flat material with one and a grey
one without), and the Factory's converter itself: `glbconv` is run on this file and on Blender's, at grid 0 (every
vertex, an `.mtl` and an albedo per material) and at the default grid, and its two output folders must be equal file by
file, byte for byte. A file the prep cannot make as Blender does is NAMED and left to Blender (`Result.Fallback`); the
drill prints why per run, counts it, and requires the runs to add up (failed + known prep failures + written + left).
What came back out of Blender, measured before it was written down: images are passed through byte for byte EXCEPT a
JPEG whose alpha is read (written again as PNG - the Espana; left to Blender); `baseColorFactor` is the factor in
float32 with an alpha that depends on the mode, the cutoff and whether the material has a texture or vertex colours
(`export_layout`, `export_flat_alpha`); a specular-glossiness material comes back metallic-roughness with the diffuse
colour and texture, metallic 0 and roughness 1 - glossiness (22 materials of the Teutonic); an unlit one with metallic 0
and roughness 0.9; an alpha mode the schema does not know makes the converter refuse the file. An independent reader
went through it against the exporter's source before the PR and found the unlit rule, `prep_model.py`'s purge of every
unskinned object named Icosphere, and the shapes now left to Blender by name (material variants, a factor outside 0..1 -
see the self-review below -,
an image that is not a PNG or a JPEG or whose file name is not its format's). 25 planted defects in the assembly each
fail the drill; three did not at first and changed it (the scene's roots, which the converter does not walk; a factor
left in double, which a float compare hid; a MASK at a cutoff of 0, whose fixture had an alpha of 1). `FULL=1` (192 runs on 96 files; the two files the parser's ulp had failed re-judged after the fix): 114 runs written and read by the converter as it reads Blender's, 74 left to Blender by name (58 animated, 6 under a bone, 4 a JPEG whose alpha is read, the rest fixtures of the named shapes), 2 known prep failures, and the canoe's 2 (the probe's world matrix, in the backlog); 484 base colour images byte for byte.
`BlenderPrepTests` hold the assembly's shape, every reason to fall back and the material rules. Not Blender's, and not
read by the converter: mesh names, COLOR_n as float RGBA, material properties beyond the base colour, metallic and
roughness (copied from the source; the alpha mode made one the schema knows), unused textures and images (kept).
Nothing calls `BlenderPrep` yet: strip and the wiring behind `PrepViaBlender` are part 4d.
A self-review after the PR (2026-10-08, the follow-up to PR #130) ran what the first version had only read. Wrong, and
corrected: Blender clamps a base colour's RGB and NOTHING else - metallic 2, roughness -1 and an alpha of 1.5 come back as
they went in, an unlit colour loses only what is under 0 - so the "Blender clamps it" decline was false. What is true,
and found by the drill on Blender's own output: the converter REFUSES a file with such a factor, so that source does not
bake today either; the prep names it and leaves it, and the drill runs the converter on Blender's file for those runs
and requires it to fail (`export_factor_range`). The reason given for a file of several scenes was false too
(`prep_model.py` fails on some, not on all): reworded. The Icosphere purge is measured now (the part goes, its child
becomes a root with its local transform) and reaches an object without vertices. Seven more plain materials hold the
alpha rule where only vertex-colour variants had (unlit under MASK and BLEND, a mode the specification does not know,
specular-glossiness under MASK and BLEND). And the drill's log now NAMES every file left to Blender with its reason
(`LEFT <file>: <why>`): the script had been printing FAIL, NOTE and COVER lines only, so the per-run outcome added
for the review never reached anyone. One clean `FULL=1` run on that state (194 runs on 97 files; the figures above were a run plus two files judged again): 114 written and read by the converter as it reads Blender's, 76 left to Blender by name, 2 known prep failures, the canoe's 2. Of the real files, 23 are left: 22 animated ones and the Espana (a JPEG whose alpha is read).

**The prep in the Factory: strip, and the wiring** (step 5 d, part 4d, 2026-10-08). `BlenderPrep.Prepare` takes
`prep_model.py`'s strip list: every object whose name contains one of the substrings, ignoring case, goes with all its
descendants (those hanging from an armature's bones included), and the reduce's ratio is taken from what is left
(`BlenderPrep.Stripped`). The prep drill's Blender side now makes STRIP runs: a fixture names its own in a file beside
it (`export_strip.glb.strip`, one list per line: a subtree under an empty, a match by case only, several substrings
with spaces, a skinned mesh whose armature stays, the armature itself, a list that matches nothing, one that leaves no
mesh - `prep_model.py` stops there, and the prep must name it), every other file gets one (the name of an object a
third of the way down its sorted names). The strip runs found a rule of the exporter no file had shown: an armature
that NO kept mesh is skinned to still gets its skin written, after the skins nodes use, in the order the armatures
enter the exporter's tree (`tree.py` `get_unused_skins`; `BlenderExportTree.Result.UnusedSkins`) - a source skin no
node uses makes one without any strip (`export_skin_unused`, and `export_skin_unused_order` for the order).
`UniversalBaker.PrepInProcess` is the Factory's call: a .glb/.gltf with a reduce target is prepared in process, and
whatever `BlenderPrep` names - or the C# reader refuses, or goes wrong there - is logged with its reason and prepared
by Blender's `prep_model.py` as before; a failure of the C# path never fails a bake. An independent reader went
through strip, the unused skins and the wiring against Blender's source BEFORE the PR: no difference in what is
written; its findings were the drill's (a strip that leaves nothing on an animated file would have failed falsely;
the strip COVER rows counted before the comparison; the Mono pass said more than it shows) and are fixed. Twelve
planted defects: eleven fail the drill, the twelfth changes no output (bone matrices computed for a stripped
armature are never used). The drill also runs its C# side under the Mono that ships with Unity - which is 32-bit and
NOT the editor's runtime, so meshes with normals are declined there; it holds the node list, the bone chain, the
assembly and the writer on the normal-less files under a second runtime, and nothing about the decimate. The answer
for the editor itself is the Bake Tests row *Does the in-process model prep match Blender's?*
(`BlenderPrepHeadlessTest`): every static registry entry that reduces is prepared in process AND by Blender, the
converter runs on both at the entry's grid, and its output folders must be equal byte for byte; an entry left to
Blender is a SKIP that says why. It needs Blender and is not in the push gate. `FULL=1` (293 runs on 99 files, 74 of them strip runs): 163 written and read by the converter as it reads Blender's - 43 of them stripped -, 106 left to Blender by name, 21 known prep failures (18 strips that leave no mesh), the canoe's 3. The drill's two sides now run as six processes each (`PREP_JOBS`; `tools/prep-drill/merge_shards.py` adds their rows up, and a shard that did not finish is a FAIL): the gate sample in 43 s where it took minutes, that FULL run in 27 minutes.
The district's draw-time frame has its own row since 2026-11-02, *Does the district draw the baker's frame upright?*
(`DistrictFrameHeadlessTest`, on by default, in the Quick preset): the static Factory has baked every model in the baker's
Z-up frame since 2026-09-12, the game draws a district FxMesh by the import angles the asset carries, and the District
Factory writes `DistrictBaker.DrawAngles` into it (the registry's legacy import angles, then the frame stood up, then
Facing). The row bakes an eight-vertex box authored in the baker's frame through the real `BakeFxMesh` with those
angles, reads the FxMesh back and measures the box under the asset's own angles, as the game draws it: standing on its
footprint, floor on the tile, centred; Facing 90 turns it; a legacy roll about the baker's up turns it too. Three additional
composition cases check an asymmetric part and its golden-angle copy under different base/part facings and legacy angles:
every drawn vertex, normal and tangent must use the upright frame, with the part grounded and placed at its own offset.
These failed before the review fix because composition still interpreted part vertices as Y-up. Before the
row and the fix it guards, the window wrote Facing and the legacy angles alone and took the Factory's mesh as Y-up, so
every district baked after the frame unified drew on its side (the breeder reactor's first bake since August, on the
day of the fix). SKIP in a project without the SDK's `FxMesh` type.

The deploy port has the same pair since 2026-10-13. The Bake Tests row *Does the in-process deploy conversion match
Blender's?* (`BlenderDeployHeadlessTest`, on by default): every registry entry with `deployConvert` on — today the
T-62, the >127-bone pair-merge path the push gate's sample never reaches — is converted in process AND by
`deploy_convert.py` with the argv the Factory hands both (`UniversalBaker.DeployArgv`), and the two written GLBs must be
equal byte for byte (a difference is read back and named field by field); a shape the port leaves to Blender by name
is a SKIP that says why, a port that CRASHES is a FAIL — in the Factory the same crash is a `LogWarning` and Blender
converts. An intentional script exit passes only when Blender completes with exit code 1, no output file or Python
traceback, and the same final `DEPLOY ERROR` diagnostic as the port; timeouts, crashes and incomplete logs fail.
`tools/deploy_drill.sh` also runs a complete conversion of the moving-mesh fixture under Unity's bundled **64-bit
Mono**, through `tools/deploy-drill/MonoHost.cs`, and compares its written GLB byte for byte to the real Blender
export. The standalone `mono.exe` is 32-bit and cannot supply the native float math a full deploy needs. This host
uses Mono's [embedding API](https://www.mono-project.com/docs/advanced/embedding/), without starting an editor;
the registry's own deploys still need the Bake Tests row in Unity. Missing runtime prerequisites return SKIP (3).
The drill requires a written comparison and rejects empty jobs, a missing or changed Blender oracle, and a conversion
that falls back. The port — wired into the Factory on 2026-10-11 — still needs its first T-62 run in the editor.
Not covered: district entries in that row (they prep through the same `UniversalBaker.Build`); a strip list that was
already broken on Blender's command line (a trailing backslash, a double quote) now strips what it says.
The review of PR #132 (2026-10-09). ChatGPT: the strip list was trimmed with .NET's `Trim()`, which keeps the
information separators U+001C..U+001F that Python's `str.strip()` takes - so a name between two of them stayed in the
model; the list is trimmed with Python's own white space now (29 characters, compared with `str.isspace` over all of
Unicode in Blender's Python 3.13: the same set), a line of `export_strip.glb.strip` holds it, and .NET's `Trim()`
planted in its place fails the drill. And `PrepInProcess` polls a 180-second deadline and the Bake Tests' cancel at the
prep's stages and inside the collapse loop (a time-out falls back to Blender like any other failure of the C# path;
a cancel passes through). That deadline asked for a measurement nobody had made - how long the prep takes: 18 s in
process against Blender's 29 s on a 3.6-million-triangle ship, 2 s against 7 s on one of 410,000 (the default target,
wall time of the whole prep). The same measurement showed the log line off by a few: `PREP reduce: tris a -> b`
counted the WRITTEN triangles, a twin face or two fewer than the modifier leaves, where `prep_model.py` counts before
the export (28,356 for its 28,365; the files were equal); it counts as Blender does now. `FULL=1` on that state: 294 runs, 164 written and read by the converter as it reads Blender's (44 stripped), 106 left by name, 21 known prep failures, the canoe's 3.

**Replacing `deploy_convert.py`, part 1: Blender's posed state** (2026-10-09). `deploy_convert.py` is HAF's own
algorithm on Blender's animation machinery: everything it decides and bakes starts from what `scene.frame_set(f)` makes
of the imported file. `tools/deploy_drill.sh` holds that: Blender dumps every object's `matrix_world` and its evaluated
`location`, `rotation_quaternion` and `scale` at up to thirteen frames of each file
(`tools/deploy-drill/blender_posed_dump.py`: before the first key, on it, after it, eight across the range, the last,
beyond it - fewer where those coincide), and the C# side rebuilds the importer's action (`BlenderPosedState.Import`),
sets the frames in the same order (`BlenderPosedState.Pose`), composes the matrices as Blender does
(`VehicleProbe.BlenderWorldMatrices`) and compares the BITS of all sixteen floats of each matrix and of every animated
property - with the action's frame range and WHICH objects the animation touches (the script takes those for its
parts). What it took, read from the importer, `fcurve.cc` and `anim_sys.cc` and measured: one fcurve per component, a
key at its time x 24 (in double, stored float32); quaternions that point away from the one before negated, then
interpolated component by component; `change * time / duration + begin` in float32 between keys, the end keys held
outside; a key within 0.0001 frame of the frame gives its value; and `fcurve.update()` MERGES keys closer than 0.01
frame, the last one winning at the earlier key's frame unless it sits on a whole frame - the T-62 has 332 such pairs
in each curve (times written both exact and rounded to the millisecond), and 9,376 of its 15,314 matrices were wrong
until that was ported. The first animation's action is the active one, found by its track name (`bpy.data.actions` is
sorted by name: comparing with its first row had a three-animation fixture's range wrong). Morph-weight curves sit in
the same action and count for its frame range.

The comparator validates complete matrix and property rows for every dumped object at every declared frame, with a
nonempty frame list. The gate removes one matrix, one property, every property row, or the frame list, and truncates
a matrix/property record; each plant must fail. `posed_pointer_cubic.glb` combines a pointer channel with CUBICSPLINE:
its unread pointer extends the action range, so the entire file is left to Blender without range or action checks
(`Action.RangeAndTouchedKnown` says so to a caller: the pointer's reason stands over the cubic sampler's, which alone
leaves the range known).

*The sign of a zero.* The first version compared values (`-0 == +0`) and said "bit for bit"; an independent review
measured `-0` here where Blender has `+0`. Compared as bits, four rules decide it, each read from the source and each
with a planted defect that fails: (1) `BKE_object_to_mat4` multiplies the rotation by the delta rotation and by the
scale matrix and adds the delta location - identities that change no value and turn a lone `-0` into `+0`
(`ObjectMatrix` writes the products out); (2) the importer puts every key through `rotation_after @ loc`,
`rotation_after @ rot @ rotation_before` and a matrix `@ scale` - identities again for anything but a camera or a
light, so glTF's `z = 0`, negated into Blender's `y`, is `+0` in the curve (the curves are now kept in Blender's
components; evaluating in glTF's axes and negating afterwards had 554 of the howitzer's 1,664 evaluated sets wrong);
(3) the short-way negation comes AFTER that, so a negated key's zeros are `-0`; (4) `BKE_animsys_write_to_rna_path`
does not write a value equal to the one held - and `-0` equals `+0` - so a property keeps the sign of the zero it
had, back to the last value that was not zero or to the import: the posed state depends on the frames set before
(`Pose` keeps that state; `TrsAt` alone gives the curves' values).

The gate sample: the fixtures with `posed.glb`, `posed_camera.glb`, `posed_pointer.glb` and `posed_pointer_cubic.glb`
(`fixtures.py --posed`: STEP keys, a matrix node, a doubled channel, a second animation, key merges on and off a whole frame, two keys at one
time, a curve of one key, the near-key rule, an animated morph weight that stretches the range, the four zero rules on
sampled keys) and the deploy sources under 40 MB; `FULL=1` adds the T-62, every registry model and recipe source:
121,055 object matrices and 15,703 evaluated property sets of 85 files equal. A COVER row at zero fails, and a file's
rows count only once the file holds. Twenty planted defects, all caught. LEFT to Blender by name
(`Action.NotModelled`): a CUBICSPLINE sampler (Bezier keys with automatic handles; its frame range and touched objects
are still held, its values are not) and `KHR_animation_pointer` (the reader carries no such channel; without the rule
the fixture reads as a file where nothing moves). Not compared, counted: a camera and what hangs below it (the
importer's camera correction is not in `BlenderWorldMatrices`; without the skip 24 of the fixture's 36 matrices
differ), an object under a bone and what hangs below it (it follows the armature's pose), a skinned mesh. NOT held, to
know: the properties of an object the animation does not touch (their matrices are, bit for bit; the importer's
corrections are not applied to the static values `BlenderWorldMatrices` starts from, and no matrix told the
difference); a scale key of zero (no file and no fixture has one); the frames in another order than ascending.
`BlenderPosedStateTests` hold each rule, the merge on the T-62's measured value. For part 2, named by the review:
`matrix_local` is the parent's inverse times the world (Blender's Eigen inverse), `matrix_world = m` goes through
`BKE_object_apply_mat4`, the frame range is per ACTION (a stripped object's slot, bones and weights count) and is cut
by `int()`. Next: the conversion's decisions against the script's own `DEPLOY` log lines.

**Replacing `deploy_convert.py`, part 2: the decisions** (2026-10-10). Everything the script decides before it builds
the armature: what the strip leaves, the frame range, the unit normalization, which objects are parts, the bone
slimming, the legacy or contract path, the degenerate cull, the bone-budget merges (since 2026-11-09 the co-mover rides
first - every judged part's best partner and score as `COMOVE` rows, bit for bit - then the neighbour pair-merge), the
full-frame validation of every provisional co-mover (PR #274 review: two fixtures translate or turn between samples
and return before the next one; `CMREJECT` holds the rejected-pair count to Blender), the
stop when no part is left (`BlenderDeploy.Decide`). The oracle is THE SCRIPT ITSELF: `tools/deploy-drill/blender_decisions_dump.py` executes
`deploy_convert.py` cut at the line where it starts on the armature, so no rule is restated on Blender's side, and
writes what it printed, what its variables hold and the scene it left. The second half of `tools/deploy_drill.sh`
compares, per job: the log lines to the letter (Python's `%.3f` is an exact half-to-even rounding - `PyFormat.Fixed`;
`%-40s` pads by code point; the culled names are a Python `repr`), the frame range, the normalization's five numbers
as the bits of each double, the path, the parts with their parents in the script's order, the culled parts, the
merges, and EVERY object left - order, type, parent, datablock name, action - with its `matrix_world`, its location,
rotation and scale and a mesh object's `bound_box`, as bits. The jobs: the project's recorded conversions
(`Assets/FactorySource/*/deploy_converted.args.txt`: the source and the arguments the Factory gave) and 43 fixture
jobs (`deploy_fixtures.py`, `deploy_fixtures_review.py`). 47 jobs, 1,037 log lines, 1,997 objects equal; the
helicopter, the towed howitzer and the T-62 (1,179 objects, slimmed from 1,032 parts to 139 and merged to 124)
matched on the first run.

What the scene does, measured and read from Blender's source: `bpy.data.objects` is ordered by name, the UTF-8 bytes
as unsigned values with upper-case ASCII folded - the order of the survivors, the parts, the roots;
`bpy.data.objects.remove` leaves a removed object's children as ROOTS with their own transform, and its name free;
the importer's bone shape (`Icosphere`, radius 1 at the origin) is a mesh object like any other - the canoe's strip
list does not name it, and its vertical offset of 1.00 is that radius; `o.matrix_world = keep` is
`BKE_object_apply_mat4` - the parent's inverse, `mat4_to_loc_rot_size`, `mat3_normalized_to_quat`: the object's
transform is REPLACED by a decomposition (a mirrored root comes out with three negative sizes, a sheared one
changed); mathutils sums a `Matrix @ Vector` row in a double over float32 products, and `Vector.length` is the double
root of a double sum taken from the last component.

*Review before the PR* (an independent source-reading agent, 31 fixture jobs of its own): eight defects, each
executed. Two reach a plausible model. A mesh with MORPH TARGETS: `bound_box` is the evaluated mesh, shape keys
applied, and the port read the base positions (`dim 4.000` here, `31.000` in Blender) - now left to Blender. Names
past ASCII: the order came from `BlenderExportTree.StrCaseCmp`, which reads the bytes as SIGNED and put `Émile`
first where Blender has it last - `BlenderDeploy.IdNameCmp` now (the exporter's child order uses the signed one and
was never measured on such names: open, in the backlog). Then: a node outside the scene the file names is in an
excluded collection and frozen where the import left it (left to Blender); `EXT_mesh_gpu_instancing` makes an object
per instance (left); the normalization root's name after a strip took an object of that name; `%-40s` by code point;
the culled list's order by code point and its `repr`. Its fixtures are in the gate.

The no-parts abort must have exactly one `EXIT` record with code `1`; a successful exit, a truncated record and a
duplicate record each fail a regression check. Missing-record regressions use matching one-job lists, first prove
their intact controls pass, and then require the failure for the specific removed record. This prevents unrelated
missing jobs from satisfying a negative check.

A job may fall back to Blender only where the jobs file marks it `LEFT:` - the first plant run had SEVERAL wrong strip
rules end in a fallback and pass. Marked: the dugout canoe (ten objects hang from animated bones: the armature's pose
is not modelled), a skinned survivor, the morph, scene and instancing fixtures. 54 of 55 planted defects fail; with
the fallbacks planted away, each of those jobs fails too, so every fallback is needed. NOT caught: whether the pose
hears of the transform the script writes (`Pose.Write`) - it can differ only in the sign of a zero and no fixture
tells the two apart. Not judged: `SiegeHowitzersCar` (its source, `D:/Downloads/m114_howitzer_in_action.glb`, is
gone; the drill names it - the same model at another path is `TowedGunHowitzers`). Not held, to know: a name with a
TAB (the dump is tab-separated; `BlenderDeployTests` holds the `repr`); a zero-key sampler (invalid glTF: Blender
still gives the object an action); the cull's parent inverse asks a double determinant "is it singular" where
Eigen's is float32; lights and cameras that survive are left to Blender unjudged. The gate removes a log line, a
matrix, a transform, a box, an object, a part, the range or the end row from the real dump: each must fail. Next:
the armature's pose (the canoe), then part 3, the armature's rest and the binding.

**Replacing `deploy_convert.py`, part 2b: the armature's pose** (2026-10-10). The dugout canoe was left to Blender:
ten of its objects hang from bones the animation moves. `VehicleProbe.BlenderPose.cs` now gives an imported
armature's pose and what hangs from it. The importer: `prettify_bones` turns every bone's edit rotation by a quarter
turn and cancels it in the node's own transform (the bone's vnode gets the turn as `rotation_before`, every child of
it - bone or object - the conjugate as `rotation_after`; a bone's scale has Y and Z swapped); a pose bone holds the
transform RELATIVE to its edit bone (`er^-1 @ (t - et)`, `er^-1 @ r`); an object under a bone is parented to the bone
and moved back by `bone_length` (the vnode's Python value, not the scaled Blender one); every key goes the same way.
Blender: `BKE_pchan_to_mat4`, `BKE_armature_mat_bone_to_pose` (a child on its parent's POSE matrix times the bone's
offset matrix, the location column through the same matrix apart), `ob_parbone` (the pose matrix moved to the bone's
tail). The posed drill now dumps and compares every bone at rest (parent, length, `matrix_local`), every pose bone
at every sampled frame (location, quaternion, scale, pose matrix) and no longer skips an object under a bone: 88
files, 121,774 object matrices, 9,153 pose bones equal. The canoe's 21 bones and ten bone-parented objects matched on
the first comparison, and its decisions job passes without the `LEFT:` mark - 43 log lines, 37 parts, 124 objects:
every recorded conversion whose source exists is now decided in C#.

Rest records must identify every imported bone exactly once, with all 29 numeric values. Pose records must identify
every bone at every declared frame exactly once, with all 26 values. The drill validates this evidence before choosing
which animations it can compare. `missing_bones.py` constructs ten negative cases from the real `posed_bones` dump:
missing, duplicate, truncated and oversized rest/pose records, an unknown pose bone, and all poses removed. An intact
control must first pass, and each mutation must fail for its specific defect.

Found on the way, each with a fixture: an armature that is STRIPPED leaves what hung from its bones as roots (the
bone link goes with the parent); the importer's bone shape is evaluated only while its armature is there (its
collection is hidden) - with the armature stripped its `matrix_world` stays the identity though it is parented to
the normalization root. *Review before the PR* (an independent agent, 252 files through the posed drill and 322
decision jobs, 200 of them fuzzed): (1) a property's history does not start at the importer's value - when the
import returns, every animated property already holds the action at frame 1, so the chain a zero's sign runs
through is static, frame 1, then the frames set (`Pose` evaluates frame 1 when it is made; part 1 had this wrong for
plain objects too, a pose bone's rest location of `er^-1 @ 0` with its `-0` made it show); (2) an armature under
another armature's bone read its unposed matrix when its node came later in the file (`BlenderWorldMatricesPosed`
resolves what a node hangs from first); (3) an armature with a zero scale component: Blender's importer divides by
it and fails - left to Blender, including scales decomposed from a matrix and TRS values that underflow float32
(three regression cases); (4) OPEN, older code: `GlbReader` reads the JSON token `-0.0` as `+0` (.NET
Framework's `double.Parse`), Python keeps the sign - it shows in a location's zero only, real sources carry such
tokens and pass because the matrix's `loc + 0` and the corrections mask it; in the backlog. 24 of 26 planted defects
fail; not caught, both a zero's sign only: a pose bone's matrix built with the object's delta product, and a bone's
history started from the node's own transform. Not held: a camera or a light under a bone. Next: part 3, the
armature's rest and the binding.

**Replacing `deploy_convert.py`, part 3: the armature and its anchors** (2026-10-10). What the script BUILDS before
it bakes, from its `# --- 4. armature` to the call of `bpy.ops.nla.bake`: the armature (`DeployArm` on the legacy
path, `DeployArmV2` on the contract one - object and datablock names made unique as Blender makes them), an edit
bone per part at the part's world translation with its tail 0.1 up Z, the parts' DIRECT parents mirrored onto the
bones, `bone_of` (a pair-merged part rides its neighbour's bone - an entry that joins only AFTER the parents are
mirrored, so a part whose parent was merged away has a root bone), the `StaticRoot` bone and what it is constrained
to (the first mesh no bone carries: its parent, or the mesh itself), and the root-motion anchor (the bone-carrying
node of the mesh with the biggest `dimensions` volume; its travel over every seventh frame and the last; the
armature parented to it with `matrix_parent_inverse = matrix_world.inverted()` when it travels more than a tenth of
the model). The oracle's cut moved from the armature step to the bake (`blender_decisions_dump.py`), so ONE run of
the real script covers parts 2 and 3; the drill compares, besides everything of part 2, the armature's name, the
bone of each part, every bone at rest (parent, `head_local`, `tail_local`, length, `matrix_local`), both anchors,
the travel and the model size as the bits of their doubles, the parent inverse - and the armature object's own row
among the objects. 63 jobs, 1,218 bones at rest, 2,612 objects equal; the T-62's anchor (`T_62_body.003`, 12.57
units against a model of 9.61) and its parent inverse to the bit. Leaving edit mode is the importer's code path:
`VehicleProbe.RestFromEditBones` is now shared with it (the probe, prep and posed drills hold it as before).

What the first comparison showed: `head_local` and `tail_local` are the EDIT bone's own values, never recomputed,
while `matrix_local` goes through the parent's inverse and back - a child bone's matrix may sit an ulp beside its
own head (two bones of 843, one in the canoe). *Review before the PR* (an independent agent, about 6,000 generated
rigs through the real script): (1) the travel gate's model size is `max(mx - mn)` WITHOUT the guard the
normalization's size has (`mx.x > mn.x`) - a model flat in X has size 0 there and its Y/Z extent here, the port
reused the guarded one and anchored on any travel; (2) `Matrix.inverted()` RAISES on a float32 determinant of zero
- the script dies, the port now leaves such a job to Blender (not drillable: Blender cannot run it; the reviewer's
probe showed it); (3) two wrong ports passed every job: the merged part's bone known before the parents are
mirrored, and the `dimensions` axis length summed in another float order - fixtures `chain` (140 links, each the
child of the one before) and `ties` (forty parts of one mesh; four of eighty seeds pick another anchor under that
mutant) are in the gate. 27 planted defects, all caught. The gate also removes a bone, a part's bone, either anchor
or the parent inverse from the real dump: each must fail. Not in this part: binding the meshes (the script does it
after the bake and the options); the order of `arm.data.bones` (compared by name; the order is the export's, part
5). Next: part 4, the bake.

**Replacing `deploy_convert.py`, part 4: the bake** (2026-10-11). From `bpy.ops.nla.bake` to the script's
`# --- 5a.`: the bake (every bone's Copy Transforms gives it its part's world matrix; `bake_action` brings that into
the bone's own space frame by frame - `inverse(armature) @ target`, then `BKE_armature_mat_pose_to_bone` against the
parent's CONSTRAINED pose - and afterwards, bone by bone, sets `matrix_basis`, makes each quaternion compatible with
the one before and writes a location, a quaternion and a scale key per frame, LINEAR), the armature taken off its
root-motion anchor, and on the contract path the scale curves stripped and the delta-form rebase
(`LocRotScale(l, q) @ M0^-1`, `decompose()`, the hemisphere rule, every bone but those with "leg" in the name).
`BlenderDeploy.Decide(..., bake: true)`; `Result.Keys`. The oracle runs the script in TWO stages: to the bake (the
scene of parts 2 and 3), then on to `# --- 5a.`, where it writes every fcurve of the action key by key and every
object's `matrix_world` again. The open question of the plan - bit-exact or a tolerance - is answered by the
measurement: 798,655 baked keys of 67 baked jobs equal Blender's TO THE BIT, the T-62's contract path with them, and
the 2,946 object matrices of the scene the bake leaves.

What the comparison showed: (1) a bone that stands still DRIFTS - `Quaternion.make_compatible` goes through the
rotation between the two quaternions and does not give back the one it was handed; StaticRoot moves an ulp a frame
(the port has `quat_to_compatible_quat` as written); (2) the rebase writes `kp.co[1] += new - kp.co[1]` in Python: a
DOUBLE difference added back to a float32 key - where the old key is some thirty bits bigger than the new value the
difference loses that value's last bits (all 1,103 keys that differed at first: the T-62 and the chain fixture).
*Review before the PR* (an independent agent, about 1,100 generated jobs): (a) `BlenderEigen.InvertM4` decided
"singular" on a determinant in DOUBLE where Eigen's is float32 - a part flattened on one axis on a frame the cull
does not sample has a float32 determinant of exactly 0, Blender bakes zeros, the port baked NaN, and the cull of part
2 went wrong with it (16 of 908 fuzzed jobs): the determinant is now Eigen's own, operation by operation, and six of
forty generated cases that tell the two apart are in the gate (`flat3`); (b) `nla.bake` with `only_selected=False`
also bakes every SELECTED object with a pose, and the importer leaves everything selected: a surviving imported
armature gets a key a frame and loses its own object animation. Where that cannot show (nothing hangs from its bones,
its node is not animated) only the scale-free step's COUNT changes (three a bone of each such armature, plus the
importer's own pose-scale curves in every animation: 384, 381, 378 on the `wall_rig` jobs); where it can, the job is
Blender's FROM THE BAKE ON - marked `BAKELEFT:`, its scene before the bake still held: the dugout canoe (ten objects
hang from its armature's bones) and four fixtures. So the helicopter, the towed howitzer and the T-62 are baked in
C#, the canoe is not until that re-bake is modelled. 21 of 22 planted defects fail; not caught: the ASSOCIATION of
the determinant's last sum (read from Eigen, no job tells it apart). Not held: the action's NAME (`Action.001` when
another armature is baked first); a quaternion's magnitude within an ulp of the rebase's 1e-6 gate. The gate also
takes a curve, a key, the bake's log line or the action row out of the real dump and turns one bit of a baked value:
each must fail. Next: the re-bake of a surviving imported armature (the canoe), then the script's steps 5a-5d.

*Review of PR #137* (ChatGPT, two findings, both executed here): (1) the bake OPERATOR has its own frame limits -
`frame_start` is an IntProperty of 0..300000, `frame_end` of 1..300000, and a value outside is clamped: a clip whose
keys all sit within frame 0 has the range 0..0 and Blender bakes frames 0 AND 1 (two keys a curve; the port baked
one). `Result.BakeFrameMin/Max` now; the rebase still runs over the script's own 0..0, so on the contract path the
extra key stays as baked. Fixtures `frame0_one`, `frame0_two`, `wall_frame0`; a range below 0 or past 300000 is left
to Blender. (2) the drill placed a curve by its channel and component index without checking the index: `location[3]`
would have landed in the quaternion's slot - refused now, and the gate plants it. Both variants planted: caught.

**Replacing `deploy_convert.py`, part 4b: the bake takes the imported armatures too** (2026-10-11). `nla.bake` with
`only_selected=False` bakes every SELECTED object that has a pose, the importer leaves everything selected, and so an
imported armature that survived the strip is baked with the new one: each of its bones gets a location, a quaternion
and a scale key a frame from its animated pose brought into its own space (the same two steps as the new armature's
bones: `KeysFromBasis`), a NEW action replaces the importer's - the armature OBJECT's own animation is gone with it,
the object stays where the bind frame put it - and the scene goes on from those keys (`Pose.Rebake`, `Freeze`; on
the contract path the scale curves are stripped from this action too and a bone keeps the scale it holds:
`DropScale`). Part 4 left such a job to Blender from the bake on; that mark is gone - the dugout canoe is baked in
C#, as are the four fixtures that shared it: every recorded conversion whose source exists goes through the bake
here. The oracle's second stage now also writes the curves of every other armature's action (`FCA`), what each of
their pose bones holds when the script goes on (`PB2`), and - after everything else - the scene and those bones once
more at the LAST frame of the range (`O3`, `PB3`: the bind frame cannot tell a frozen object from an animated one,
nor a stripped curve from a kept one). 76 jobs, 2,807,725 baked keys - 1,864,590 of them on re-baked imported
armatures, most on the howitzer's five soldier rigs - 3,264 object matrices at the bind frame and as many at the last,
357 pose bones: all equal to the bit.

Found by measurement: between the end of the bake and the next frame set the re-baked bones stand at the BIND frame's
keys, not at the last frame's values the bake left in their properties - the script's next operator (`mode_set`)
updates the scene and evaluates the new action (46 object matrices of four jobs were wrong on the first model).
*Review before the PR* (an independent agent, 171 generated jobs: the dummy-root armature, two armatures, an armature
that is itself the root-motion hull, culled or under a stripped parent, 110 random rigs): no P1 or P2. Its notes,
taken: a node's `extras` become custom properties and the bake KEYS them (`channel_types` has PROPS) - they move
nothing and the script clears the action later; not modelled, the drill counts such a curve and goes on (fixture
`bones_extras`); the bind frame alone could not hold `Freeze` or `DropScale` - hence the last-frame rows. 7 of 8
planted defects fail; not caught, a zero's sign only: a bone holding its FIRST key after the bake instead of its
last. Not held: a re-baked bone at a frame that is not whole (every frame the script sets is); a bone name with a
control character (the drill does not unescape it; the keys are right). Next: the script's steps 5a-5d.

**Replacing `deploy_convert.py`, part 5a: the fire-window snapshot** (2026-10-11). The script's steps 5a-5d rework
the baked keys for a firing cycle (of the registry's models the towed howitzer alone uses them) and are much denser
than what came before, so they go one at a time. 5a: `argv[8]` is a list of segment starts, `argv[9]` of ends each with
an optional `/step`; with the recoil step (`argv[10]`) on, every frame of every segment is set and each pose bone's
location and quaternion of the new armature recorded - before 5b and 5c re-key the barrel and the legs.
`Result.Segments`, `FireSnap`, `FireLog`; `ArmPose` is what each of those bones HOLDS: after the bake the last frame's
key with the bind frame's written over it (an equal value is not written), scale 1 on the contract path, then the
key of every frame set. The oracle runs a THIRD stage, to the script's `# --- 5b.`, and writes the log line, the
snapshot row by row, what the pose bones hold and every object's matrix after it. 83 jobs, 7,349 snapshot rows equal
to the bit - the howitzer's two segments (`442..530/1, 305..441/2`, 226 frames) and fixtures for two segments, one
past the clip's end, overlapping ones (the snapshot is keyed by frame: 8 captured, not 12), more starts than ends
(the lists are zipped), a backwards segment with a step of 0, the contract path with its rebased keys, a range with
the step off, a part thrown past float32.

**The oracle was wrong, and is corrected**: to read matrices the dump called `view_layer.update()` between its
stages - and on the contract path that update EVALUATES the action the rebase has just rewritten, which the script
does not do there; the dump reported pose bones the script never has. Both calls are gone (the state they read is
current without them), everything of parts 2-4b still agrees, and the reviewer ran the script in ONE piece to 5b
with no dump code in between: byte-identical rows on 154 jobs. *Review before the PR* (an independent agent, 154
generated jobs, 61 argument strings): 5a held; it found (1) `BlenderEigen.InvertM4` inverting a matrix whose
determinant is NaN - Eigen asks `abs(det) > 0`, which a NaN fails, and gives the zero matrix; the port asked
`det == 0` (a part of 3e38 on one frame as the root-motion anchor: Blender bakes zeros, the port NaN) - fixed,
fixture `fire_huge`, planted; (2) Python's `int()` takes white space around the digits but NOT the separators
U+001C..U+001F that `str.strip()` removes: the port read a start the script dies on - fixed
(`BlenderDeployTests`); (3) AGAIN the reader's `-0.0` read as `+0` (9 of 70 fuzzed rigs differ in a held zero's
sign; no snapshot row did), now with a second importer rule beside it that is not traced (a node of translation
`[-0.739, -0.0, 0.0]` holds `+0, +0` straight after the import): in the backlog, not fixed here (fixed and re-measured
2026-11-07, the JSON grammar paragraph below). 9 planted defects,
all caught; the gate takes a snapshot row, a pose row and an object row out of the real dump, doubles each in place
of its neighbour, renames, truncates and turns a bit of each: every one must fail. Not held: a range Python reads
and `int.TryParse` does not (`1_0`, digits past ASCII, a value over int32) is left to Blender; an INFINITE key
(Blender clamps a written value to FLT_MAX). Next: 5b and 5c - they key with Blender's default BEZIER interpolation,
so its curve evaluation between two keys has to be ported - then 5d, which re-enters edit mode.

**The reader reads the JSON grammar itself: a ulp, not a sign** (2026-11-07). The backlog's `-0.0` entry, open since the
review of part 2b and found again by 5a's fuzzed rigs, re-measured. Newtonsoft's `JsonTextReader` and .NET's `double.Parse`
do read `-0.0` as `+0` on .NET Framework and on Unity's 64-bit Mono alike (a probe under the deploy drill's MonoHost: bits 0 on
every path), and `GlbReader.ParseToken` now reads RFC 8259 itself into Newtonsoft's tree - a float token through
`BlenderDeploy.ReadPythonFloat` (correctly rounded, the sign of zero kept, `1e400` to inf as `float()` gives it), an integer
token as a long, `NaN`/`Infinity` as Python accepts them, a repeated key last wins, what the grammar refuses (a comment, a
trailing comma, a bare control character, `01`, `.5`, `+1`) refused by position; the plugin does not compile the editor's
reader. But the sign of zero is UNOBSERVABLE through Blender, measured on `r22_negzero`'s 38 root nodes (a -0.0 in each slot
beside every sign pair of the other two, every signed-zero translation, every signed-zero unit quaternion, two MATRIX nodes,
a key held at -0.0): the importer's `rotation_after @ t` is mathutils' `column_vector_multiplication`, each component a
double sum that starts at +0.0 (`+0.0 + -0.0 = +0.0`), the quaternion chain absorbs it the same way, and the exporter's
`__fix_json` writes an integral float as an int (`-0.0` as `0`) - the "second rule" the 5a review left untraced is that seed,
which `BlenderPosedState.IdentityRow` modelled already; the plant (Newtonsoft's reader back) PASSED the drill on every one of
those shapes. What the reader did lose is a ULP: Unity's Mono reads about 1 in 4,000 shortest-repr tokens - the form
`json.dumps` and Blender's own exporter write - one ulp off, `double.Parse` and Newtonsoft alike (the probe over 385,313
random tokens: 91 wrong; over 800,000 tokens one double-ulp beside a float32 rounding boundary: 1,422 wrong, 6 crossing the
boundary, so the imported float32 location differs from Blender's by a float32 ulp). Those six tokens are `r22_negzero`'s
`RT0..RT5` translations and a unit theory: PASS (the decisions 236 jobs, the posed state equal bit for bit, the export 200 jobs' files equal); the plant FAILS: r22_negzero, 6 of 49 location sets differ, RT0 here -0.003120094 against Blender's -0.00312009384. Unit cases beside
them: the numbers (`-0.0` bits, `0.1` correctly rounded, the smallest normal and subnormal, 2^53+1 as an integer, over- and
underflow, the literals), a node's negative zeros read with their sign, strings with every escape and a repeated key, 20
refused texts; 2,562 tests. The stale `StrCaseCmp` entry beside it in the backlog is crossed out: fixed 2026-11-01
(PR #236) and held by `r8_names` since.

PR #261 review adds exact integer preservation beyond Int64 (BigInteger, including extras read/write/read), a 64-container
nesting limit (InvalidDataException before stack exhaustion), and cache invalidation for reader-dependent deploy, rig,
material extraction and prep output. Float correction compares exact BigInteger ratios with binary midpoints; at most
15 significant decimal digits and exponents -22..22 use exactly representable operands and one rounded double operation.
The original six Mono failures still pass, alongside ties-to-even, subnormal boundaries and fast-path edges: 2,577 tests.
An independent Python corpus of 110,958 finite float tokens (random binary64 round trips, short decimal fast-path values
and exact adjacent-double midpoints) matches every bit on .NET Framework and Unity's 64-bit Mono. Benchmarks in that Mono,
three warmed runs of the same 470,037-character scene with 10,000 translated nodes: 51–61 ms after the fix, 984–1,040 ms
in the PR's original implementation, 18–26 ms with Newtonsoft. These are JSON parse times, not whole-file import times.
The 10,000-value `1e-300` array (70 KB) falls from about 46 seconds to 33 ms. A separate Framework process now refuses
100,000 nested arrays normally; the original parser terminated it with stack overflow. Five standalone drill compile
commands also reference System.Numerics, as the editor and other reader consumers already do.

**Replacing `deploy_convert.py`, parts 5b and 5c: the barrel retarget and the leg scale** (2026-10-10). 5b
(`argv[5]` the ready frame, `argv[7]` the barrel scale): every bone with "barrel" or "cannon" in its name loses its
curves and gets two keys - the rest pose at `max(int(end / 2), 1)`, the ready pose with its turn and its move scaled
at the end. 5c (`argv[6]` the leg scale): every "leg" bone's quaternion is keyed at the first frame, at the spread
frame and at the end, slerped between the folded and the spread pose; its other curves go. `Result.Rekeyed` (per bone
ten channels of `ArmKey`: frame, value, both handles), `RetargetLog`, `AfterRetarget`. What had to be ported:
`keyframe_insert` (a BEZIER key, AUTO_CLAMPED handles, CONSTANT extrapolation; a key already on that frame is MOVED
by `new - old` in float32, `replace_bezt_keyframe_ypos`, which is not the new value to the bit), the handles
(`calchandleNurb_intern` for an fcurve: flat, a third of the way to the neighbour through `6 / 2.5614 * 2.5614`, a
lone key's at frame -/+ 1), `Quaternion.to_axis_angle` (`acosf`/`sinf` of the UCRT, the 0.0005 guard),
`Quaternion(axis, angle)` with the angle wrapped in float32, `Quaternion.slerp`, `clear_bone_channels` (the raw name
inside the escaped data path), `bone_of.values()` naming a pair-merged part's bone twice, and Python's `float()` (a
negative zero keeps its sign). `mode_set` evaluates NOTHING: after 5b a barrel bone holds the end pose assigned last,
not the curve at the ready frame. The oracle runs a FOURTH stage, to `# --- 5d.`: the log, every curve of the action
with its extrapolation and smoothing and every key with interpolation, handle types and both handles (`FC4`), what
the pose bones hold (`APB4`), every object's matrix (`O5`). 149 jobs, 4,460 re-keyed keys with their handles equal to
the bit: the howitzer (neutral scales only - no registry model scales) and a fixture gun through scales 0, 0.25, 0.5,
1.5, 2, 2.9, 3, -2.3, 5.9, 1e6, -0, ends 0, 1, 2, 24, 25, the ready frame before, on, between and past the new keys,
with a fire window, on the contract path with merged "Cannon" links and with a barrel under a turning turret;
three generated guns about general axes (names with a dot and brackets, a bone that is barrel AND leg, a leg turning
250 degrees, one standing still) and one whose ready poses are 0.001 to 0.06 degrees off the rest (the guard).

*Review before the PR* (an independent agent, 89 generated jobs through the real script): three defects, all
executed, all fixed and planted. (1) The port evaluated the animation at `mode_set('OBJECT')`; Blender does not -
the held pose after a barrel-only retarget with the ready frame before the end was the curve's, not the end pose
(`gun_held_*`, `wall_held`); with that gone the "ready frame inside the new segment" job no longer needs Blender.
(2) A replaced key was set to the new value; Blender adds the float32 difference - 1 to 10 ulp off past a 120 degree
turn, and `+0` where the value is `-0` (`gun_replace_*`). (3) `double.TryParse` reads `-0` as `+0` on .NET
Framework and on Mono (`gun_bs_negzero`, `gun_ls_negzero`: six curves, and the log's `x-0.00`). 27 planted defects:
26 caught; the one that is not - an evaluation after the LEGS are keyed - is equivalent (every frame set there lies
on a key whose value is the one held). The gate takes a Bezier curve, a pose row and an object row out of the real
dump, removes, doubles, renames and turns a bit of each, and removes the log line: thirteen checks, each must fail.

*Review of PR #141*: barrel and leg scales use the correctly rounded Python double even where .NET Framework's
`double.TryParse` differs by one ulp. `gun_ls_decimal` holds the log's `x0.39` for `0.39499999999999999` (the old
conversion printed `x0.40`), and `gun_bs_decimal` uses the same scale in the barrel retarget. Unit cases hold the
parsed bits near decimal rounding boundaries, exact binary midpoint ties (including a power-of-two boundary),
subnormal and normal transitions, underflow and signed zero. The parser corrects the runtime's estimate by comparing
the exact decimal input to the adjacent doubles' exact midpoints; unsupported Python forms still fall back.

Left to Blender from the bake on, by name (`BAKELEFT:` jobs, `BlenderDeployTests`): a frame set strictly INSIDE a new
Bezier segment (a negative end with a leg scale; the evaluation needs Blender's cubic solver and comes as its own
part - the export samples every frame, so it must); a middle key that is no extreme of its neighbours (the
smoothing solver; 5b and 5c cannot make one: two of a leg's three values are equal); a barrel scale that takes a
value past a float (the location's setter clamps to FLT_MAX); a scale Python's `float()` reads and the port does
not (`inf`, `nan`, `1_0`, digits past ASCII); a leg scale outside 0..1 (the script itself dies in `slerp`); a
barrel or leg bone with a quote or a backslash in its name, or past ASCII. Not held: a new curve takes its
smoothing from the USER PREFERENCE "F-Curve smoothing" - the port is the default's (CONT_ACCEL), the drill asserts
the dump says so, and a Blender set otherwise would differ; the curve's group name and the keys' type are not
compared. Next: the Bezier evaluation between two keys, then 5d.

**Replacing `deploy_convert.py`: the Bezier evaluation between two keys** (2026-10-10). `editor/BlenderFCurve.cs`:
`fcurve_eval_keyframes` for Bezier keys - the key search with its 0.0001 frame threshold, the "all at one height"
shortcut, `BKE_fcurve_correct_bezpart` (a handle longer than the keys are apart is cut back), `findzero` /
`solve_cubic` (the time solved for the curve parameter in DOUBLE: Cardano through the C runtime's `exp`, `log`,
`acos`, `cos` - `BlenderTrig` calls ucrtbase's - the FIRST root in -1e-10..1.000001 in the formula's order) and
`berekeny` (the value's cubic in FLOAT). `EvalArm` uses it for every re-keyed bone; the "frame inside a Bezier
segment" fallback of 5b/5c is gone (`gun_end_negative` and four more jobs are decided here). Two oracles:
(1) `blender_bezier_dump.py` - Blender's own `FCurve.evaluate()` on generated curves stored RAW (the extrapolation
set first and the keys through `foreach_set`: handles pointing backwards, keys out of order, two keys on one frame,
a first key without a handle and a second 2^100 away, exactly quadratic time curves, double roots placed by hand,
thirds on whole frames, spans to 1e30, infinities) - `deploy.exe --bezier`: 5,408,360 values of 56,016 curves equal
to the bit over four seeds (the gate runs 6,000 curves and requires 16 named branches to be reached); (2) the
decisions dump ends with a frame SWEEP (`SW` rows: what every pose bone of the new armature holds, frame after
frame - over the range, about the barrel's mid and end key and the ready frame wherever they lie, across the
segment, at the frame limits, and back again): 162 jobs, 217,635 swept rows equal, 57 jobs with a frame between two
Bezier keys; `Result.ArmAt`. The drill makes the SAME frame list and takes no other.

*Review before the PR* (an independent agent; 287 + 44 + 10 + 38 generated jobs through the real script, 4 million
raw curve values): no value differed. Eight notes, all acted on. (1) My oracle claim "Blender does not store a
backward handle" was FALSE: the dump set the extrapolation last and that setter sorts the keys and recalculates the
handles - the generator is now the reviewer's raw one, and two branches I had called unreachable are reached
(1,602 and 17,572 hits a seed). (2) The drill replayed whatever frames the dump named: a dump with a frame taken
out, its tail cut off or its frames reordered passed - the list is now recomputed and compared; planted in the
gate. (3) The Bezier drill counted curves, not values, and skipped unknown rows: the end row counts both, an unknown
row fails; planted. (4) My uncaught plant "the last-frame probe does not evaluate the armature" is caught by a new
fixture (`gunnery_signs`: a bake that keys -0, a fire window ending on such a frame). (5) `Math.Acos` is not
ucrtbase's `acos` on 98,216 of 20 million doubles, but the solver carries it into the float 4 times in 576 million
evaluations: those four rows are FIXED rows of the dump and catch the plant. `Math.Exp` and `Math.Log` gave the same
double as ucrtbase on 20 million samples each: the port calls ucrtbase's all the same, but no drill can tell.
(6) Without the 64-bit Windows C runtime (`BlenderTrig.Exact` false: 2 of 19,078 values differ under a 32-bit Mono)
the conversion went on silently: a barrel retarget or a leg scale is now left to Blender there. (7) The sweep
stopped at frame 3000: now about the keys wherever they are (ends of 5000, 65537, -5000 in the gate; the reviewer
ran ends to 40,000,000). (8) A NaN's sign is not portable (which of two NaNs survives follows the compiler's
operand order): the Bezier drill holds a NaN as a NaN. Very large finite barrel scales can also overflow the
intermediate Bezier coefficients and produce NaNs during conversion; the pose oracle compares their bits on
the tested Windows runtime, without asserting that their signs are portable.
39 planted defects: 35 caught; the four that are not are equivalent - `exp` and `log` (above), `2*a*a*a` grouped
the other way (a factor of two is exact), the linear root divided in float (a float quotient rounds the same from
double).

Not held: five branches no curve reached, ported from the source only - a quadratic time curve's zero
discriminant, the 1e-8 key test after the search, the segment miss, two keys on one frame INSIDE the search (a
doubled frame is found as a key), no equation left; 64-bit Mono (Unity's own runtime: only a 32-bit `mono.exe` is
at hand - the drills run on 64-bit .NET Framework); NaN or infinite key FRAMES and sub-frames (the script sets
whole frames); the smoothing solver for a middle key that is no extreme (still left to Blender; 5d needs it).
Next: 5d.

*Review of PR #142*: the last-frame probe now clamps requested frames to Blender's scene bounds before both
object and baked-armature evaluation. Two unit regressions expose the old baked-key subtraction overflow at
`int.MinValue` on a clip starting at frame 24, and evaluation past the scene limit at `int.MaxValue` on a
re-keyed barrel. The sweep's generated neighbours are clamped to Int32 before consecutive deduplication on both
sides of the oracle; four real-script fixtures cover minimum/maximum end and ready frames. The raw-curve oracle
also checks sequential curve ordinals and each curve's ordered `TIMES` requests: replacing a sample by another
equal value no longer preserves a passing result just by preserving totals. Five additional negative controls
cover replaced samples and curves, missing requests, and rows or a second end marker after the end. Validation:
1,435 unit tests, 162 conversion jobs with 217,635 swept rows, 90 additional generated conversions with 152,615
swept rows, and 579,367 raw values from a second seed, all passing. Three further extreme finite-scale jobs match
Blender, including the NaN interpolation case above. The existing missing `SiegeHowitzersCar` source is still
reported as untested.
The pre-push run also exposed parallel error-log interference in `FormationCollisionTests`: its capture now
observes the synchronous action's thread. A regression emits an error from another thread and one from the
action, proving that the former is ignored and the latter still reaches the assertions.

**Replacing `deploy_convert.py`: the handles of automatic keys** (2026-10-10). The script's step 5d keys its
RecoilArm with a turn that rises and falls: its keys are no extremes, and their handles come from Blender's
smoothing solver - until now such a key was left to Blender. `BlenderFCurve.RecalcHandles(keys, constant)` is
`BKE_fcurve_handles_recalc` for Bezier keys whose handles are all AUTO_CLAMPED under the default smoothing
(CONT_ACCEL): `calchandleNurb_intern` (each handle a third of the way in time; an extreme key and, under CONSTANT
extrapolation, the two ends flat; a handle stopped at its neighbour's height turns the other with it), then
`BKE_nurb_handle_smooth_fcurve` - every run of free keys between two locked ones is a tridiagonal system
("no jump in acceleration"), solved in DOUBLE (`BLI_tridiagonal_solve`), re-solved with every handle that overshoots
its limit locked there, and a locked handle that wants back released, twice at most
(`tridiagonal_solve_with_limits`). Under LINEAR extrapolation the ends are free and their outer handle mirrors the
solved one. `BlenderDeploy`'s `Insert` calls it; the "key between a lower and a higher neighbour" fallback is gone.
Two oracles, `deploy.exe --handles`: (1) `blender_handles_dump.py` - generated curves built four ways (stored and
`FCurve.update()`, `keyframe_points.insert()` in and out of order, stored raw with doubled frames and
`handles_recalc()`): both handles of 2,409,595 keys on 80,000 curves equal to the bit over four seeds (the gate
runs 6,000 curves, including two fixed rare-release shapes, and requires 15 named branches);
(2) `blender_keyframe_insert_dump.py` - the real thing,
`pose_bone.keyframe_insert` on an armature the way step 5d keys its arm, every curve written after EVERY insert:
320,970 keys on 17,666 curves equal (the gate runs 40 key sequences). All 162 conversion jobs still pass.

*Review before the PR* (an independent agent; 4.9 million keys through the real `keyframe_insert`, 2.4 million
more on its own shapes - every two- and three-key sign pattern, systems of 5,000 unknowns, up to 13 re-solves of
one system, denormals, frames an ulp apart): no value differed, and NOTHING of an earlier insert survives in the
handles - each state equals one calculation from the keys alone (the first pass rewrites all four coordinates of
every key, so the 0.001 clamp of old handles and the shift of a replaced key leave no trace). Five notes, all acted
on. (1) BLENDER ITSELF is not deterministic for two keys on one frame at a chunk boundary of its parallel first
pass (a key's thread marks its doubled neighbour while that neighbour's thread resets the mark): the same 520-key
curve gave two results, 35 and 5 of 40 runs. `keyframe_insert` never leaves a doubled frame; the generator makes
long curves by update and by insertion only, never raw (I then made it do so by mistake and measured the same: 23 keys of 4 curves differed, and one of six identical runs gave another dump). (2) A NaN's sign differed on keys past float32: the
handles drill now holds a NaN as a NaN, as the Bezier drill does. (3) My claim "both handles cannot be stopped at
once" holds for finite keys only (9,481 hits on overflowing ones; the port keeps C's left-first order, the results
are equal). (4) Every curve is judged on its own, so a dump that holds fewer curves is still consistent: the gate
now requires the count it asked for; the real-`keyframe_insert` oracle is in the gate. (5) Only a new curve's
SMOOTHING follows the user preferences (handle type and interpolation do not, measured); the script reads factory
settings and the drill refuses a dump that is not CONT_ACCEL. 41 planted defects: 34 caught; of the seven that are
not, five are equivalent (`6 / 2.5614 * 2.5614` IS 6 in float; the left-first order on finite keys; the clamp of
a flat step; the two-unknown form when nothing cycles; the last key's ratio, which is 1) and two were mutations
that changed nothing.

Not held: `bezier_calc_handle_adj` scaling a fixed end handle to fit (dead with AUTO_CLAMPED keys alone: the
reviewer's argument and 900,000 raw curves); other handle types, a Cycles modifier, smoothing NONE. Next: 5d itself.

*PR #143 follow-up*: fixed Blender 5.1.2 oracle rows (seed 1, curves 903 and 18282; 12 and 40 keys) now
hold a handle released a second time and one kept after two releases in the unit tests. The handles generator
reserves its first two curves for these shapes, reading only their frame/value inputs and recalculating the
handles in Blender; the gate requires both branches to be reached. Unity 2021.3.1f1's actual 64-bit embedded
Mono also passed 195,174 keys on 2,938 independent curves in an isolated batch-mode project: exhaustive small
sign patterns, signed zero, extreme finite values, and curves up to 5,000 keys. Both rare fixtures also passed
inside Unity (two second releases and one handle kept after two releases). Limiting a handle to only one release
in a temporary copy of the solver made the fixed oracle reject two differing keys. No handle differed in the
unchanged solver.

**Replacing `deploy_convert.py`, part 5d: the recoil tail** (2026-10-10). The script's step 5d reads the source's own
kickback - each barrel/cannon node's world matrix at the aim frame and across the first fire segment (`argv[8..10]`:
start, end, step) -, picks the tube that moves most, freezes its cradle at the aim and takes the clean slide, scales
it (`argv[11]`), derives an arc radius from a slam in degrees (`argv[14]`, or a legacy radius `argv[12]`, or 1e9 for
none), and in EDIT mode puts a `RecoilArm` bone between the tube's root and its parent (head at the pivot, a capped
radius away, tail ten along the arc axis). Leaving edit mode REBUILDS EVERY BONE from its edit bone (head, tail, roll
0): the tube's subtree lands an ulp off its old rest (measured: 5 of the howitzer's 26 bones change, 2 of the
fixture gun's 6). The arm is then keyed: the identity at frame 0 and the deploy's end, one key a window frame with a
quaternion about the arc axis in the arm's own frame (`theta = -|slide| / R`, the sign from the slide direction, the
quaternion negated when it turns away from the previous key), the same backwards and `argv[13]` times slower for the
return, the identity to settle. `BlenderDeploy`: `Result.Recoil` (every matrix, vector and angle the script's own
variables hold), `RecoilLog`, `ExitAtRecoil` (no tube to pick: the script's `exit(1)`), `BonesAfterRecoil`,
`AfterRecoil`, `ArmPoseAfterRetarget`; `BlenderDeploy.PoseMatrices` (`BKE_pose_where_is` over the script's bones);
`PyFormat.General` (Python's `%g`, correctly rounded on the exact value - the log prints the slide scale and the
radius with it). What had to be ported beside: `Vector.length` and `.dot` (float32 products summed in a double from
the last component), `Vector.normalized` (the SQUARES in double - `len_squared_vn`, not `dot_vn_vn`: one ulp on the
slam fixtures until measured), `cross`, `Vector * float` (the scalar a float32), `Matrix.to_3x3().inverted()` (the
adjugate over the float32 determinant), `max()` (the first of equals), `peak.length or 1.0` (a zero of either sign is
false), `range(rs, re + 1, step)` both ways round, and the order of the script's own checks (a gun without a tube
exits BEFORE the frames are listed: `fire_backwards` found it). The oracle runs a FIFTH stage, to `# --- 6.`: the log,
the exit, the script's death (`DIES5`: a matrix without an inverse), every measurement (`R5`: frames, names, scalars
as float64 hex, the aim and home matrices, every source matrix of every window frame, every slide vector, the peak,
the directions, the pivot, `Cbar3`, every theta), the bones rebuilt (`RBONE5`), the action with the arm's curves
(`FC5`), what the pose bones hold (`APB5`), their pose matrices (`PM5` - only where the step evaluated last:
`pb.matrix` is what the LAST evaluation left, a dropped scale curve lingers in it, so a job without the step would
compare a stale matrix), the scene (`O6`); the frame sweep now walks the arm too. 192 jobs, 0 failed: the howitzer
(its arm 91 keys a channel, slam 0, no return) and fixtures through a slam of 5 and -3 degrees (the radius derived,
the kick down and up), a legacy radius, the return at x4, x2 and none, a step of 2 (the window's end appended), of 3,
one past the window, a slide scale of 2, 0 (treated as 1, logged) and -1.5, a window past the clip (no slide: a
zero arc axis, the arm a zero-length bone elongated by 2e-6), a window run backwards, a tube that slides straight up
(the arc axis from the second cross product), a barrel that is a root part (the cradle is the tube), merged "Cannon"
links on the contract path (a bone named twice among the recoil bones), a gun without a tube (the exit, 12 jobs
take it) and - left to Blender from the bake on - a tube whose scale is zero at the aim frame (`Matrix.inverted()`
raises; the script dies, `BAKELEFT:gun_recoil_dies`). 2,428 measurement rows, 203 arm curves on 29 jobs, 340,553 swept
pose rows equal to the bit. Not held: a step the script reads as 0 ("00": `range` refuses it - "0" itself switches the
recoil off before the step), a return key past int32 (`keyframe_insert` takes a float), a slam Python reads and the
port does not (`nan`, `inf`): all left to Blender by name (`BlenderDeployTests`); the step's default of 2 is dead
(an empty `argv[10]` switches the recoil off first); the ROTATION MODE of the new arm's pose channel is not read -
within 5d nothing depends on it (its one matrix read is at the identity) and 7c sets every bone to QUATERNION.

*Review of PR #144*: finite negative radii such as `-1e39` and `-1e300` overflow the float32 edit-bone pivot
(positive radii are capped at 1000). Blender then fails to invert the rebuilt arm's pose matrix, while the port
previously continued with NaNs. Radii below `-float.MaxValue` now fall back explicitly. Unit assertions and two
`BAKELEFT:` oracle jobs hold the regression; a `1e300` positive-radius control remains supported. An additional
48 independent jobs check extreme slide scales, slam angles, radii and return slownesses against Blender.

*Review before the PR* (an independent agent; 222 generated jobs through the real script, 11,043 measurement rows
and 266,781 swept rows equal; 120,005 doubles through `%g` and `%.1f`, equal): ONE defect - a legacy arc radius of
ZERO (`argv[12]` = "0", "-0", "0.0" with the slam empty or 0): the script divides by it (`theta = -length / R`) and
dies, the port went on keying `-inf`/`NaN` thetas - fixed (left to Blender by name), fixtures `gun_recoil_arc0` and
its slam-0 twin. Holes it found in the GATE, now fixtures: the cradle that IS the tube (a root cannon, a tube under
a static mesh: my `gun_recoil_root` did not reach that branch - its driver was the sliding tube, whose parent bone is
the barrel), the same under a hull that travels (the root-motion anchor), three recoil bones deep (the arm between
Barrel_A and Barrel_B), parts already named RecoilArm (the bone is RecoilArm.002), the deploy's end before frame 0
(the kick crosses the identity key), the arc axis's 1e-4 threshold a hair under and over, and the script's deaths
on a window run backwards for a positive step, on a start without an end, on a cradle whose scale is zero at a
window frame off the aim. The frame SWEEP never reached the tail's end (the arm's return and settle were judged by
their keys and handles only): it now walks the kick's end, the settle and nine points of the return, and runs for a
recoil without a retarget too. The drill named the wrong cause when the script died and the port went on (a missing
pose-matrix row before the death): the death is reported and the rest skipped. Measured on the way: every pose
channel's rotation mode is QUATERNION from the start (a zeroed channel is ROT_MODE_QUAT), `pb.matrix` of the arm
follows its keys after a frame_set, `mode_set` evaluates nothing (the held -0 jobs agree). Not re-planted after the
fix (the fix is one fallback line with its own BAKELEFT fixtures). Noted, not held: the port leaves to Blender what
Python's `float()` reads and it does not (`1_0`, `inf`, `nan`, `1e400` as a slide scale: the script goes on with
`xinf`, `xnan` in its log), a return slowness or a deploy end whose keys pass int32 (the script keys floats), and a
recoil bone name past ASCII (read, never executed: no fixture reached it); the bone ORDER after the rebuild (the arm
takes the tube root's place in its parent's child list) is not compared - nothing in 5d depends on it, the export
may.

**Replacing `deploy_convert.py`, part 6: the bind** (2026-10-10). The script's step 6 sets the bind frame, then for
every mesh (`bpy.data.objects` order, the culled gone) finds its nearest animated ancestor - itself included - in
`bone_of`'s keys before any mesh is detached. Resolving targets inside the bind loop used to make object-name order
decide whether a nested mesh moved: detaching an unanimated intermediate mesh erased its child's path to the animated
ancestor, so that child bound to StaticRoot. Targets are now captured against the original hierarchy in the script and
the port. Four unit cases cover both name orderings under ordinary and pair-merged ancestors; the live `bind_nested`
and `bind_nested_reverse` fixtures hold both orderings to Blender. Each mesh is then detached (`parent = None`: the
parent inverse is the identity again, a bone parenting dropped),
folds its world matrix into its vertices (`mesh.transform`), gives it ONE vertex group over every vertex at weight 1,
an Armature modifier, and puts it under the armature at the identity (`BKE_object_apply_mat4` through the armature's
inverse). `BlenderDeploy`: `Result.Bound` (per mesh: its group, its datablock, the matrix folded in, the vertices after
it, the custom normals), `BindLog`, `MeshData` (every datablock with its users), `AfterBind`, `ArmPoseAfterRecoil`;
`BlenderDeploy.ImportedMesh` (the importer's vertices and custom normals of an unskinned mesh, BlenderReduce's
reading). Measured, not read: until 2026-11-09 `anim_ancestor` returned the PART'S NAME, so the group was named after
the part, not its bone - a pair-merged link's group named NO bone, its vertices rode the exporter's static neutral bone,
and the wall fixtures' and the T-62's riders never deformed (the script's own bug, fixed in the script and the port
together: the group names `bone_of[part]`, a merged link's mesh shares its neighbour's bone - the cover row *a
pair-merged part's mesh bound to its neighbour's bone*; a group that names no bone is a FAIL of the job since); a group
name holds 63 bytes (`bind_longname`: an ASCII and a two-byte name cut); a shared datablock is
copied and the copy numbered by `namemap_get_name` (Plate -> Plate.001 and .002, the last sharer keeps the original;
from Plate.001 the copies count on; a stripped sharer let go of its user); `mesh.transform` is `math::transform_points`
((x c0 + y c1) + z c2) + loc in float32, no FMA) and it SKIPS a matrix within 1e-6 of the identity on every entry
(`skip_transform`: four jobs kept the importer's -0 where the product gives +0; `bind_near` holds both sides of the
threshold); the custom_normal attribute is INT16_2D and `transform_custom_normal_attribute` leaves it alone (float3
only); the armature stands at the EXACT identity at the bind frame in every job (it is set there after the anchor
parenting, and hull x inverse rounds to I), so every bound mesh's own transform is the identity too. The oracle runs
a SIXTH stage, to `# --- 7.`, BEFORE the last-frame rows and the sweep (they see the bound scene): the log, the
death (`DIES6`), per mesh `BIND` (group, datablock, users, parent, parent type, transform, parent inverse), `VG6`
(group names, the weights' census), `MOD6`, `V6` (every vertex position hashed, float32 little-endian) with `VX6` (64
sampled vertices in the clear), `N6` (the attribute's type, domain, count, hash), `DATA6` (every mesh datablock with
its users), `O7` (every object after an update). 204 jobs, 0 failed: 3,489 meshes bound, 52,434 vertices, the T-62's
140 meshes from 11 shared datablocks among them. Fixtures: a datablock shared by three (two copies numbered), the same
from a numbered name, the same with a sharer stripped, a mesh under a mesh part and one two static meshes below a
part, file normals under an uneven mirrored matrix, no mesh at all, names past 63 bytes, the root-motion anchor at
the bind, the skip threshold both ways. Planted: 32 in the port, 30 fail the drill (the skip threshold at 1e-5 and 1e-7, judged on the translation alone, or not applied: `bind_near` catches each); the two that do not bypass the
armature as the parent of the bound mesh, and the armature is at the identity in every job (equivalent in practice;
the rule is `BKE_object_apply_mat4`'s, drilled under 2b with arbitrary parents); one planted equivalent (a mesh's
parent inverse kept: the importer gives a mesh none) was dropped. The first plant run found the DRILL reading the
parent and parent type as constants instead of the port's state - two plants passed; every field of a row now comes
from the port. The gate tampers the bind rows (missing, doubled, renamed, cut short, one bit or hex digit off), the
log line and a claimed death. LEFT from the bake on, by name: a surviving bone shape (the dugout canoe - strip list
"camera" -, `small_strip`, `bones_norig`: the icosphere's vertices are Blender's primitive). Not held: the order of
`bpy.data.meshes` (compared as a set: nothing later reads it); a mesh with a parent inverse of its own (the importer
sets none); whether the exporter writes the merged links' bone-less group (step 8).

**The role clips' handles, once per curve (2026-11-09).** The script's `keyframe_insert` recalculates a curve's
handles after every key; the port used to as well, which made 7c a square of the frame count - 34 of the T-62's 41-second
conversion. `BlenderFCurve.RecalcHandles` reads nothing but the keys' frames and values, so the handles after the last
insert equal one pass over the finished curve: the port keys every role first and recalculates each touched curve once.
Held by a unit test (per-insert against once-at-the-end, bit for bit, over ascending, descending, shuffled and re-keyed
sequences) and by the export drill's bytes (the role clips are in the file). The T-62's conversion: 41.8 s -> 6.4 s under
Unity's Mono; the port's phase laps come out as `TIMING` rows of the in-process drill, as `[Factory] <name> deploy
timing:` Console lines in a bake, and from `bash tools/deploy_time.sh <model> [oracle.glb]` - one recorded conversion
under Unity's Mono with the drill's own compile, the wall time and the laps (the tool to run BEFORE guessing where a
conversion's time goes).
PR #276 review added `Tests/test_deploy_time.py` to CI and the push gate: the real wrapper is exercised with fake
compiler/runtime processes, without Unity or Blender. Runtime failures and byte mismatches must return nonzero;
a missing oracle must fail before conversion; only the expected empty-oracle mismatch may supply the timing warm-up.
Each run retains separate compiler, job, oracle and output artifacts under the printed `ARTIFACTS` directory, so
reruns and concurrent invocations preserve existing files. `HAF_UNITY_PROJECT` overrides the project, with the old
`HAF_PROJECT` spelling retained as a fallback; `HAF_BUILD` selects the parent of the isolated artifact directory.

**Replacing `deploy_convert.py`, parts 7, 7b, 7c: the purge and the role clips** (2026-10-11). Step 7 removes the
animated empties (a removed part's children are roots with the transform they held; the meshes are under the
armature by then; an imported armature that is a part goes too), 7b clears every other object's animation, removes
every action but the armature's and renames it "deploy", 7c samples the baked deploy frame by frame into role actions
keyed with `pose_bone.keyframe_insert`: unfold (fmin..deploy end), fold (backwards), folded (the rest frame twice, or
the wheels spun: argv[17..20] bones, axis, frames, degrees - Euler keys about the local axis nearest the axle, XYZ
mode, every key of the role LINEAR), deployed (the end twice), recoil (the pristine fire window with the slam layered
on the RecoilArm, the window played back `argv[13]` times slower, the later segments appended with their step).
`BlenderDeploy`: `Result.Finish` - LAZY: what an object holds after 7b is what the LAST evaluation left, and the
oracle sweeps frames after the bind, so the drill runs Finish after its sweep and the Factory will run it right after
Decide -, `Log7`, `Objects7` (copies; `Objects` stays the pre-purge list), `Actions7`, `AfterPurge`, `BoneOrder`,
`RoleFallback`, `RoleLog`, `Roles`, `ActiveAction`, `ArmPose7`; `Obj.Eul`; `ArmKey.Interpolation`;
`Mat3ToEulXYZ`, `QuatToEulXYZ` (hypotf, atan2f from the C runtime). Measured, not read: the armature is unparented
after the bake already, so step 7 moves nothing; `arm.data.bones` after the recoil is the edit list's order nested
depth-first (the RecoilArm the last child of the tube root's parent) and the pose channels follow it - the drill now
checks that order on the RBONE5 rows; `arm.matrix_world = Identity` leaves the armature's Euler Y at MINUS zero
(`mat3_normalized_to_eul`); `pb.rotation_mode = 'XYZ'` CONVERTS the held quaternion (normalized in place) into the
Euler angles (`BKE_rotMode_change_values`: found by `wheels_negative`, where no key overwrites them); the role curves
are Bezier, AUTO_CLAMPED, CONT_ACCEL, extrapolation CONSTANT; the bind's apply is the value the animsys compares the
next evaluation against (`bind_longname`: a mesh part kept the apply's +0 where its curve says -0 - the port's pose
history had to take the apply, `pose.Write`). The oracle runs two more stages AFTER its sweep: the purge (`LOG7`,
`DIES7`, `OBJ7`, `ACT7`, `E7` - mode, location, quaternion, Euler, scale as held -, `O8` after `frame_set(fmin)`,
7c's first act) and the role clips (`LOG7C`, `DIES7C`, `ACT7C` with slots, `FC7C` every curve of every action with
handles and interpolation, `ACTIVE7`, `APB7` with the mode and the Euler angles). A span past 20,000 frames is not
run by the oracle (`SKIP7C`: the script would key for hours - `gun_end_max` would never finish) and the port must
leave such a job by name; the script's own death (a deploy end before the bind frame: the snapshot it never took,
`KeyError`; a wheel count of 0: the division) likewise - a job so left is marked `ROLELEFT:` and compared through the
bind and the purge. 217 jobs, 0 failed: 4,787 objects after the purge, 92,622 role curves, 2,295,177 keys to the
bit; the T-62's 124 bones in five roles, the howitzer's recoil role with its epilogue. Fixtures: the wheel spin with
the axle by AUTO (12-vertex rings), forced to Y and Z, a bone found by a substring and one not found (logged), 8
frames of -180 degrees, a negative count (no keys, the mode set and the quaternion converted), a wheel named twice,
a wheel past ASCII found by its exact name, with the recoil; the span guard; ROLELEFT: `gun_end_65537`, `gun_end_max`,
`role_span` (the span), `gun_end_min`, `gun_end_minus5000`, `gun_end_negative*`, `gun_gen*_negative`,
`gun_recoil_end_m8/m4` (the KeyError), `wheels_zero` (the division), `wheels_nonascii_sub` (Python's lower case of a
name past ASCII, sought by a substring).

PR #146 review regressions: wheel angles `2e40`, `-2e40`, `1e300` and `-1e300` hold the RNA
`rotation_euler` clamp to +/- FLT_MAX, including intermediate keys, handles and the held pose. Counts of
20,000, 30,000 and Int32.MaxValue are `ROLELEFT:wheels_span_*`: the folded clip holds N+1 poses and must reach
the 20,000-frame guard before allocating keys. The oracle skips those wheel clips too; a count of Int32.MaxValue
with no requested wheel remains a fully compared control. Nine unit cases cover both fixes and finite-angle controls.
Review validation: 1,488 unit tests pass; 104 independent Blender jobs compare 13,552 role curves and 193,720 keys
without a mismatch (including shifted bind frames and recoil settle extremes with multi-segment epilogues).
Removing either fix makes its matching one-job oracle regression fail; both intact controls pass.

Planted: 41 in the port, 41 fail the drill (the parts removed by their action,
a removed part's child under the grandparent, the armature's action cleared, the action's name, the Euler sign, the bones'
order, the span guard both ways, the snapshot's KeyError taken as the identity, unfold a frame late, fold not reversed,
folded and deployed keyed once, keys at the source frame, a bone born after the snapshot zeroed, the arm's location held,
the slam into the return, the palindrome's last frame, the return without its switch, the epilogue's step and end, the
peak the last of equals, the settle's default, the decay not mirrored and in float, theta in float, the axle's sign, the
local axis by the signed dot, degrees not in radians and in another order, the keys left Bezier, the mode left
QUATERNION and the mode change without the conversion, the last wheel frame short, the substring search case-sensitive,
the verts threshold, the thin extent the last of equals, the verts through the local matrix, the held recoil keyed once,
the count's default, the active action the last role). A plant that raises the span guard HANGS the port on
`gun_end_65537` (the quadratic keying the guard prevents): that direction is judged by the other jobs only. The gate tampers the purge and role rows (missing, doubled, renamed,
cut short, one bit off), both log lines, the active action, and claims a death or a skip; each must fail, replayed
locally against the gate's reasons before the push. Not held: an Euler-mode object given a rotation other than the
identity is now extracted by the real function, but only the identity is reached (the armature); the order of the
curves within a role action (compared as a set; the export may read it).

**Replacing `deploy_convert.py`, part 8a: the export's structure** (2026-10-11). The script's last step trims the scene's
frame range to argv[2]..the recoil tail's end (or argv[3]), purges every object but the meshes and the armature, de-animates
any bone with a key that is not finite or beyond 1e6 in any action, and calls `export_scene.gltf` (GLB, animations,
frame range, Y up; the exporter's defaults otherwise). The oracle for it is the GLB itself: `tools/deploy-drill/
blender_export_dump.py` runs THE WHOLE SCRIPT per job and reads the file it wrote back row by row (`LOG8`, `SCENE`,
`NODE` with children, mesh, skin and transform bits, `SKIN`, `IBM`, `MESH`, `PRIM` with the material, the mode, the
indices' count and hash and every attribute's count, type and hash, `MAT`, `IMG`, `TEX`, `ANIM`, `CHAN`; `EXIT8`,
`DIES8`). It runs in `EXPORT_JOBS` Blender processes (8) BESIDE the decisions dump, on every job the port does not leave
before the export (a ROLELEFT job is not run: the whole script keys its role clips for hours - two such jobs held two
processes until they were killed, 2026-10-11). `editor/BlenderDeployExport.cs` (`Build`, after `Finish`) makes the
structure from the port's state and REUSES the prep step's exporter ports: `BlenderExport.MeshPrimitives` over the bound
mesh (the folded vertices, the importer's faces, UVs, colours, custom normals and sharp faces, ONE vertex group at
weight 1; `BlenderReduce.Reduce` at ratio 1 with `mergeUvs: false` - the script applies no modifier),
`VehicleProbe.ExporterTrs` (joints without the snapping), `InvertedSafe` for the inverse bind matrices,
`NeutralBone`. Read in the exporter and measured on its files: the serializer numbers a node AFTER its members
(children, then mesh, then skin), so the first mesh node's skin reaches the joints - each bone after its bone children,
the neutral bone last - before that node; the skin's joints are pre-order (the `BoneOrder` of part 7); the armature is
last; a mesh node has no transform of its own; a bound mesh without a triangle (a line) is a node without a mesh and
without a skin; a vertex group that names no bone puts every vertex on the `neutral_bone` the exporter adds once (the
rule stays ported; until 2026-11-09 a pair-merged PART's group did, 13 jobs - since the fix every group names a bone,
and a job that still needs the neutral bone FAILS); with no mesh with a triangle the skin is still written, unused; the
materials are numbered at first use along the walk (BlenderNames.MaterialOf); every glTF scene but the default one is
a Blender scene of its own (`scene.name or "Scene %d"`, numbered where taken) and is written empty after the purge
(`r2_scenes_nodefault`); an action without a curve is no animation (`wheels_negative`'s folded role); the trim's two
assignments go through the RNA setters (each value clamped to 0..1048574, the other end pulled along when crossed:
`gun_recoil_backwards` prints 0..0 for a tail that ended at -15); images are the source's own bytes (the 24 of the
howitzer); the sanitize line is printed always. Found and declined by name on the way: a TRIANGLES primitive whose
corner count is not a multiple of three (the importer's last face takes the leftover corners as an n-gon, which the
triangle layout drops - `BlenderReduce.FallbackReason`, so the prep declines it too; the `wheels_twice` tail wheel had
8 vertices and is a 9-vertex ring now). `deploy.exe --export`: the export step's log lines, the scenes, every node row,
every skin and inverse bind matrix row, every mesh and primitive row (the material index included), the animations'
names, each animation's channel and sampler count (three per bone). An independent reader went through the port
against the exporter's source BEFORE the PR and found two rules the 192 jobs never exercised, both run through Blender
before they were believed: `export_frame_range` cuts every action to the trimmed scene range (`action.py`: the action's
range, int(first key)..int(last key), against `scene.frame_start..frame_end`; the sampler keys `while frame <= end`), so
a deploy from frame 5 drops "deployed" and "folded", keyed at fmin and fmin + 1 alone (`small_start5`); and the skin no
node uses is written only with ZERO mesh objects (a line mesh alone carries the armature modifier: no skin at all,
`r5_lines_only`) and only from the LAST scene the exporter gathered (`export.py` reads the vtree the last scene left:
a second scene "Zoo" after "Scene" leaves no skin, "Alpha" before it keeps it - `r2_scenes_nomesh_zoo`, `_alpha`).
Also from the review: the script keys its garbage bones by `data_path.split('"')[1]` (a bone name with a quote maps to
its escaped prefix, and a sibling sharing it loses its curves too) - ported, no fixture; `need_neutral_bone` is decided
over every bound mesh's vertices, a triangle or not (`prepare_data`) - ported from the source, no fixture (it needs a
pair-merged line mesh); a material read with two sets of UV indices (written twice by the exporter) and a vertex
attribute that is not finite (`validate` resets it) are left by name; the importer's bone-shape icosphere, which the
exporter filters out, never reaches the export (the bind leaves such a job to Blender already); the deploy action
with every curve taken by the sanitize is left by name (its range without curves is not modelled). 197 jobs, 0 failed:
181 exports compared (15 stop before it: the script's own exits; `EXPORTLEFT:bind_ngon` left by name), 6,895 nodes,
3,230 joints and inverse bind matrices, 3,477 meshes with 3,478 primitives and 55,183 vertices (positions, normals, UVs,
joints, weights and indices as bytes), 930 animations. Fixtures: `bind_export` (a two-material mesh part with a line
mesh below it), `bind_ngon` (eight corners: EXPORTLEFT), `small_start5`, `r2_scenes_nomesh_zoo`/`_alpha`,
`r5_lines_only`. The gate tampers the export rows (missing, doubled, changed, cut short), the log lines, the written
line, the end row, and claims a death or an exit; each must fail. Planted: 21 in the port, 18 fail the drill (the
joints in post-order, the root bones before the meshes, the neutral bone out of the skin, a joint snapped like an
object, the inverse bind matrix without the basis, the mesh named after its object, the material by its glTF index, the
group's bone in creation order, the other scenes dropped, the trim unclamped, an action without a curve kept, the purge
line past one object only, the imported positions exported, the trim end from argv beside a recoil tail, the n-gon
fallback dropped, an action outside the range kept, the unused skin whatever the last scene, the unused skin beside a
line mesh); three cannot fail it, and say why: the modifier-apply UV merge run on the export's mesh (one glTF vertex per
Blender vertex - its corners share their UV, so the merge moves nothing on an imported mesh), the group's weight at 0.5
(the exporter divides by the sum: one group is 1 whatever its weight), and the garbage keyed by the bone's name (no job
has a garbage bone). A whole `tools/deploy_drill.sh` runs in 10 min 40 s: Blender's export of 197 jobs takes 54 s in 8
processes beside the decisions dump (the 446 s first written here was the time until the parent collected the shards,
after the decisions and their tampers - the review of PR #148 made each shard note its own end), the comparison 95-137 s. NOT compared yet, named: the materials' contents, the
textures and images (8a-ii), the animations' channels (8b), the GLB's bytes - accessor and buffer layout, JSON (8c).
`BlenderDeployExportTests` hold the walk, the trim's setters, the scenes and the empty role on small models.

**PR #149 review regressions** (2026-10-11). `BlenderMaterialExportTests` and the four
`export_review_*` material fixtures hold the port to Blender for an ORM image shared across different UV layers
(and different samplers: the occlusion sampler wins), ignored unlit slots that must not reserve image names, and
unreferenced meshes whose UV layers must not influence a written material, and vertex-colour variants that
resolve their UV layers independently. `MaterialDrillTests` requires a complete,
unique file block with one matching final DONE, rejects fatal or contradictory records and empty dumps, and checks
an explicit source manifest. A Blender import/export failure or a missing source fails the material comparison.
The shell gate also replays twelve malformed envelopes in addition to the existing row mutations; a claimed death
must fail instead of silently replacing a comparison.
Verified by execution after the review (not by reading): Blender's round trip of the four fixtures equals the port
(the ORM texture shared on two UV layers with the occlusion's sampler, the unlit material's one image named
`shared`, no texCoord from an unreferenced mesh, the two vertex-colour variants at 0 and 1); the port as it was
before the review fails three of them and leaves the fourth; the 104 files still at 1,090 materials, 997 textures,
59 samplers, 637 images, none failed; the six deploy jobs' 110 materials and 143 images equal; the importer's unlit
path (`imp/KHR_materials_unlit.py`) calls `base_color` alone, so no other slot's image is created or numbered.
Four plants reverting the review's rules: three fail the drill, the ORM one turns a compared file into a LEFT and
fails the gate's known-left check (as do the plant that writes every source material and the one typing a packed
image by its declared mime). The full gate passes locally in 10 min 10 s. A source Blender cannot import is a FAIL
of the comparison now, where it was a NOTE: a sample file that dies in Blender fails the gate.

**Replacing `deploy_convert.py`, part 8a-ii: the materials, textures, samplers and images** (2026-10-11). Every
source material takes the same round trip in `deploy_convert.py` and `prep_model.py`: the importer builds a node tree
from it, the exporter reads the tree back and writes a material. The oracle is that round trip alone:
`tools/deploy-drill/blender_material_dump.py` imports each file of part 1's sample into a fresh Blender, exports it with
the script's settings and reads the written materials (`MAT`, the JSON), textures (`TEX`), samplers (`SAMP`) and images
(`IMG`: name, type, bytes) back; it runs in part 1's shards beside the other dumps. A census over the 57 registry,
recipe and deploy sources came first (1,090 materials: base colour and metallic-roughness textures, normal and
occlusion textures, KHR_materials_specular on 136, ior on 84, specular-glossiness on 46, clearcoat on 3, alpha modes,
three sampler shapes, JPEG and PNG) and the rules were MEASURED on those 57 files and 44 prep fixtures before they
were read: every factor comes back as the socket's float32 (0.3 to 0.30000001192092896), metallic and roughness are
left out at 1, the base colour at white, doubleSided when false, alphaMode when OPAQUE, alphaCutoff at 0.5; a
specular-glossiness material becomes metallic-roughness (the diffuse colour and texture, metallic 0, roughness 1 -
glossiness) with KHR_materials_specular's colour from its specular factor and an IOR of 1000 beside it; 632 of 633
images are the source's own bytes (the Espana's JPEG read for its alpha is the one encoded again), named without their
extension (`os.path.splitext`), one per (bytes, type, name) - the T-62 keeps 112 twins of equal bytes under other names;
textures are one per material slot, samplers one per value (NEAREST only when both filters are NEAREST or the one
given is; a wrap written only when not both REPEAT, then both). An independent reader then mapped the whole round trip
in both sources (per feature, with citations); it refined five rules the measurement could not tell apart - a specular
factor over 1 folds into the colour, a specular colour texture suppresses the colour factor (the exporter compares a
list to a tuple), clearcoat's weight is written when not 0 and its roughness when not within 1e-5 of Blender's 0.03,
an occlusion strength is written whenever the JSON double is not 1 (the Mix node exists then, its float32 written
whatever it is), images are deduplicated by bytes, type and name rather than by source - and gave the emission rule
(a grey factor folded into the strength on the doubles, colour times strength in double, a component over 1 moved into
KHR_materials_emissive_strength). `editor/BlenderMaterialExport.cs` (`Build` for a file in the prep's walk order, or
for the names the deploy export numbered) makes the material JSON, the textures (the occlusion and metallic-roughness
slots share one when they read one image: the ORM composition), the samplers and the images; `deploy.exe
--materials` (`MaterialDrill.cs`) compares the JSON structurally (the writer turns an integral float into an int, so
numbers are compared as doubles and keys as written), the textures' image and sampler, every sampler, every image's
name, type and SHA-256. The deploy export drill (`--export`) compares the same four row kinds on its jobs through
`BlenderDeployExport.MaterialRows`. 103 files (57 sources, 44 fixtures; one recipe source is gone), 0 failed: 1,078
materials, 991 textures, 57 samplers, 635 images; 3 files left by name (a JPEG whose alpha is read - the exporter
writes it again as PNG -, a material read with two sets of UV indices - written twice). On the deploy jobs: 110
materials and 143 images of 6 jobs, the howitzer's 24 among them. Left by name, not reached by any source: a
specular-glossiness texture (the importer bakes a roughness image; modelled since 2026-12-11 for an image without
alpha, its composed roughness PNG compared by its pixels through the dump's `PIX` row), an occlusion image beside a metallic-roughness
image of the same size (composed into a new one), clearcoat textures, transmission, volume, sheen, anisotropy, a WebP
or any image that is not a PNG or a JPEG; not modelled and not detectable through the reader: KHR_texture_transform.
A second independent reader then went through the C# against both sources and found seven rules the first reader
had wrong or the port lacked, every one run through Blender before it was believed (the `export_material_edges` and
`export_uri_mime` fixtures): beside a specular colour TEXTURE the colour factor IS written whenever the source's is
not white (the exporter compares the Mix node's list to a tuple: always different) and as (fac, fac, fac) when the
factor is over 1 (the first reader had read "dropped"); a texCoord the mesh has no UV layer for is written as 0; the
emissive factor's grey fold runs on the JSON doubles, where 3 times 0.3 is 0.8999999999999999 and its float32
0.8999999761581421 - the reader kept only the float32, so `HafMaterial.EmissiveFactorJson` carries the doubles now; a
colour socket clamps a negative component to 0 on the way in; a wrap value the importer does not know reads back as
CLAMP on both axes; a uri image's type is its file EXTENSION, and bytes of another magic are encoded again (a
"liar.png" holding JPEG bytes came back a 248-byte PNG: left by name); KHR_texture_transform is left by name, since
the reader does not carry a texture's transform. 105 files, 0 failed: 1,090 materials, 997 textures, 59 samplers, 637
images; 4 left by name.
`BlenderMaterialExportTests` hold each rule on a material small enough to read, through the drill's canonical form.
The gate tampers the material rows in both drills (missing, doubled, changed, cut short) and the material dump's end
row; malformed completion records and claimed import/export failures fail the material comparison. The gate's material sample is part 1's plus every prep fixture
(`fixtures.py --prep`), where the material shapes live, and the round trip's own fixtures (`--materials`: the edge fixture's
specularFactor of 1.5 is folded by Blender's importer but refused by the Factory's converter, so the prep drill, whose
C# prep passes the source material through unchanged, does not get it; the Factory wiring will write the port's
materials). Planted: 31 in the port, 30 fail the drill (factors in double,
roughness at 1, the RGB clamp, a flat MASK compared in float32, a textured MASK at cutoff 0, the cutoff at 0.5,
doubleSided false, the glossiness as roughness, the ior alone, the specular colour at white, the factor at 1, the
unlit roughness in float32, the empty object, NEAREST as linear, the wrap at REPEAT, the extension on the name, images
by bytes alone, the JPEG with alpha passed, the ORM texture unshared, the normal scale at 1, the occlusion strength in
float32, the emissive strength unfolded, every source material written, the specular colour dropped beside its texture, the
factor over 1 not folded there, a texCoord beyond the layers, the grey fold in float32, a negative component kept, an
unknown wrap as REPEAT, a uri image typed by its bytes); four of them needed a fixture before they
could fail (`export_material_edges`: a flat MASK under its cutoff by less than float32 tells, an IOR alone, an image
declared PNG holding JPEG bytes, an occlusion strength of 0.99999999 - the last showed the reader keeping only the
float32 of the strength, so `HafMaterial.OcclusionStrengthJson` carries the double now); the 24th (the image type by
the file's word, not the bytes') turns the compared file into a fallback instead of a wrong answer, which the drill
accepted as "left" - so the gate now requires every file the material port leaves to be one of the KNOWN reasons
(`KNOWN_MATERIAL_LEFT`), and that plant fails there.

**Replacing `deploy_convert.py`, part 8b: the animations' channels** (2026-10-11). The export samples every action
(export_force_sampling, the default): `BlenderChannelExport.cs` holds the rules read in the add-on's
`exp/animation` (action.py, sampled/armature, sampling_cache.py, fcurves/channels.py, anim_utils.py) and
`gltf2_blender_math.py`, with Blender's C behind each product. Per action, the range is the first and the last key of
its curves cut to the scene's (`export_frame_range`: the script's `scene.frame_start/frame_end`), frame by frame. An
action that is not the armature's active one is switched to after `reset_bone_matrix`: every bone at the identity, so a
property without a curve in that action reads 0, the identity quaternion, Euler zeros or scale 1; the active one (the
legacy `deploy`) is first in the sort and is NOT reset: a property without a curve there holds what the script left
(`BlenderDeploy.Result.ArmPose7`: the garbage bones the sanitize de-animated ride at the role clips' last pose). Each
sample is `rest_mat.inverted_safe() @ parent.matrix.inverted_safe() @ bone.matrix` (a root bone: `matrix_local`'s
inverse times its pose matrix) in mathutils float32, decomposed by `mat4_to_loc_rot_size` and
`mat3_normalized_to_quat_fast`; a bone's pose matrix is its channel matrix (the quaternion normalized, or
`eulO_to_mat3` for the spun wheels in XYZ) through the pose chain already drilled in part 2. A channel whose samples
do not change (`np.ptp` of every component below 0.0001, in double) keeps its first and last sample, animated or not;
its interpolation is STEP where the property has no curve in the action, or where the two kept samples are equal
within one float step per component (mathutils' `==`), else LINEAR (a Bezier curve's CUBICSPLINE falls back to LINEAR;
a rotation_quaternion curve does not count on a bone in an Euler mode, nor a rotation_euler one on a QUATERNION bone).
The values go through `correction_matrix_local` (the Y-up basis change times `matrix_local` for a root bone,
`parent.matrix_local.inverted_safe() @ matrix_local` under a bone parent) as `transform` does - the translation of
`correction @ Translation(loc)`, the quaternion of `correction @ the normalized quaternion's matrix` through
`mat4_to_quat`, the scale of `correction @ Diagonal(scale)` through `mat3_to_rot_size` -, the quaternion written
(x, y, z, w); the times frame / 24 in double, stored as float32. The channels follow the vtree's bone walk (root bones in
pose order, each followed by its children), translation, rotation, scale per bone, one sampler per channel. The oracle
is part 8a's dump, whose `CHAN` rows carry each channel's target, path, interpolation, count, first and last time and
the SHA-256 of the input and output bytes; `deploy.exe --export` compares them. Measured: 197 jobs, 51,801 channels
equal to Blender's bit for bit, the howitzer's recoil and spun wheels among them (63 bones in an Euler mode; 36,466
channels reduced to two samples, 9,566 sampled through, 831 of one sample; 29,773 STEP, 17,090 LINEAR), none left.
`BlenderChannelExportTests` hold the walk, the keep, the cut and the transform on a hull and a gun. The gate tampers
the `CHAN` rows (missing, doubled, changed, cut short). Planted: 20 in the port, 18 fail the drill - the fps, the
quaternion's order, the normalization, the 0.0001 threshold (3 jobs, the howitzer among them), mathutils' one-step equality
(74 jobs), the reset of the active action or of none, the scene cut, the STEP rules, the channel order, the root's
basis change, the Euler parity, the Euler rotation ignored, the inverses swapped, the garbage curves kept, the keep
only when animated; a quaternion curve counted on a bone in an Euler mode passed 197 jobs and needed the new
`wheels_one_frame` job (the export cut to one frame: STEP for the property without a curve, LINEAR with it) -; two are
equivalent on whole frames (the times in float32 arithmetic, the channel matrix's zero terms in double). An independent
reader against the sources found the reset rule tied to the active action's NAME where the exporter ties it to its
POSITION: the switch runs for every action in the sorted list, so the active one escapes the reset only when it sorts
first (`deploy` does; a role named below it would reset `deploy` too - latent, held by a unit test that adds such a role);
an animation the export names but the sampler cannot fill is a contradiction now, not an empty animation; and three
cases the script cannot produce were named in the file's header (the armature object's own channels - modelled since
2026-11-03 for the rig route, whose legacy path and role clips do carry them (step (f) below) -, a connected bone,
accessor sharing - gather_accessor is cached on its bytes, count, min and max for the whole export, which part 8c's
writer has to reproduce). Not here: the bytes (8c).

**Replacing `deploy_convert.py`, part 8c: the GLB's bytes** (2026-10-11). `BlenderGlbWriter.cs` writes the file the
exporter writes from what parts 8a, 8a-ii and 8b hold, read in `exporter.py`, `export.py` (both), `buffer.py`,
`accessors.py`, `cache.py` and `gltf2_io.py`: the scene graph flattened depth first through each object's members in
dir() order (alphabetical), a child-of-root object appended to its root list when its members are done - a node's
children, mesh and skin before the node; a primitive's attributes, then its indices, then its material's images; a
texture's sampler before its image -, binary data appended to the one buffer as met, each view padded to four bytes,
the animations after the last scene, an unused skin last; `gather_accessor` is cached on (bytes, component type,
count, max, min, type), so the indices of two primitives with the same index bytes, the animations' inputs with the
same times and the identical constant outputs share one accessor and one view, while an attribute's (`array_to_accessor`)
never does. The JSON: every object's keys alphabetical (`to_dict`), the root's in `save_gltf`'s order, a material's
extensions in their gather order and a primitive's attributes in insertion order; `__fix_json` drops None and the
empty (`KHR_materials_unlit`'s `{}` kept) and writes an integral float as an int (a negative zero as 0); `json.dumps`
with `(',', ':')` and `ensure_ascii`; floats as Python's repr - `PyFloatRepr.cs`, the shortest decimal that reads back
as the double, found by exact integer arithmetic against the double's rounding interval (.NET Framework's `R` is not
shortest and its `Parse` is not correctly rounded, so neither could judge it), Python's exponent rule - held on the
6,151 distinct float tokens of 190 Blender files and 39,996 random doubles (float32 values, frame / 24, denormals,
every binade), all equal to `repr`. The GLB: the header, the JSON chunk padded with spaces, the BIN chunk with zeros.
The oracle is part 8a's dump, whose `GLB` row carries the file's lengths and its SHA-256 now, and the files themselves
(`--glbdir`: the first differing JSON character or byte, for the finder). Measured: 201 jobs byte-identical with
Blender's files (185 of them on disk at the time, 77 MB - the 50 MB tank, the howitzer, the infantry with its images among
them; the rest by length and SHA-256), the active scene's index in a two-scene file the one rule the first run missed.
`BlenderGlbWriterTests` hold the key orders, the dropped empties, the escaping, the padding, the sharing and the repr
on small inputs. The gate tampers the `GLB` row (missing, doubled, changed, cut short). Planted: 17 in the writer and the
repr, 15 fail the drill (the paddings, the sharing on and off, the key orders, the dropped empties, the generator, the scene
index, an image view's target, the images before the indices, sampler and source swapped, the input's min and max in
float32, a float's `.0`, .NET's `R` digits); the exponent threshold is held by a unit test (no float of the population
sits in 1e15..1e16), and a BIN chunk padded with spaces is equivalent (every view is padded, so the chunk never needs it).
An independent reader against the sources found three gaps the 201 jobs could not show, each confirmed and fixed:
the repr's shortcut (the nearest n-digit decimal) is wrong at an exact power of two, where the rounding interval below
is half as wide - 2^-24 came out as 17 digits where Python writes 16 - so both decimals around the value are tested
now (held on every power of two and its neighbours, 10,487 values); an integral float of 1e18 or more is Python's
int of any length (float32's max, 39 digits), not an exponent form; and an extension's own keys follow its gather
order, not the alphabet - KHR_materials_specular writes specularFactor, specularTexture, specularColorFactor,
specularColorTexture and meets the images in that order (measured in Blender on a material carrying all four; the
population's specular materials carry one key each). Three contracts on the earlier parts are named in the file's
header (the nodes' index order as the walk, every texture and sampler traversed, no explicit null in a material).
With this the port writes the file the script writes; what is left of `deploy_convert.py` in Blender is named per
shape (LEFT) and the Factory still calls Blender until the wiring.

**Replacing `deploy_convert.py`: the Factory wiring** (2026-10-11). `BlenderDeployInProcess.Run` is the script in
this process - the reader, the decisions and the bake (`BlenderDeploy.Decide`), the role clips (`Finish`), the export
(`BlenderDeployExport`) and the bytes (`BlenderGlbWriter`) -, each held to the script by `tools/deploy_drill.sh`;
`UniversalBaker.EnsureDeployConverted` runs it first and runs Blender only for what it names (a Fallback at any step:
the reader's refusal, a shape a part leaves by name, a failure here), exactly as the prep does since part 5. The
script's own exits (no animated part, no tube for the recoil) stop the bake as the script would, with the DEPLOY log;
nothing is a half-written file (a temporary file, then an atomic replace: the old file stays until the new one is
there). The work is bounded as the prep's is: the port refuses an animation past 5,000 frames before the decision
phase's own frame sweep (every later step walks every frame for every bone on the editor thread; Blender runs it under
the Factory's five-minute timeout), a bake-test cancel
passes through the checkpoint between the steps and the same five minutes leave the model to Blender - the review of
PR #153 asked for both. The script's argv[2:] is one list for both paths
(`Argv`) and the cache key carries `CacheRevision`, so a changed port converts again where the script's mtime cannot
tell. `BlenderDeployInProcessTests` hold the argv positions the port reads (13 the return, 15 the settle, 16 the extra
strip, 17..20 the wheels), a small rig converted end to end (its roles read back), an early long-clip fallback, the refusals that are Blender's,
and the script's exit. Measured: `Run` over every job of the deploy drill's dump that Blender wrote a file for - 185 of
185 written files hash-equal to Blender's (the six registry jobs in 20 s, 178 fixture jobs in 75 s).
`BlenderDeployInProcessTests` hold the seam; the drill holds the parts,
and the script's exit. Not here: the Bake Tests row in Unity that bakes a registry entry through the in-process
conversion and compares it with the Blender-converted bake - the gate cannot run Unity, it is the user's to run, as the
prep's row is; the prep writing the port's materials (the converter refuses a source material Blender would fold) is
now implemented in PR #155.

**The prep writes the materials as Blender writes them** (2026-10-11). `BlenderPrep.Assemble` takes its materials,
textures, samplers and images from `BlenderMaterialExport` (part 8a-ii's round trip, held to Blender on 105 files) for
the materials the stripped tree writes, in its order - so the Factory's converter reads of the prepped file what it
reads of Blender's: a specularFactor over 1 reaches it folded into the colour (carried verbatim, SharpGLTF's validator
refused the file - the finding of the 8a-ii review, the edge fixture back among the prep drill's files since), an unlit
or specular-glossiness material its exporter form, no extras. Where the material port names a shape it does not
model, the materials are carried as before (the converter's output was equal on every drilled file either way; only the
refusals differed). The prep drill holds it: 139 runs on 48 files, every written file read by the converter as Blender's;
`BlenderPrepTests` the fold on a material carrying the factor alone. The rules the old path noted for the drill's
coverage rows (unlit, specular-glossiness) are noted from the round trip too.

**Replacing `rig_anim.py`, step (a): the stage dump** (2026-10-12; the plan is in `docs/Review-Backlog.md`, item (4)).
`tools/riganim_drill.sh` is the oracle the stage ports are held to. `riganim_jobs.py` reads the registry and writes,
for every animated entry, the argument line the Factory hands Blender (UniversalBaker's slim step: the reduce target,
the bone prefixes, the primary clip, the albedo, the material slots, the rotation in "0.###" form, convertRig, the
state roles in the Factory's order, auto-ground, the socket bones as typed, keepTranslations, the static parts,
localNodeAnim; a deploy-converted entry runs on its `deploy_converted.glb`). `blender_riganim_dump.py` then runs the
script ITSELF on each job - its source cut at four of its own top-level lines into the four stages (the import and the
object-animation clear; the skin conversion and the flatten; the bone cap, the clips, the rest fold, the strip and the
frame range; the albedo, the join, the weld, the decimate, the rename, the sockets, the fold and the placement),
executed in one namespace, the FBX export not run - and writes the scene after each stage: every RIGANIM line in order,
every object with its two matrices, every mesh's positions, loops, polygons, material indices and UVs hashed, every
vertex group's weights hashed, the bones at rest (parent, deform flag, length, `matrix_local`), the pose (mode, loc,
quat, euler, scale, `matrix_basis`), every action's fcurves (keys hashed, handles hashed; `RIGANIM_KEYS=1` adds every
key), the albedo's bytes and 8-bit pixels. A marker not found exactly once fails the dump: a script edit that moves a
stage line is a FAIL, never a silently different cut. `RigAnimDrill.cs` reads the dump through `RigAnimDump` (the
class the stage ports will read it through) and holds the EVIDENCE: a block per job of the jobs file, stages 1..k
without a gap, a stopped job named with its stage and reason and failed as an incomplete recipe (the script exits
only with 1), every row's field count
and bits, and the rows against each other (a mesh row names an object, a weight row a group its mesh lists, a pose
bone a bone, an fcurve its action, an action its fcurve count, stage 4's albedo line its image row). 37 damaged copies
of a real block (`missing_riganim.py`: a missing, doubled, short or misplaced row of every kind, a stop claimed
wrongly, an actual early stop, an unknown job or row kind) are refused by name; the intact copy passes. Missing local
sources (including a deploy recipe's raw source and generated GLB) make the drill SKIP and invalid registry recipes
make it FAIL, rather than silently reducing coverage. NO RULE
OF THE SCRIPT IS COMPARED
YET, and the PASS line says so. Measured: 23 of the 24 animated recipes (the light assault mech's source is an .fbx:
LEFT by name until the native FBX reader, reported as such, never as the whole registry) in 17 s over four Blender
shards, all 23 through all four stages; a second run byte-identical to the first (the oracle is deterministic). The
census the recipes give the script (COVER rows): 21 take the conversion path, 2 the legacy one (the drone, the deploy
conversion), 19 carry state roles, 16 slice a clip and pad a held stance, 21 fold the rest, 15 carry a rotation, 23
are moved by the placement; AT ZERO in the registry, so a fixture before its port: the bone-parent skinning, the bone
cap, staticParts, localNodeAnim, the no-op root collapse, the weld, a collapsed material, a centred model, the
legacy amplify, a script exit or death.
Step (b)'s groundwork (2026-10-12): `riganim_fixtures.py` writes the stage 1 branches no recipe takes and the drill
runs them beside the recipes - the material-less drop (a lone mesh, one whose textured child becomes a root, one
coloured by COLOR_0, which the importer gives a "DefaultMaterial" and the script therefore keeps, a mesh of one
primitive without and one with a material, kept with an empty slot), the DeployArmV2 contract, object-level animation
on a mesh node (cleared on the conversion path, kept on the legacy one), several animations with a longer second one
and a STEP sampler, a bone-parented mesh, a scaled and turned wrapper empty, and a file without an armature. That last
one is the script's own exit: a job key starting with `EXIT:<stage>:` says the script is expected to stop at that stage
with a RIGANIM ERROR (the drill fails it if it runs through or stops elsewhere, and fails any other job that stops);
`LEFT:` marks
a job the C# will leave to Blender by name (localNodeAnim). `RIGANIM_KEYS=1` now records each key's handles,
interpolation, easing and handle types. In that mode the C# validator requires the keys and reconstructs both `FC`
hashes from them, so a changed or missing key cannot pass as importer-curve evidence.
Step (b), stage 1 in C# (2026-10-12): `editor/BlenderRigAnim.cs` is the first stage of the script without Blender - the
arguments as the script parses them (its WARN lines included), the import, the material-less drop, the armature lookup
and its exit, the DeployArmV2 marker, the object-animation clear - built from the deploy and prep ports (BlenderNames,
BlenderPosedState, the posed world matrices, BlenderReduce at a ratio of 1, the armature and the skinner) and the
importer's rules read for this stage (mesh.py: slots only when a primitive has a material or COLOR_0, a vertex group per
joint with every non-zero weight added with REPLACE, the modifier named "Armature"; animation.py and its helpers: one
action per animation, a slot "OB" + name per touched object in node-index order, the fcurves in that order three or four
per channel, a lone key's handles left at the zeros `keyframe_points.add` gave them - except the right one's frame, which
`fcurve.update()`'s sort_time_fcurve pulls to the key's when the key sits past frame 0 (`fx_armobj_onekey`, 2026-11-03;
every earlier lone key sat at frame 0) -, the first animation's action
restored as the active one and every other touched object keeping animation_data without one). `riganim.exe --stage1`
renders the model's scene as the dump's own rows - float32 bits and SHA-256 hashes - and compares every job's stage 1
with Blender's string for string; a differing field names the row and both values, a differing `FC` hash the first
differing key under `RIGANIM_KEYS=1`. A job the model would leave to Blender FAILS unless its key says `LEFT:`, and a
`LEFT:` job the model takes fails too. Measured: every dumped recipe (23 of 24 with FULL=1, 19 in the default sample)
and all 11 fixtures equal row for row - 48,102 rows of the full registry, 428 of the fixtures; two new fixtures for
the model's branches no recipe takes (`fx_groups`: an unused joint, a repeated joint, zero weights, a mesh without UV,
COLOR_0 beside a material, keys closer than 0.01 frame, a refused second channel, the armature object's own curves;
`fx_skinned_anim`: an animated skinned mesh node, a mesh on the armature node, one mesh on two nodes). Eight defects
planted in the model were each caught (no junk drop, no `OB` slot prefix, a lone key's handles computed, COLOR_0 not a
material, no animation clear, actions unsorted, fcurves in channel order, weights reversed), and twelve `S1_*` tampers
(`missing_riganim.py`: one changed value per row kind of stage 1, the dump otherwise valid) are refused in `--stage1`
mode while the intact control passes in both. Found on the way: the importer's vnode rotations are PRODUCTS with the
identity (`rotation_before @= rot`, `rotation_after = rot_inv @ rotation_after`), so the conjugate's minus zeros come
out plus and a bone key's zero takes that sign - four recipes (LightCruisers, SteamTransports, Zeppelin,
ReconHelicopter) read -0 in C# and +0 in Blender until `ImportRig.FinalTrs` used the products (the posed-state drill
could not see it: a written zero keeps the sign of the one it replaces); a dropped mesh's children keep their
`matrix_world` (the same at stages 1 to 3), not their local transform. Not modelled and named, so Blender's: a
.fbx/.blend source, localNodeAnim, several scenes, cameras, lights, instancing, variants, pointers, CUBICSPLINE, morph
weights, a sampler without keys, a twice-listed joint, and what BlenderReduce declines - none in the registry. Stages 2
to 4 are not compared yet, and the PASS line says so.

A mesh on a joint node (2026-11-08) was left to Blender by name until the probe modelled it. The importer moves it onto a
`<id>.mesh` child under the bone (`fixup_multitype_nodes`), whose properties are not the identity the port gave every
split-off object: `VNode()`'s default transform through the bone child's `rotation_after`, moved back by the bone length.
Stage 1 now takes them from `ImportRig.JointMeshProperty`, the probe's. The fixture `riganim_joint_mesh` puts a mesh on the
`Arm` joint and one on the `Root` joint, its active clip starting posed (Root turned, Arm shifted, so frame 1 composes both
children through a pose). It runs on the conversion path (`fx_joint_mesh`: the children bound into the skin) and the
legacy path (`fx_joint_mesh_legacy`: stage 3's bone-parent `parentinv` fix on them, then stage 4's join).
`riganim_joint_mesh_scaled` (`fx_joint_mesh_scaled`) has bones 1.5 long under an armature scaled 2, its inverse bind
matrices saying so - the importer takes the bones from them, so a node translation alone left both bones 1 long. There
the importer's `bone_length` (1.5) and the pose matrix's length (0.75) differ; in the first fixture both are 1. Vehicle_rig,
which shares the import, still leaves such a file to Blender by name: its drill has no fixture for it
(`Vehicle_rig_still_leaves_a_mesh_on_a_joint_to_Blender`, planted). Live (2026-11-09): 164 jobs, 155 equal at all four
stages, the 9 left as before, the three new jobs equal and exported in process. Three plants, each failing only its own
jobs at stage 1's barrel row: the identity back (`fx_joint_mesh` and `_legacy`; on the first, unposed version of the
fixture it failed by a few ulps, posed by half a unit), a fixed bone length of 1, and the pose matrix's length in place of
the importer's (`fx_joint_mesh_scaled` alone each). `RigAnimJointMeshTests` holds the stage-1 matrix_world of the probe's
static `mesh_on_bone` turret to the row Blender printed for it, as float32 bits; the identity plant fails it. The probe's
animated row is no oracle there: rig_anim poses its scene at frame 1 of its own active action.

Step (c), stage 2 in C# (2026-10-12): `BlenderRigAnim.RunStage2` continues on the scene stage 1 left - the bone-parent ->
skin bind (the governing bone up the parent chain, staticParts by lowered object and material names, the rest-world pin,
the full-weight vertex group on the governing bone or the root bone when the armature has no bone of that name, the
Armature modifier when none is there) and the wrapper flatten (every MESH and ARMATURE under an EMPTY unparented with
its world kept, every EMPTY removed) - and `riganim.exe --stages 2` compares stage 2's rows as stage 1's; a `LEFT:` job
may be declined at either stage, its earlier stage compared all the same. Blender's rules read for it: `matrix_world = m`
is BKE_object_apply_mat4 (the parent's matrix times the identity parentinv, Eigen's inverse of that times m,
mat4_to_loc_rot_size, mat3_normalized_to_quat times the inverse of the identity delta quaternion) and it writes the
PROPERTIES only - the object's matrix_world stays the last evaluation's until the next `view_layer.update()`, so the
flattened objects' rows of this stage still show the old matrix (Dirty in the model; stage 3's first update will use
the recomposed one); `parent =`, `parent_type =`, `parent_bone =` each reset parentinv to the identity; the update
after the bind re-evaluates what is tagged and what depends on it - the armature's pose (REST: pose_mat = arm_mat) and
everything hung from its bones, the re-homed meshes and their descendants - and what nothing tags keeps its matrix.
Measured: every dumped recipe and 25 fixtures (14 new, `fx_s2_*`; 22 equal row for row at both stages and 3 left by name),
among them the chain fixture's three nested hung meshes with rotations and scales (bit-exact recomposition), the second
armature hung from the first one's bone (its skinned mesh bound through it,
its 'Arm' group REPLACED to 1.0 from 0.3, the root-bone fallback for 'Other', a same-named bone bound to the first
armature's), the wrapper with an odd scale and rotation over a hung mesh and three empties, nine static meshes (the
log's ellipsis), the armature itself a dropped mesh's child (re-rooted by the bind's update before the pin). Thirteen
defects planted in RunStage2 were each caught (the pin taken in the pose instead of at rest, no decomposition, a
duplicate group entry instead of REPLACE, the modifier overwritten, the static list unsorted, the governing bone read on
the mesh only, the flatten evaluating the world, the orphan kept, no root fallback, the empties kept, staticParts
ignored, a bound mesh's descendants left stale, the pin against the armature's stale matrix) - three of them invisible
until a fixture had the shape (a weight other than 1.0 on an existing group, a static child under a bound mesh, the
orphaned armature), each added - and ten `S2_*` tampers (one changed value per row kind of stage 2) are refused. Found on the way: a dropped mesh's child keeps its matrix_world ONLY until the next depsgraph
update - the bind's update makes it a root at its own transform (`fx_s2_junk_hung`; the junk fixture of stage 1 never
evaluates the scene before stage 4, hence "the same at stages 1 to 3"); the importer leaves an animated skinned mesh
node as an EMPTY, which the flatten removes; the dump tells one action's fcurves apart by data path alone, so two
armatures with an animated bone of one name make an inconsistent dump (the FC identity carries no slot) - the fixture
animates the second armature's root instead. A bone-hung mesh whose datablock another object shares (one vertex-group
list and weight layer for every object of it; `LEFT:fx_s2_shared_hung` until 2026-11-02) is modelled since 2026-11-02,
when the light assault mech's `.fbx` hit it at stage 2 (step 6f): the model holds one `MeshData` per object, its view of
the datablock, and mirrors the datablock's groups and weights to every sharer after each bind - the only mesh edit
before stage 3's fold copies a multi-user datablock - so a second bind adds to the same list, and a plain or static
sharer shows the bind without a modifier; `fx_s2_shared_{hung,same_bone,plain,static,three}` cover two bones, one bone,
a plain root sharer, a static sharer and three sharers through the fold's copies, the join and the export, and the mech
compares at every stage (154 jobs, 143 equal, 11 left by name, 0 differ). The mech's EXPORT was the next named limit,
keyed `KNOWN_EXPORTLEFT` in the drill for a day: an object-level location curve on the armature, which the exporter port
writes since 2026-11-03 as the armature node's own channel (step (f) below; the key is empty). The drill prints
each export leave and its actual reason; its aggregate count does not imply that every leave is an unused skin.
The shared-mesh coverage notes classify sharers from the original bind plan, before binding clears their bone parents;
two bound users alone do not claim coverage of a plain/static user left unbound. Review of PR #164 added
`fx_s2_unicode_static`: Python `str.lower()` expands U+0130 and applies final-sigma casing, which .NET invariant
lowercase did not; before the fix the C# model bound two meshes Blender kept weightless. The C# matcher now follows
those rules. Supplementary-script casing remains a named Blender fallback (`LEFT:fx_s2_supplementary_static`). Stages 3
and 4 are not compared yet, and the PASS line says so. The review also corrected the diagnostic census for an EMPTY that
wrapped nothing: it now counts wrapper parents before unparenting their children.

Step (d1), stage 3 in C# - the clip path (2026-10-13): `BlenderRigAnim.RunStage3` continues on the scene stage 2 left:
the clip resolution (a named action, or a slice sampled frame by frame into a new action: the source assigned with its
FIRST slot, every frame of the span evaluated and every pose bone's `matrix_basis.decompose()` taken, then location and
rotation keyed with `keyframe_insert` frame by frame, the held-stance nudge on a single-frame slice, the pose restored),
the action prune (the objects holding a pruned action lose it), the bone filter and its exit, legacy keepTranslations
(the role floors, the poison gate, the kept paths), the location strip, the delta-rebase and x100 amplify (not under
the V2 marker), and the scene range as Python rounds the action's. The rest fold and rebake (every conversion recipe
with a location key on a pose bone of its primary) and the bone cap (over 240 bones) are step (d2)'s: the model DEFERS
such a job by name, the drill counts it apart (`deferred` in the STAGES line, `$n_s3def` in the script), and its stages
1 and 2 are compared all the same. Blender's rules read for it: `assign_action` hands the armature the action's first
slot whichever object it was made for (the multi-slot trap: the bones play statues and the armature object takes that
object's curves); `frame_set` evaluates every object's active slot (LINEAR and CONSTANT segments as the importer made
them, `BLI_easing_linear_ease`; the stashed NLA tracks are muted) and the active depsgraph writes the values back to the
original properties; `Matrix.decompose()` is `mat4_to_loc_rot_size` and `mat3_normalized_to_quat_fast` (no checks);
`keyframe_insert` makes a path's curves in channel order at the first insert and MOVES a key already on the frame by
the difference; `bpy.data.actions` keeps its name order on an insert; `Action.frame_range` is the first and the last key
over every slot's curves, (0, 0) without one. Measured: both legacy registry recipes equal at stage 3 (ReconDrone's
bone filter keeping 140 of 810 curves; UniversalTanks' 105 kept translation paths, the amplify over its attack and move
slices, 301,434 keys), the 21 conversion recipes deferred at the fold with stages 1 and 2 equal; 20 new fixtures (`fx_s3_*`: slices plain, reversed with a step, single-frame with the nudge - the three on the conversion path deferred at the fold as Blender's own log shows the rebake there; slices on the legacy path over LINEAR and CONSTANT keys, one landing on its end frame, one held; four roles sharing slices and the primary; the three exits; the bone filter keeping, matching nothing, and over the armature's own curves; legacy keepTranslations kept with the rebase and amplify, nothing kept, under the V2 marker without the amplify; the multi-slot trap; an animated mesh under a slice; keys off the frame grid) - all 45 fixture jobs: 38 equal at every compared stage (5,543 rows), 3 left by name, 4 deferred.
Twelve defects planted in RunStage3 were each caught (the armature given its own slot instead of the first, a slice not landing on its end frame, no held-stance nudge, LINEAR keys sampled as Bezier, a pruned action left on its objects, the filter keeping object-level curves, the range truncated instead of rounded, every location curve stripped, the amplify without the rebase, the role floors swapped, a new action appended unsorted, no object evaluation at a frame) - three of them invisible until a fixture had the shape (a kept slide starting off zero, a move-role bone under its floor, a whole-action role clip), each added - and eight `S3_*` tampers (one changed value per row kind of stage 3, on the first dumped job the model compares there) are refused. Found on the way: `BlenderFCurve.Evaluate` evaluated every segment as Bezier - the importer's LINEAR and
CONSTANT keys sampled between frames were wrong until the segment follows the key's interpolation (the deploy drill
never saw it: `keyframe_insert` keys are Bezier). Not fixtured, named: the poison gate's NaN rejection (no glTF
fixture carries a NaN key), Unicode digits in a slice spec (Python's `\d`). A script finding the fixtures made plain:
the legacy keepTranslations floor table was keyed by the role clip's SOURCE name, so a SLICED attack or move clip
(`<source>_<role>_...`) never matched it and kept nothing (`fx_s3_keept_kept`), fixed 2026-11-07 by using resolved actions.
Review of PR #260 then reproduced a cross-action leak: the attack's qualifying Root path kept the move slice's 0.2083-unit
translation despite its 0.5 floor, then amplified it to 20.8333; a deploy variant retained the same path too. Blender and
C# now keep permitted paths per resolved action, and use that scope for stripping and legacy compensation. The fixture
keeps three attack curves and strips the small move's. Literal `_rebaked` action names no longer alias other actions;
roles sharing one action use the lower floor and compensate once. The conversion rest-fold's global keep set and the
conservative cross-action garbage veto are unchanged; V2 legacy inputs still skip compensation.
Five new Blender jobs exercise deploy/primary isolation, a qualifying move slice, action-name identity, shared actions,
and an absurd finite channel rejected by the garbage veto. Nine native regression cases cover the same boundaries,
including duplicate-role last-wins behavior and V2 inputs; six fail before the fix. A tenth test holds cache invalidation.
The native rig cache revision is bumped because legacy output can change, including whole-action roles. The FULL drill
includes UniversalTanks, the registry's legacy keepTranslations recipe omitted by the ordinary size-limited sample.
Measured there (2026-11-07, Blender's dump of that one job under the script before and after the review): only the idle
slice `deploy_idle_0_0_1` differs - 315 location curves gone (105 track-link bones x 3 channels, 819 -> 504 fcurves), every
key of them zero at both frames (RIGANIM_KEYS=1), so the links rest where they rested; the move clip's 315 kept curves are
unchanged. A byte-level change to that bake, not a visual one; not re-checked in game. The FULL live drill: PASS, 165 jobs, 156 equal, 9 left by name, UniversalTanks among the equal;
the plant (the port keeping a qualified path in every clip) FAILS on fx_s3_keept_kept, fx_s3_keept_deploy and fx_s3_keept_named_action.

Step (d2), stage 3 in C# - the rest fold and rebake and the bone cap (2026-10-13): nothing of stage 3 is deferred any
more. The fold on the conversion path: every exported clip's pose matrices snapshotted frame by frame (the evaluation
of step (d1)), then at frame 0 every Armature modifier applied as Blender's linear deform (`armature_deform.cc`: the
mesh's positions into the armature's space through `target.world_to_object * armature.object_to_world` and its Eigen
inverse, each weighted bone's `chan_mat` = `pose_mat * invert_m4_m4(arm_mat)`, the weighted deltas summed and
scaled by one over the contribution, the point back; a multi-user mesh copied first, the copy named by the ID name
map), the pose applied as the rest (`applyarmature_set_edit_position`: head = `pose_mat[3]`, tail = head +
`pose_mat[1]` times the length, roll = `mat3_vec_to_roll` through `vec_roll_to_mat3`, `invert_m3_m3`, `mul_m3_m3m3`,
`mat3_to_quat` and `quat_split_swing_and_twist`'s `2 * atan2f(y, w)`; the rest rebuilt by the edit-bone round trip the
armature port already had), the pose channels reset, the bone-parented children kept in place
(`applyarmature_fix_boneparents`), the modifiers re-bound to the script's armature, the visual rebake with mathutils'
arithmetic (the adjugate inverse, the double-dot matrix product, `Vector.length`'s double sum from the last
component, `to_quaternion` = `mat4_to_quat`) keyed frame by frame, the primary's frame-0 residual printed with an
exact `%.6f` (`PyFixed`, BigInteger) and checked against its threshold (the exit modelled). The bone cap: zero-weight
leaf bones removed pass by pass; the survivors' rest stands (the same edit bones give the same matrices). Measured:
all 23 dumped recipes equal through stage 3 (5,834,428 rows with key rows; every conversion recipe runs the fold),
six new fixtures (`fx_s4_*`: two skinned nodes sharing one mesh - copied as `pad.001` before the modifier is applied; a
static part hung from a bone through the fold; the nested armatures with a location key on the carrier - the inner
mesh deformed by its own armature, then re-bound; keepTranslations on the conversion path with a single-frame role
clip; a rig a thousand times the size; 492 bones for the cap, two passes with a weighted leaf that stays) - all 51
fixture jobs: 48 equal at every compared stage, 3 left by name, 0 deferred. Fourteen defects planted in the fold and the cap were each caught - the mesh not taken into the armature's space,
`chan_mat` without the rest's inverse, the roll zeroed, the tail without the bone's length, the rebake through Eigen's
inverse instead of mathutils' adjugate, through `mul_m4_m4m4` instead of the double-dot product, the quaternion
without the normalize and checks, every bone taken as translating, no single-frame pad, the write-back without its
sign rule, the bone-parent fix skipped, the mesh copy unnamed, the cap ignoring the weights, the child's evaluated copy
refreshed - twelve by the fixtures and two only by the registry (the inverse's arithmetic on AntiTankIFV, the sign rule
on TankDestroyers). Found on the way: `frame_set` writes an evaluated value back to the original
object's property only where it differs, so a zero of the other sign the script set earlier keeps its sign
(TankDestroyers' mirrored wheels: eight pose rows differed by `-0` until the rule was modelled; the key rows were
equal); `applyarmature_fix_boneparents` takes the child's parent matrix from the EVALUATED armature (the old pose at
frame 0, the old bone length) and tags nothing on the child, so its evaluated copy keeps the old transform and
parent inverse until something refreshes it (`SceneObject.EvalStale`; two fixtures differed by rotation noise until
modelled). Not fixtured, named: a fold whose residual exceeds its threshold (the fold makes frame 0 the rest by
construction; only a NaN could trip it), a bone with an object hung from it removed by the cap (a named fallback).
Stage 4 followed in step (e).

Step (e), stage 4 in C# (2026-10-14): everything rig_anim.py does before its FBX export is modelled (`RunStage4`),
and `riganim.exe --stages 4` holds it to Blender. The albedo: the first mesh with materials, its first material's
base-colour image - or, without one, the first image node of the material's tree, an extension's texture included
(`base_color_image`'s fallback) - its dimensions from the encoded header; the importer's image NAMES made on first use
in the order the materials are made and, within a material, in `pbr_metallic_roughness`'s node order (emission, base
colour, metallic-roughness, normal, occlusion, then the extensions' textures; `MaterialTextureOrder`), one Blender image
per file path; the IMG row is compared by path, width, height and channels (the PNG's bytes and pixels are Blender's
encoder's). The join (`mesh_join.cc`): the active object - the first with an Armature modifier - first, then scene order;
the vertices through the active's inverse world with `transform_points`' identity skip at 1e-6 per entry; materials by
first appearance, vertex groups and UV layers by name (zeros where a mesh has none), custom normals, sharp flags and
edges carried; the other objects deleted, their children re-rooted. The weld skipped where the script skips it (a
one-material, one-bone mesh is LEFT by name: bmesh's remove_doubles is not modelled). The material slots kept or
collapsed to the first. The decimate: `BlenderDecimate` on the joined mesh at `min(1, max(0.02, target/total))`, the UVs
merged. The rebind. The root collapse (a root with one child, no key in the primary, no weight above 1e-6; the fallback
for an object hung from the victim stays as a guard - unreachable from a glTF: a hung mesh is joined, a hung empty
flattened, a hung armature's mesh binds to the carrying bone and weights it). The topological rename (depth-first with
the children sorted, `A###_` with sockets else `b###_`; Blender's rename fixes the assigned action's paths AND the NLA
strips' stashed ones - `BKE_animdata_fix_paths_rename_all` - and the script's patch covers the rest over `all_acts`).
The donor sockets (edit bones: the parent by lowered substring, head = parent head + offset, the direction normalized
with mathutils' double length and float reciprocal at `max(0.02, length / 4)`, the parent's roll, `use_deform` off; the
no-parent exit modelled; the sort exit was LEFT by name until 2026-11-07 - its message read `_parent.name` AFTER
`mode_set('OBJECT')` freed the edit bones, and four Blender runs gave the right name once, an empty name once and a
UnicodeDecodeError twice; the script takes the name first now, the port models the exit, and `fx_s4_socket_sort` and
`fx_s4_socket_unicode_sort` are EXIT:4 jobs held to the script's RIGANIM ERROR line: 147 of 156 jobs equal, 9 left,
the plant with the old read passed the drill once - the undefined read printed the right name that run - so it was measured directly: six Blender runs of the two jobs with the old read, 6 of 12 exits died in the dump (a UnicodeDecodeError on byte 0xd8 of the freed name) and 6 printed the right name; six runs with the fix, 12 of 12 right). The
rotation and scale fold (`Matrix.Rotation`'s angle wrapped to (-pi, pi] in float, then cosf/sinf; the parent-less
objects' worlds through `BKE_object_apply_mat4`; the primary's object-level fcurves stripped; `transform_apply` parents
first - `mesh_transform` with the skip rule, `armature_transform_recurse`, the properties reset, the world from the
UPDATED parent, each child's properties re-decomposed and its parent inverse rebuilt from the updated parent). The
placement (the bounds in double through mathutils' matrix-vector product, the move in the mesh's and the armature's
space through the adjugate inverse, `%.4f` and the `%.1f` warning). And the depsgraph evaluations the operators imply:
before the join, the modifier apply and the transform apply, and once more at the end (a bone-hung object follows the
bones the placement moved). The dump's MESH row gained a field for this step: every UV layer, name and hash (the
active layer alone could not see a second layer dropped by the join - a plant found that), and the registry was
re-dumped. Measured: all 23 dumped recipes equal through stage 4 (6,550,596 rows with key rows), 30
new fixture jobs (`fx_s4_*`: the albedo on the first mesh, on the second only, from an emissive-only material, the image
names, a KHR_materials_specular image as the first made, a mesh made after the body but sorting before it, the albedo
off; keepmats 1 and 0; the decimate on 13 and 12 triangles, on the legacy path and at 1/60 under the ratio's 0.02
floor; the root collapse done, kept when
keyed, kept with two children, untouched on the legacy path; the rebind; every mesh culled - the stage 4 exit; a mesh
already centred; the weld - LEFT; one, two and no UV sets joined; a body under a rigid hull mesh; sockets with an
offset and a bad one, through a rotation fold, the no-parent exit, the sort exit - LEFT; the fold at 10/90/-30 degrees,
at 180 on the multi rig, on the legacy path): 28 equal, 2 left by name; the earlier 66 fixture jobs unchanged (61
equal, 5 left). 20 defects planted in stage 4 were each caught - transform_points without its identity skip, Matrix.Rotation's angle unwrapped, a child's parent inverse kept through the fold, the stashed actions' paths not renamed, the join in scene order (the active object not first), the joined materials sorted instead of by first appearance, no evaluation before the join, no evaluation after the placement, the placement moving bone heads but not tails, a socket's roll zeroed, the images named in reverse material order, the root collapse ignoring the weights, the rename's children unsorted, the decimate ratio without its 0.02 floor, the join keeping only the active object's UV layers, the joined edges not offset, the joined vertex groups not united by name, no evaluation before the transform apply, the rename prefix b###_ with sockets, the script's path patch over the kept actions only - 20 by the fixtures and 0 only by the registry (none). Ten S4_* tampers refused (a placement log line, an object matrix, the mesh's positions, groups and
UV layers, a vertex group hash, a bone's rest and name, an fcurve path, the IMG row's width). Found on the way: the importer names
images in the order of first use, not glTF index order (`fx_s4_albedo_names` said `tex.001` where Blender said `tex`
until modelled); `scene.objects` keeps the creation order, so the first mesh node with materials is the albedo's even
when it sorts last (`fx_s4_albedo_ext`); `base_color_image`'s fallback is the tree's first image node, an extension's
texture included (the emissive fixture, first LEFT, is equal); the registry's five KHR_materials_specular recipes turned
LEFT until the extensions' texture order was read from the importer (`pbrMetallicRoughness.py`: clearcoat,
transmission, volume, specular, anisotropy, sheen; `KHR_materials_pbrSpecularGlossiness.py`; `KHR_materials_unlit.py`).
Not fixtured, named: a no-op root bone with an object hung from it (unreachable), the weld (left), a volume thickness
or sheen texture (read, no source has one).

Step (f), the GLB rig route (2026-10-14): the stage 4 scene written as a GLB - the file the Factory's animated path will
read instead of rig_anim.py's FBX. The oracle is Blender's own glTF exporter run on that scene:
`blender_riganim_dump.py` exports once after stage 4 (every action in the file, the scene's frame range widened to
their rounded ranges, the first frame evaluated as the script's export pins the pose, `export_scene.gltf` as
deploy_convert.py calls it) and reads the file back row by row (`tools/deploy-drill/glb_rows.py`, the deploy export
dump's reader shared; the rows under `X`). `editor/BlenderRigExport.cs` makes the same file from stage 4's state
through the deploy port's exporter model: the vtree (`tree.py`: roots and children in `bpy.data.objects` order, an
armature's objects then its root bones, a bone's bone children then the objects parented to it - their world
re-based on the REST bone, `rest @ pose.inverted_safe() @ matrix_world`), the serializer's numbering (a node after
its children, mesh and skin; a skin after its joints, each bone after its bone children, the neutral bone last), the
skins and inverse bind matrices (`skins.py`, the armature object's world), the joined mesh's primitives with its real
weights (`BlenderExport.MeshPrimitives`: the groups above 0.0001 that name a joint, the strongest four normalized, a
vertex without one on the neutral bone; a group naming no bone - the root collapse's - counts for nothing), the
materials by first use, the animations (`action.py`: every action with a slot of the armature, an empty one too, by
name lower-cased, cut to the scene's range) and their channels through `BlenderChannelExport`'s sampler - split from
the deploy's state into a Spec (the bones in the vtree's walk with matrix_local and offset, the modes, the pose the
script left, the actions visited, each one's curves) so the deploy and the rig share every rule of part 8b -, then
`BlenderGlbWriter` for the bytes. `riganim.exe --export` compares every row (the scene, the nodes, the skins and
inverse bind matrices, the primitives' bytes, the materials, textures, samplers and images, the animations, the
channels sample for sample) and the GLB's lengths and SHA-256; `RIGANIM_GLB_DIR` names the first differing byte.
Measured: all 23 dumped recipes equal (11,133 rows), 17 of them byte-identical GLBs (the six with a JPEG albedo are
compared without the file: stage 4's `image.save` makes a PNG of Blender's encoder, whose bytes the exporter packs; a
PNG albedo's bytes stay the source's and its file is byte-identical); 95 of 116 fixture jobs' exports equal and
byte-identical (three new fixtures, `fx_f_*`: 300 weighted bones - the joints as unsigned shorts -, an animation of
one key - the exporter undoes frame_range's +1 -, sparse STEP keys - CONSTANT segments sampled between the keys; the
EXIT jobs have no file; 11 left by name). 17 defects planted in the export were each caught - an armature's bones listed before its objects, a node numbered before its children, the inverse bind matrix with the basis change on the other side, a joint's transform snapped like an object's, no neutral bone, vertex groups mapped to joints by index instead of by name, the scene's range not widened to every action, the animations sorted case-sensitively, the albedo image not renamed after the saved file, a missing colour layer filled white instead of zeros, the render colour index kept at 0 through the join, a mesh without vertex groups given a skin, the active action's bones reset like the others', the pose the script left taken as the identity, an action without curves not exported, materials numbered by slot instead of first use, colour layers dropped by the decimate - 12 by the fixtures and 5 only by the registry (the animations sorted case-sensitively, the active action's bones reset like the others', the pose the script left taken as the identity, materials numbered by slot instead of first use, colour layers dropped by the decimate). Three more plants were no defects and were dropped: a single-key action's range (Blender 5.1's frame_range is (f, f) for it - the exporter's +1 undo is dead code here), a CONSTANT key evaluated without the flag (BlenderFCurve honours the key's interpolation itself), and the hung object's re-basing order (no compared file reaches it). Nine S5_* tampers refused (the export's RIGANIM line, a node's translation and
children, an inverse bind matrix, a primitive's indices, a channel's output and interpolation, an animation's channel
count, the GLB's hash). Rules found on the way, each by a differing row: the importer's image is renamed after the
saved file's stem (stage 4's `image.save`) and typed image/png; `__fix_json` walks dicts and lists but not tuples, so
a colour factor the exporter builds as a tuple (`specular.py`: the socket's `default_value[:3]`) keeps every float's
repr while a scalar ior of 1000.0 becomes `1000` (two registry rigs' JSON differed by `[0,0,0]` against `[0.0,0.0,0.0]`);
a mesh with the Armature modifier but no vertex groups gets joint attributes on the would-be neutral index and no skin;
the join unites colour layers by name and zero-fills a layer a mesh lacks (not white: `fx_groups` said so), and keeps
the active object's render colour index, which decides whether a material's Color Attribute node finds a layer (none:
COLOR_0 is the forced 255s and the layer follows as COLOR_1); an action with a slot and no curves is exported with
every bone's three constant channels; a slot of an object the join removed animates nothing. The armature OBJECT's own
channels (2026-11-03; `sampled/armature/channels.py` after the bones': the light assault mech's `.fbx` keys the
armature's location, and rig_anim's legacy path keeps such curves on the primary while the fold strips them - the
role clips keep theirs on either path): one channel per property the action keys on the armature itself (location,
rotation_quaternion, scale, in `get_channel_groups`' order - the property's first curve -, a group that needs baking
listed last), sampled by the OBJECT sampler - per frame `parent_mat.inverted_safe() @ matrix_world` (a root's
parent_mat the identity) decomposed as the bone's, the matrix `BKE_object_to_mat4` of the properties as the depsgraph
holds them: a curve's value, else the ORIGINAL's, which every earlier action's frame loop wrote at its last frame
(animsys_write_orig_anim_rna; no reset_bone_matrix for an object) -, then `transform(Identity)` and `swizzle_yup`
(location (x, z, -y), rotation (w, x, z, -y) written (x, y, z, w), scale (x, z, y)), the keep and the interpolation
the object sampler's. Fixtures: `fx_groups_legacy` (the Spin action's armature translation through the legacy path),
`fx_armobj_legacy` (a LINEAR location, a STEP scale and a rotation keyed twice to one value - reduced, STEP by
equality), `fx_armobj_roles` (the fold strips the primary's curves, the two role clips carry theirs), `fx_armobj_onekey`
(a STEP rotation and a one-key location - the baked group listed after the rotation), and the mech, whose export
compares from here on (`KNOWN_EXPORTLEFT` is empty). Review adds `fx_armobj_mirrored_roles`: animated object rotation
and negative, nonuniform scale carried by role clips, with a second UV layer and vertex colors. The stage-4 transform
fold flips a mirrored mesh's triangles and their corner data (UVs, custom normals and corner colors), using the same
helper as vehicle import. The fixture fails on its loop-index hash without that flip, then matches through GLB export.
`BlenderRigAnimInProcess.CacheRevision` changes with this support: old slim GLBs are rebuilt and old named Blender
fallback decisions are retried even with reuse enabled and unchanged source/script timestamps; a unit regression
holds the production fallback policy to the previous revision's key. The review's `FULL=1` live run passes 160 jobs
(149 equal, 11 named leaves), 139 export comparisons (130 byte-identical files), and all 100 damaged-evidence controls.
Left by name (EXPORTLEFT:): an armature with a parent
(`fx_armobj_parented`: its matrix against the parent's per frame), an Euler or delta property (no glTF source makes
one), two properties needing baking (to_be_sampled is a set). The drill's ANIM row counts the object channels beside
the bones' (`BlenderRigExport.ChannelCount`: the first run of these fixtures compared with the old count and showed
93 against Blender's 96 on the mech - the count includes keyed object properties beside the bones' three channels). Left by name (EXPORTLEFT:,
the four stages equal): a second armature no mesh uses - its skin is gathered after the animation export, from the
scene the sampler leaves, and neither the first frame's posed nor its rest world gives those matrices (three
fixtures; no registry rig has a second armature). Not fixtured, named: a mesh of 65,535 vertices or more (the
registry covers the unsigned-int indices), a bone-parented object with children of its own (their delta), a child
of a skinned mesh node, the re-basing of a bone-parented object itself (only a
second armature hangs from a bone once the join and the flatten are through - EXPORTLEFT, so no compared file reaches
it; its product order is read, not measured).

**Step (g), the Factory's animated path on the GLB route (2026-10-14).** `editor/BlenderRigAnimInProcess.cs` is
rig_anim.py in this process: the four stages (`BlenderRigAnim`) then the export (`BlenderRigExport` +
`BlenderGlbWriter`), one GLB with every kept action, written atomically, with the RIGANIM lines, the primary action's
name and each state role's (the FBX route wrote one file per role; the GLB names its animations after the actions),
and the albedo the script would have saved (a PNG source's bytes as they are; a JPEG source's the Factory encodes to
a PNG with `Texture2D.EncodeToPNG` - and inside the GLB the source JPEG, typed image/jpeg, where Blender's file
carries its own PNG re-encode). What a stage or the export names as Blender's is Blender's: the bake takes the FBX
route for that model and the Console says why (at info level for a named shape, as a WARNING for a crash - a crash is
not a named shape). The script's own exits stop the bake as they would in Blender. The route is chosen per recipe
(`rigRoute`: the editor's default, `blender`, `csharp`; the Lab's "Rig route" popups) with an editor-wide default
(EditorPrefs `HAF.RigRouteDefault`, Blender until the Unity acceptance below passes); the slim cache key carries the
route and `BlenderRigAnimInProcess.CacheRevision`, so a switch or a changed port re-slims. On the GLB route the Factory
imports the rig with `HafModelRig` (the Unity-space frame of the clip picker; the bake scale folded into the vertices,
the node positions, the bind-pose translations and the position curves), persists it under `anim/` as a prefab, its
meshes and material and one clip per role, and the clip collections point at those clips (the PR #151 slice's path).
The drill holds the wrapper on every exported job: `riganim.exe --export` also runs `BlenderRigAnimInProcess.Run`
with the job's arguments and requires the file written, its SHA-256 the dump's GLB's when the export compared the
bytes (a JPEG albedo's file is read back instead: every image with bytes, the export's animation count), the primary
and the roles named as the model names them, the roles sidecar reading back, the albedo written when the model says
so (`EXPORTS jobs N rows R inprocess N inprocleft L`; the PASS line says how many - L the skinned or animated `.fbx`
jobs the wrapper leaves to the FBX route by name since 2026-11-03, each on an `INPROC` line; their stages and export
still compare, against the round trip). The dump's export step is the shipped
`editor/Tools~/rig_anim_glb.py` (rig_anim.py's source cut before its FBX export marker, then the one glTF export),
imported by `blender_riganim_dump.py` from the rig_anim.py argument's folder, so the drill and the Factory's Bake
Tests row have one oracle; the registry re-dumped through it gave the same 11,133 X rows. Measured: all 23 registry
jobs through the wrapper (17 files byte-identical to Blender's, the six JPEG-albedo rigs read back whole), 95 of 116
fixture jobs (every exported one) and the 9 review fixtures. The Bake Tests row "Does the in-process rig slim match
Blender's GLB export?" (`editor/BlenderRigAnimHeadlessTest.cs`) is the acceptance the backlog asks for before the
default flips: for every animated registry entry with a glTF source (a deploying entry's converted rig from its
cache), `UniversalBaker.RigAnimArgv` - the slim block's own argv builder - runs the port and Blender's
`rig_anim_glb.py` and holds the two GLBs byte for byte (a JPEG albedo's with the image bytes aside, read back and
named field by field), the albedo PNG pixel for pixel (byte for byte until 2026-10-27: Blender's `image.save` re-encodes the
source through its own PNG writer - LightCruisers 493,369 bytes from the source's 422,645 - while the port keeps the source's
bytes; the pixels were identical and the byte rule failed twelve rigs that were right) or a JPEG albedo by its size, the
script's exits on both sides; a named
fallback is a SKIP that says why, a crash a FAIL. The native Unity import drill also checks differently encoded RGB/RGBA PNGs
with equal pixels, changed color/alpha, changed dimensions and unreadable input; and exercises the in-process writer with
an absent nested output directory and replacement of a previous GLB (`tools/riganim_unity_import_drill.sh`).
A source-reading review before the PR found three defects the drill cannot see (the GLB is Blender's byte for byte; they
are in the Factory's use of it), each fixed: a fallback mid-bake left the earlier key's GLB and sidecar beside a csharp
stamp, so the next bake with 'Reuse extracted' took the stale GLB (now the fallback deletes them and stamps a fallback
key, which the next bake at the same settings and port revision honours by taking the FBX route up front); Blender's
exporter writes absolute times and `HafModelRig` samples from 0, so an unsliced action starting at frame F baked F
frames of held pose (each clip is rebased on its animation's first key); the Lab's and the Factory's previews read only
`anim/<name>_anim.fbx` (a shared `RigPreviewPath` resolves either route's output, and each route removes the other's
files when it writes). Owed: the row's run in Unity, then the in-game check of each model
playing its roles, then the default.

Review of PR #174 (2026-10-14): the new validator accepted truncated exports (even a GLB header alone),
missing unreferenced objects/actions/logs, and malformed GLB records. Each completed or stopped job now ends in an
`EVIDENCE <key> <row-count> <sha256>` row before `DONE`, sealing every preceding row (including logs and export rows,
UTF-8 with LF and a final newline). Export rows also receive independent field, integer, float-bit, hash, JSON,
index/reference and child-count checks. The negative drill repairs seals for semantic counterexamples and preserves
them for corruption counterexamples, so the checksum cannot replace structural validation. Old unsealed dumps must
be regenerated. When masking work paths for deterministic comparisons, regenerate the seal after masking too.
The recipe reader rejects absent or malformed part lists as invalid, and the jobs writer retains the window's raw
primary source-path spelling. JOB/FAST definitions must use exactly `rig`/`rigfast`. Focused unit regressions and
native Unity recipe parity cover these contracts, including sparse recipes and partial vectors.

**The vehicle_rig drill, step (a) of item (5) (2026-10-14).** `tools/vehiclerig_drill.sh` is the oracle the vehicle_rig
ports will be held to, built as the rig_anim drill was. The jobs are the 24 saved Vehicle Lab recipes
(`Assets/FactorySource/VehicleLab/Recipes`), each the argument vector a Generate hands Blender: `editor/VehicleRigArgs.cs`
is the ONE builder of that command line - `VehicleLabWindow.Vehicleize` fills it from its fields, the drill's jobs writer
(`tools/vehiclerig-drill/VehicleRigJobs.cs`) from the recipe's JSON read as the window loads it (absent keys keep the
initializers, the load guards repeated) - and the two fillings are held equal to the character on every recipe by the
headless Generate (the Lab gate rows) and by `tools/riganim_unity_import_drill.sh` (24 of 24). The names files and the
placement file are written as the window writes them. Blender runs the script's own source
(`tools/vehiclerig-drill/blender_vehiclerig_dump.py`) cut at four of its top-level lines into five stages - the import,
merge and flatten; the reduction tiers; the rig; the actions; the export - the scene dumped after each with the shared
rows of `tools/riganim-drill/scene_rows.py` (now imported by the rig_anim dump too) and the exported GLB read back
(`glb_rows.py`, the X rows); the source-skeleton fast path exits 0 in stage 1 after its own export and is read back the
same. A Blender 5 action with several slots repeats a curve path per slot (the dugout canoe's 'Take 001'), so this
dump's FC and K rows carry the slot after the action. `VehicleRigDrill.cs` holds the evidence: every recipe's block
complete and consistent (the rig_anim parser's rules), a run to its end with its GLB rows, a stop named with the
script's exit, and the census (COVER rows) of the branches the recipes take by the script's own VEHICLE lines; 45 damaged
copies of the real dump are each refused (`missing_vehiclerig.py`). Measured: all 24 recipes dumped in 90 s with four
Blenders (FULL=1; the 18 under 40 MB in 47 s by default), 23 through all five stages and the Ehrhardt on the fast path;
115 scene dumps, 2,624 VEHICLE lines, 870 bones, 3,151 fcurves and 3,804 GLB rows on record; deterministic: two full
dumps are equal with the work folder masked (the output path in the script's DONE line is the only difference).
Branches at zero in the census - fixtures before their port: the modifier bake, the script's own exits and deaths.

**Step (b), stage 1 of item (5) (2026-10-15).** `editor/BlenderVehicleRig.cs` is the first stage of `vehicle_rig.py` in
C#: the arguments (`ParseArgs` - the names files by role, the orientation padded or cut to three values with the WARN for
one float() refuses, the tagged merge2/bright/flagfold/parttx and reduce tokens; the script's own exits in their places:
bright= and flagfold= before the import, the merge2 field count and a missing second model before the second import,
its offset and rotation deaths and its scale exit after that import's lines, the four reduce tags after the merge, the
dial and names-file deaths before the orientation, the all-Ignored crash in `_guard`; the rig path's own lines - a bad
orientation, static tracks - AFTER the merge lines), the import through `BlenderRigAnim.ImportScene`
(factored out of rig_anim's stage 1: no material-less drop, no armature required, every clip's objects posed at frame 1),
the importer's bone-shape placeholders purged (by name at import, by signature after), the brightness line's counts from
each material's Base Color chain (a flat colour, a texture linked straight in, a MULTIPLY tint absorbing what it can),
the second model merged (imported into the same name pools and posed at frame 1 like the first, renamed B_ in
bpy.data order with the slot identifiers left as imported, its target matrix baked into the vertices, a negative
determinant's faces flipped, the helpers dropped, the MERGE lines), the flatten (every mesh a root holding its world,
the vertex groups and modifiers cleared, the armature dropped), the single-mesh loose split (the walk of
BM_mesh_calc_edge_groups_as_arrays: group 0 stays with its vertices sorted and the face order kept, every other group a
new object with the walk's vertex order, the edges in walk order and the faces in discovery order, each edge's faces
in radial order - the last created first), the per-part placements (the detach round trip, the world box, the PLACED
line, the WARN for a part the split has not), the ignored parts, the orientation on the roots, and transform_apply (a
shared datablock copied, a matrix within 1e-6 of the identity left untouched as BKE_mesh_transform does, a negative
determinant's faces flipped). `vehiclerig.exe --stages 1` holds it against every dumped job's stage 1 rows as strings -
the dump's own float32 bits and hashes: 22 of the 24 recipes equal (153,497 rows of objects, meshes and actions), the
2 `.fbx` sources left by NAME (`SourceFallback`; any other decline the model makes is a FAIL), and the 20 fixtures of
`tools/vehiclerig-drill/vehiclerig_fixtures.py` equal - the branches no recipe takes: a placement beside a missing
part and one with a zero scale, the orientation beside an Ignore name nothing matches, a shared mesh with a mirrored
instance, a second model with a turned root, an empty, an animated node and an icosphere placeholder, static tracks
beside a mirrored, instanced and separately brightened second model, a skinned source, one mesh of three loose boxes,
brightness on flat, direct and tinted materials, and eleven exits and deaths (`--exits`: the writer's jobs post-edited
into the malformed tokens the Lab never writes, keyed EXIT:1: / DIES:1: - every part Ignored, bright, flagfold, the four
reduce tags, a second model that is not there; int("15.0") for the frames, a merge2 offset float() refuses, a wheels
file that is not there); the fixtures are recipes the jobs writer turns into jobs like the saved ones. The S1_*
tampers (`missing_vehiclerig.py`: one changed value per row kind of stage 1 on a valid, re-sealed dump - 13 kinds, 11 on
the gate's default sample, whose damaged job prints no VEHICLE line in stage 1) are each refused in `--stages 1` mode. Found: transform_apply leaves a matrix within 1e-6 of the identity untouched (the bell's
1.0000001 scale); separate LOOSE's face order is the walk's discovery order with each edge's faces in radial order;
a slot identifier does not follow its object's rename; the import's world of an animated object is its first clip at
the scene frame (the importer's keys start at frame 0, so frame 1 is interpolated); `rel.matrix_world = mw` on a root
is a quaternion round trip, not a no-op. The fixtures caught the last three after all 22 recipes agreed; a source-reading
review then found the argument-time lines placed before the import's (no recipe or fixture combined static tracks with a
merge), the orientation's pad/cut, .NET's half-away rounding where Python's `%.Nf` rounds half to even (`PyFixed` now at
every line), the unmodelled exits and deaths above, and static tracks still in `_role_marked` - each fixtured. Not
modelled, named: a brightness texture without an image (the script's WARN chain) is a Fallback; a zero-size image the
script skips cannot be told from this side.

Review of PR #175 (2026-10-15): four added Blender fixtures failed the original model: a removed helper still
reserved the loose split's object name; an imported bone-shape name stayed reserved before the second import; two
files with the same animation name made duplicate action names; and a `DeployArmV2` source printed rig_anim's
contract line on the vehicle path. Object deletion now releases its name while leaving orphan mesh datablocks
reserved, the second import shares the existing action namespace (empty animations reserve no action), and the
contract line stays on the rig_anim path. Three more death fixtures cover infinite/NaN integer dials and an infinite
flagfold count. The drill compares the exception's type and message as well as its stage and preceding log lines;
a unit counterexample proved the original drill accepted a different exception. The expanded full run compares all
24 recipes and 27 fixtures: 49 equal, two FBX fallbacks, 153,697 stage-one rows, and 90 damaged-evidence cases refused
with all animation keys emitted. Color layers are also retained in their own point/corner order through loose splits,
corner colors move with mirrored faces, and mesh copies own their color buffers; focused unit tests cover these
attributes, which the current scene-row format does not record.

**The Two-sided role's export pass is held twice (2026-11-16).** From 2026-11-14 to 11-16 the C# left a job carrying `twosided=`
by name and only Blender ran the pass. It is modelled now (`BlenderVehicleRig.TwoSided.cs`; the ray casts through
`BlenderBvh.cs`, Blender's own tree and walk), so the three fixtures below also join the stage comparison: every stage's rows
and the exported GLB's bytes against Blender's (first live run: 176 jobs, 162 equal, 14 left; 119 of 119 exports byte-identical;
the u-boat recipes among the equal ones). `Tests/BlenderBvhTests.cs` holds the tree to Blender's own `BVHTree.ray_cast` on four
soups with duplicate and reversed faces (2,080 casts, index and distance to the bit; `tools/vehiclerig-drill/blender_bvh_oracle.py`
prints the file) and the 64 directions to the script's. Planted once: the twin rule off fails the unit suite; the open-pocket
test off fails the drill. Only a `twosided=` names file that cannot be read is still left by name. The comparison of two
implementations does not say which faces a CORRECT pass doubles; that contract stays with
`tools/vehiclerig-drill/blender_two_sided_check.py`, which
runs the production script on the fixture `fx_two_sided` (`recipes_twosided`: one Tower mesh of a closed cube wound outward, a
closed cube wound inside-out, a free-standing sheet, an authored opposite pair, and a sheet under a cover in a walled well that no
straight line reaches from outside) and holds the result to the INPUT: the log's counts (16 doubled, 16 left, 4 twins, 16 new
vertices); the pieces' face counts (12, 24, 4, 4, 4); the outward cube untouched; every doubled face with exactly one partner on
its own position, wound the other way; the pair untouched. The review of PR #283 adds `fx_two_sided_small` and
`fx_two_sided_thin`: a closed cube of side 0.001 and a slab of thickness 0.0001 beside a box 1,000 units away. Both must
keep all 12 original triangles and 8 vertices, with no doubled faces. The ray bias must not skip an intervening wall;
backward rays pull its origin back until this is true. The small-cube case also verifies that a direct `rigfast` call
refuses the Two-sided repair instead of silently ignoring it. Since 2026-12-03 a group's **2-sided** box sends its parts
in the same tag, and three more fixtures hold that: `fx_two_sided_group` and `fx_two_sided_turret` are the same Tower as a
Structure part and as a Turret part of a checked group. Each must come out face for face as the role's Tower, be named in its
own group's names file and in the tag's file, and sit whole on its role's bone (`Root`, `Turret`), the copies included.
`fx_two_sided_reduce` is a free-standing sheet of 81 vertices in a checked Structure group at dial 50: the Structure tier
must cut it, the pass must meet the vertex count the cut left, and every remaining face must be doubled.
The review of PR #336 adds two. `fx_two_sided_fix` is the Structure Tower with **Fix inside-out faces** and **Double-sided**
both on: the fix would reverse the Tower's inside-out cube (judged about the Tower's own axis it faces inward) and the doubling
would copy every face, so the Tower's counts hold both exemptions, and both passes must have run on the rest.
`fx_two_sided_many` holds four two-sided meshes at once, one per kind of group: that Tower; a Railing sheet at dial 50 (a soup
tier); a Default sheet at dial 0, named in the `twosided=` file alone (25 vertices, 32 faces, all doubled); a Turret dome at dial
-100 (the ADD pass first), each on its role's bone.
Codex's review of PR #336 adds `fx_two_sided_artifact`: two skinned `Icosphere` meshes and a sheet, one sphere marked
Two-sided, the others Default under a checked Default box. The importer's bone-shape purge must still remove the unmarked
sphere and keep the marked one and the sheet (the names travel in `twosidedunmarked=`).
`fx_two_sided_gun` (2026-12-03, the Gun group's box) is a hollow tube of one wall under recoil: radius 0.1, 6 long, eight
panels a ring, open at the muzzle and closed at the breech, in a checked Gun group. The check derives from that geometry
which bore faces certainly show their back through the muzzle (a line from the face's centre along one of the pass's 64
directions leaves well inside the opening: 52 faces) and which certainly do not (5 or more deep: no direction lies near
enough to the bore, 16 faces and the 8 of the breech cap). Blender doubled 59 of the 128 wall faces: every face down to
0.4 from the muzzle (48), 11 of the 16 between 0.4 and 1, none deeper, none of the cap. No outside face changed, each
copy lies on its original, and the tube sits whole on the `Barrel` bone. The breech clearance must print the line the
same recipe prints with the box off (there the tube is `Mesh_Barrel`); the tube hangs below the hull's floor so that a
tube counted as ground, or left out of the barrel, changes that line.
`fx_two_sided_secondaries` is the 81-vertex sheet in a checked Secondaries group (role 28) at dial 50: the SECONDARIES
tier must cut it, and the pass must double every face the cut left.
Eleven `TWOSIDED PASS` rows are required. Planted on 2026-12-03, each refused by the fixture named: the clearance
reading `Mesh_Barrel` alone again, the tube counted as ground, and the join not recording the tube (`fx_two_sided_gun`
each time); the SECONDARIES tier taken out of the script (`fx_two_sided_secondaries`); the recipe reader without the two
new boxes (both). Planted earlier, each refused by the fixtures named: the reduce tiers
skipping a two-sided part (`fx_two_sided_reduce`, `fx_two_sided_many`); a two-sided part falling to the body bone
(`fx_two_sided_turret`); the recipe reader ignoring the boxes, and a part of a group joined with its bone instead of kept as its
own mesh (the three single-part group fixtures; planted before the last two existed); the fix's exemption off (`fx_two_sided_fix`:
4 doubled, 28 left); the doubling's exemption off (`fx_two_sided_fix`); the pass taking only the first target
(`fx_two_sided_many`). The first six jobs were in the stage comparison of 2026-12-03 before the review: 225 of 237 jobs equal
to Blender through stage 5 and the GLB bytes, the 12 left by name being the fast path (5), FBX sources (3), unreadable names
files (2), an infinite oar roll and a clip past 100,000 frames. With all eleven, the SECONDARIES tier's stage 2 fixture (`fx_c_secondaries`: the seam grid at 60 beside a Gun box at 50) and its malformed tag (`fx_x_secondariesreduce`), the run of 2026-12-03 after the Gun box and the Secondaries group: 232 of 244 jobs equal, 12 left.
**The fuse's "Fix z-fighting" box** (2026-12-04, `editor/GlbDisconnectedParts.Layers.cs`; ticked per group since
2026-12-05 - the window sets `FuseJob.LiftLayers` from the group's tick, which the fuse already took per job; drilled
on the Sultanhisar with A and U ticked: those two meshes byte-equal to an all-ticked fuse, the other 15 to an
unticked one). `Tests/GlbFuseLayerTests.cs`
drives the pass on level quads built in the test, each a sheet of its own: a small sheet exactly on a large one (the
small one lifted to a twentieth over the gap, the large one not, in either listing order); the large one 0.3 of
the gap ABOVE the small one (the model's own order: the large one rises, by the rest); three and seven sheets on each
other (a gap apart each); a face looking the other way, a sheet crossing at 10 degrees, one beyond the gap and one edge
to edge (no layers); two triangles on each other sharing a vertex (counted, left); a face the fuse leaves out (no
layer); a strip of two quads of which only the first lies on the hull (its far corners stay); a strip lifted off a
hull whose second quad lies only under a plate (that quad's far corners stay); the report line.
`GlbFuseTests.The_z_fighting_box_lifts_a_plate_off_the_deck_it_lies_on_and_changes_nothing_when_off` runs the fuse
itself: box off = the same bytes as the call without the box; box on = two faces lifted, the line, a deck corner
and the plate corner on it written as two vertices; the group job carries the box; at a weld above 0 the pass says
it did not look. Planted on 2026-12-04, each refused: 26 degrees taken for the same way; the surface-share rule
turned; the model's own order turned; a sheet on itself parted; left-out faces counted; the lift to the gap exactly;
no layer under a layer within one look (refused only once the seven-sheet stack existed); faces looking opposite ways
taken; twice the gap taken; every touching face of a lifted sheet moved (refused only once the plate-over-strip shape
existed); a lifted vertex written as one with the vertex that stayed; the weld guard off; the group job's box
dropped. **After the review of 2026-12-05** (an independent pass, shapes of its own; its findings are the tests'
comments): a small sheet of side 9.6258, 9.7, 11.31 and 13.9 on a 14 x 14 one, in either order (the small one rises);
two equal quads cut along opposite diagonals at 400 places (the later rises); a 72-face sheet and its copy with the
faces in another order (the later rises, whichever is it); five nested sheets in either order and eight of sizes that
are no whole numbers (smallest on top, none left); a band with one corner 0.000003 and 0.004 low, and a band 0.001
under its hull throughout (the band rises, the hull stays); a triangle wound both ways on shared vertices on a hull
seen from both sides (nothing moves, nothing is counted, and a plate beside it still counts its own two faces); a
strip handed over in the turned corner order; and through the fuse itself
(`The_z_fighting_box_moves_a_face_the_fuse_rewound_by_its_own_vertices`) a closed beam stored inside out whose top
hangs out past the deck it lies on, with a sheet 1.6 gaps over its far end that must stay. 18 tests in
`GlbFuseLayerTests` (26 rows) and two in `GlbFuseTests`. Planted that night, each refused, beside the thirteen above
on the changed lines: the shares compared for plain inequality; the smaller rule turned; the later rule turned; a
point ON an edge counted as inside (refused only once the 400 places existed - three places passed); the model's
rounding as the band of "on each other"; one point in front enough for the model's own order (these two refused only
once the 0.004 corner and the band under its hull existed - the 0.000003 corner alone is caught by either fix);
faces counted as moved whose vertices did not (refused only once the plate beside the triangle existed); a vertex
with no direction moved all the same; the "nothing found" line gone; the vertex numbers handed over in the stored
order (refused only through the fuse, and only once the fixture was a shape the fuse really rewinds: a strip with
one triangle wound the other way is "a join, left as authored", and a beam lying exactly on its deck is a reversed
copy and keeps its stored winding). NOT tested: the re-plan of a group with mirrored parts carrying the box; the
limits listed in the Review Backlog (their shapes are in `C:/tmp/haf-build/review-layers/Probe.cs`). On the real ship (`C:/tmp/haf-build/turretgame/zf`: the Workshop's own fuse on a snapshot of
`BARBAROS_FBX_fbx_split.glb` and its sidecars through `fuse_lift.ps1`): box off, the output is the user's fused file byte
for byte; box on, 4,054 faces lifted in 11 of 21 groups, nine of which end with no face within the gap of another
sheet (the hull group keeps 148 faces of 63 pairs, one other 4 faces), 3.7 s against 2.1 s. An independent census in
Blender (`overlap_parts2.py`, parallel within 5 degrees, a face whose middle another covers): within 0.0104 units 13.1
square units before and 5.9 after, of which 5.8 is one deck triangle lying on its own sheet; within 0.08 units 74.2
before and 44.3 after, nearly all of it between different groups. The user fused with the box ticked (their file:
the headless run's, byte for byte), Generated, baked and looked: "no more z fighting is seen in game". In that baked
mesh the census of other-colour faces within 0.0005 game units of a face covering them gives 149 triangles for 294, and
in the bow's last two tenths 0.008 square game units for 0.023. Renders with exact depth show no z-fighting before or
after, so they are no evidence either way. The pass as fixed after the review, on the same snapshot: box off still the
user's file byte for byte; box on, the same eleven lines but for one "by up to" (0.1788 for 0.1767) and ten lines "no
two sheets" for the groups that had none; 25 of 183,384 triangles written elsewhere than in the file the user looked
at (`glb_tri_diff.py`: 6 in group D by 0.035 units, 19 in group H by under 0.01), and the Blender census the same 5.9
within 0.0104 units (44.4 for 44.3 within 0.08). That fixed file has not been looked at in game. WHICH layer the
box lifts there, by colour (`who_on_top.py`: the base colour of each moved face and of the staying face under its
middle): 5,062 triangles stand elsewhere than with the box off (the 4,054 lifted and the neighbours that follow at
shared vertices); of 222 square units moved, 199 have no staying same-way face under their middle (the followers, and
lifted faces covered only away from their middle), 7.8 are darker than what is under them, 0.1 lighter, 15.2 alike. The hull group's 5.7 darker-over-lighter are one
patch at the bow deck's height; four of its six largest faces already stood above the face under them.
The follow-up review tests circular orders beside a resolvable stack, shallow crossings, thin closed plates,
overlapping faces that used to count one sample twice, and up to twelve stacked sheets in either listing order.
On the PreDreadnought, the box-off GLB is still byte-identical to the previous run. With the box on, Blender
measured the same 5.857 square units within 0.0104 units, down from 13.135 with the box off.
That push re-run (2026-12-05, the same snapshot and harness): box off, the user's file byte for byte. Box on, 4,048
faces lifted (4,054 before the push) in the same 11 groups, nine of which end with no face within the gap of another
sheet. Group G (761 pairs) keeps 46 faces of 15 pairs where it kept 148 of 63, its highest lift 0.67 units for 0.61;
group H lifts 126 faces for 132, in one look for four, keeps 7 faces and says `1 pair(s) with conflicting heights`;
the other nineteen lines are the same. 288 of 183,384 triangles stand elsewhere than after the first review (269 in
G: median 0.04 units, 0.09 at most; 19 in H: 0.18 at most, the pair now left), 294 elsewhere than in the file the user
looked at in game. The Blender census is 5.857 within 0.0104 units as before and 44.5 for 44.4 within 0.08 (the pair
left in H). The colour check gives the same 7.8 darker, 0.1 lighter and 15.2 alike, on 5,043 triangles standing
elsewhere than with the box off (195.6 square units, 172.5 of them with no staying face under their middle). This
file has not been looked at in game either. Planted against that push's rules, ten: seven refused at once (a
contradicting pair lifted all the same; not counted; a circle's sheets taken for bottoms; the blocked count gone; a
sheet's height from its last support instead of its highest; the points' votes not cleared between points; every
face of a neighbouring sheet voting), three only once a shape existed for each - the limit of 3.15 gaps a look
(sixteen nested sheets: twelve parted, the last four at one height and said), which of two faces of one sheet over a
point counts (a patch over the hull face's middle and a sliver under it), and the count of contradictions from a
later look (a strip just beyond the gap that the lifted plate ends half over and half under). NOT held by a test:
the count of sheets blocked by a circle that only a later look finds. Of the 23 earlier plants 21 are refused as
before and two name code that is gone (the two-to-one majority - its plant in the new wording is refused - and the
depth of the walk). 25 tests in `GlbFuseLayerTests` (37 rows), two in `GlbFuseTests`, 3,677 in all.
**A reversed copy lying on a face, in game** (2026-12-04, `editor/CoincidentTwinGap.cs`, run by the static bake).
`Tests/CoincidentTwinGapTests.cs` builds its shapes in the test and asks two things: every copy ends off the place it lay
on along its own direction (the whole gap where its vertices are its own or its neighbours look its way, over half of it
anywhere), and every triangle that is no copy keeps its vertex numbers and positions to the bit. It holds: a tent and
its copies on vertices of their own; a flat sheet of copies on shared vertices beside a wall with a neighbour (the
copies move as one, nothing else moves); a copy on the SAME vertices as its face (a vertex each for the copy); a welded
box and its reverse, the copies on the box's vertices or on their own (three directions per corner, the whole gap on
all twelve); a steep cone of eight faces (each copy gets the tip to itself) and a shallow one of sixteen (one sheet, the
tip moves along the mean of its copies, straight down the axis); two copies 40 degrees apart on one edge (split); one
place with a face, three reverses and a same-way duplicate (all three reverses move, the duplicate stays); a copy
without area (counted, left, and its neighbours part all the same) and a triangle with two corners on one place (not
counted); the copy listed before its face (the later one moves, whichever it is); no copy, and the input arrays never
written; a position stored as -0; the gap's value and the log sentence in its three forms. Planted on 2026-12-04, each
refused: the 30 degrees turned into "any angle under 90" (the first cut's rule), into 60 degrees, and into "never
together"; a copy moving a vertex others use; same-way triangles taken for copies; only the first reverse on a place
moved; a copy without area moved; lines counted; the move turned backwards; the mean not normalised; the first copy's
direction used for the group's; a copy's own direction not normalised; the input positions written. A fourteenth - the
output aliasing the caller's triangle array - was refused by nothing until a shape that renumbers a corner was added
to that test. On the real ship (`C:/tmp/haf-build/turretgame/v3/GapDrill.cs` on the Factory's extracted
`PreDreadnought.obj`, scaled to the bake's size, 189,341 triangles): 3,744 copies moved, 6,393 vertices moved, 185
added, 47 to 62 ms; a second run finds none left on a face; every copy is at least 0.00381 off its face (0.00389 at
the first percentile, 0.004 at the median); of the other 185,597 triangles none has a corner renumbered or moved; 7,593
of the copies' 11,232 corners still share a vertex with another copy. What decided the rule was the game: one bake of
the Lab's output with a treatment per turret dome (`make_test_glb.py` in the folder above), looked at by the user. I
read its two large domes the wrong way round at first - the clean one stands on the grey deck by the anchor chain and
is the one whose copies were MOVED - and built the other treatment; the second look in game refused it. The third
look was at a cut that moved both faces of a pair 0.002 each ("all turrets now look much better"). An independent
review of that cut (the rule run on rebuilt shapes and on the ship) found it left pairs in one place on a welded box
and at a cone's tip, opened 823 joins between a moved outer face and its neighbour and tilted 2,198 faces outside any
pair; this cut, which moves only the copy, came out of it. The user baked it with the polygon order preserved (Console: 3,923 copies moved, 6,579 vertices moved, 202 added, on a model Generated again since), rebuilt and looked: "in game it looks also good". In that baked mesh, of the pairs at the rim of a doubled patch, the member left in place continues its neighbour's surface in 1,784 and is wound against it in none (`C:/tmp/haf-build/turretgame/bake5/whichmoved.py`; planted on an earlier bake with the authored faces moved instead, it names 554). The review of PR #338
also tested the extracted PreDreadnought in Unity. Polygon optimization swapped the first face on 681 of 3,744 pairs.
With polygon order preserved, every pair kept the authored face first. The Tier 1 bake fixture
(`BakeFeatureTest`) also checks a cube with reversed copies and Winding fix enabled. It expects two original
outward faces at the cube top and two inward faces one gap below.
**The turret floor** (2026-12-03, new shapes and the colour checks added 2026-12-04). `fx_turret_floor` holds seventeen Turret parts under the Turret group's 2-sided box, each a two-sided mesh of its own (`Mesh___two__<name>`), one for each
thing the rule decides, and `blender_two_sided_check.py` holds Blender's result to that list: a dome with two ports
(floor at the ports' sill), the same wound inside-out without ports (floor a tenth up, and facing up all the same), a
cup open above, a lid 0.05 high, a horseshoe (an outline no fan fills: 6 triangles, none over the notch), a shell
narrowing to a small opening, a closed box, a dome of 120 panels with a crack, a port 0.01 above the rim (floor at its
sill, the one level tried), a box that forks into two prongs with a port in one (the cuts at the sill and halfway are
two outlines, the third is the floor), an arch of two legs under one roof (found open; the other opening lies at the
ring's own level, so no level is left to cut at), a tub open above and below (its open top is no port: floor a tenth up,
no lid), a shell with ports from two heights (floor at the lower sill) and the forked box splitting higher (the sill's cut
is two outlines, the one halfway down is the floor). It also covers two missing wall panels with a forked boundary
(floor a tenth up) and a positive-area outline that crosses itself (left open). Per floor: the triangle count
(the outline's points less two), every triangle facing up
at the cut's height, the outline's area, its own wall's material (the horseshoe's wall is Brass, the others Steel), ONE UV
on every corner - the middle of a wall face of that shell the cut runs through - and every corner's normal straight up. The
dome's wall carries file normals tilted 45 degrees and a colour per vertex: its floor wears one of those colours. The Cupola of
`fx_two_sided_many` holds the floor on a two-sided Turret mesh, made before the pass. Thirteen `TWOSIDED PASS` rows are
required. **Only with the Turret group's 2-sided box** (2026-12-04, user: "the turret floor should only be applied when
the option 2 walled is enabled ... the 2 sided checkbox, otherwise it would not make sense"): `fx_turret_floor_off` is
the same model with the box off - its parts join into the plain `Mesh_Turret`, no floor line is printed and the mesh
holds exactly its input's faces. The seventeenth part, the Battery, is ONE part of two shells (a Steel can with a port
beside a Brass tub open above), and holds what the others, as meshes of their own, no longer do: each shell's floor cut
from its own faces, at the height its own rings give, in its own wall's material. After that change every plant below
was run again against the reworked check, 25 in all, each refused with a message of its own: the floor also on the plain
Turret mesh (refused by `fx_turret_floor_off`), no floor at all, a shell cut from all the mesh's faces and a shell's
height taken from another shell's rings (the Battery each), and the 21 others listed here. Run through Blender with the
box off, a copy of the Barbaros recipe gives the same GLB, byte for byte, as the script from before the floor. Planted on 2026-12-03, each refused by `fx_turret_floor` unless named: the bottom-tenth rule off; the quarter
rule off; the plate rule off; cracks counted as openings; one level instead of three; the floor a tenth of the height
under the sill instead of at it; a cut through a corner computed instead of taken; the outline not turned to face up (also `fx_two_sided_many`); straight-line points kept; the corner data not
copied; the floor made after the Two-sided pass, and the two-sided Turret mesh not recorded (`fx_two_sided_many` each).
Two plants were refused by nothing, rightly, and what they removed is gone: the ear clipping's check that its triangles'
areas add up to the outline's (every ear takes exactly its own area off the outline's sum, so it could not fire), and a
guard against a level at the ring itself (a cut there meets no wall, so no floor comes of it either way: the arch).
Planted on 2026-12-04, each refused by `fx_turret_floor` with a message of its own: the upper-half rule off (the tub's
floor at 100 %); the highest port instead of the lowest; the middle level left out; the wall corner's whole data copied
(a floor corner's normal (-0.56, 0.32, 0.76)); a wall corner's UV instead of the face's middle; a UV per corner (the
first version); the material from another shell's wall; the corner colours not copied, and copied per corner; every
shell cut from all the mesh's faces. One plant was refused by nothing: each floor vertex taking the wall vertex under it
as its example instead of one vertex for the whole floor. A Turret mesh is whole on one bone and the fixture's colours
are per corner, so the two give the same bytes; a mesh with a colour per POINT would differ, and no fixture holds one.
Not held by any shape, by the review's count (2026-12-04): the sizes of the thresholds (a tenth, a quarter, a hundredth,
5 %, a half, the millionth of the straight-line rule) beyond the shapes that sit far on either side of them, the order two
ports are met in, and a position stored as -0.0 beside 0.0 (the port adds 0f to each coordinate for
it; a fixture's wall and cap come from the same expressions). The ear clipping itself is held outside Blender on ten whole-number outlines, the same
lists in `Tests/VehicleRigTurretFloorTests.cs` (the port) and `Tests/test_vehicle_rig_math.py` (the script). The C#
stage against Blender, on a scratch project of the Barbaros recipe alone and every fixture (not the gate's project,
whose count is in the parity stamp's commit message; rerun 2026-12-04 after the 2-sided-box rule, with `fx_turret_floor_off` added): 201 of 207 jobs equal,
6 left by name, all 150 exports byte-identical, the Barbaros with its three floors among them.
The window's side: `Tests/VehicleRigArgsTests.cs` reads `VehicleLabWindow.cs` as text and holds every box's field, its save,
load, reset and dial row to the reader's table, and Generate's argument to the file of every two-sided part (planted: the
role's own list passed instead compiles and is refused). `tools/vehiclelab_save_unity_drill.sh` row 15b saves and loads a box in
the real window; `tools/riganim_unity_import_drill.sh` holds the window's arguments to the reader's on two recipes with boxes,
one of them on the fast path (no saved recipe has a box yet, so the row over the saved recipes does not reach that branch). Planted once, each refused: the
pass skipped, the twin rule off, the open-pocket test off (the well's sheet is then missed), the front side tested instead of the
back, every face doubled, the copy not reversed, the copy moved.
Pure tests also hold ray-origin retreat across several walls in both directions, and the Lab's Generate gate treats
Two-sided alone as geometry work while refusing it on the source-skeleton fast path.

The pass's design was decided by a see-through census on the U-boat part it was written for (rays from 301 outside directions
the pass does not use; a ray counts when it meets a culled back with nothing drawn within 1.5 insets behind): the source 4,529
of 506,759 rays; Rudder's all-doubled 23,516; a first per-face version that also reversed faces and inset its copies 2,189
(297 from reversals, 1,241 from copies sticking out); coincident copies, no reversal and the pocket test 8.

**Step (c), stage 2 of item (5), the weld tiers (2026-10-15).** `editor/BlenderVehicleRig.Stage2.cs` + `editor/BlenderWeld.cs`
are the script's SOURCE-SIDE reduction tiers in C#, held by `vehiclerig.exe --stages 2` after stage 1 on the same rows. Per
tier (DEFAULT, RIGGING, SHROUD, RAILING, CHAIN, STRUCTURE, BODY, DECK, OAR, SAIL, RUDDER, WHEEL, GUN, SECONDARIES, WINDOW, FLIP, PRESERVE, DETAIL; skipped without
names or at 0.5 % or less, the dials read as `min(95, max(0, float))` - a `nan` is 0, as Python's max keeps its first
argument) and per named part (the first object of the name; a name the scene has not is the WARN): the mesh into a bmesh;
the WELD tiers (all but RIGGING, SHROUD, RAILING and CHAIN) run `remove_doubles` within each material - the vertices whose corners all
share one material, grouped in the order the materials are first met, at 1e-5 of the part's largest extent -, then mark
the manifold edges over 40 degrees sharp; triangulate (a no-op on triangles); the bmesh back into the mesh, every face
smooth; the dial's target `max(8, int(v0 * (1 - pct / 100)))` from the welded count and, above it, the DECIMATE modifier at
`ratio = max(0.02, target / vmid)` (a float32 property) - `BlenderDecimate`'s collapse on the mesh as the modifier converts
it -, the evaluated mesh into a new datablock named after the old through the mesh name pool and the old removed; the lines
per part and per tier (`%.0f` through `PyFixed`). Rules read from Blender 5.1.2 and measured: `BMesh` now carries
BLI_mempool's free list (a killed slot is reused by the next creation, last freed first; the walks stay in slot order),
since the weld creates faces after kills; `find_doubles` is BLI_kdtree's median-balanced tree searched in the BALANCED
node order, a cluster of two keeping the lower index, a larger one the member nearest its float32 centroid (the search's
origin first, then the lowest index); `weld_verts` re-makes each edge between the targets (an existing edge reused, a new
one with the old flags) and each face from its mapped corners (an identical face reused, else the new face takes the old
face's attributes and the corners' data, then the two SWAP so the old slot lives on with the new corners), then kills the
tagged faces, edges and vertices in that order; the operator is flagged NORMALS_CALC, so every face normal is recomputed
when it finishes - the sharp test reads those, not the copied ones (8,062 sharp edges on the Romanic's hull against 8,041
before that line, and two vertices of difference after the collapse); `calc_face_angle` is `angle_normalized_v3v3` on the
stored normals (2 asinf(|a - b| / 2) through the C runtime's asinf) against `math.radians(40)` in double; the vertex
normals the modifier reads are `Mesh::vert_normals()` = the custom normals mixed per vertex, whose fans now stop at the
weld's sharp EDGES as at sharp faces (`VehicleProbe.DecodeCustomShorts` learned the edge set) - the true normals broke a
matching part, the fans without the edges left the Romanic two vertices off; a packed vertex pair must hash through
`BlenderMesh.EdgeKeyComparer` (the plain `long` hash XORs its halves: a 65k-vertex part took 6 s to convert, 83 ms after).
Measured on the registry dump: 20 of the 24 recipes equal row for row after stage 2 (306,717 rows; the two FBX sources
left by name), 2 left by name at stage 2 - the khelandion's RIGGING and the Wespe's SHROUD tier run the limited dissolve,
`bmesh.ops.dissolve_limit`, not ported yet -, and the 30 fixtures equal, three of them for this stage
(`vehiclerig_fixtures.py`: a 24-vertex split box over two materials welded to 16 with every box edge sharp, a bumpy grid
with a doubled seam row welded then collapsed to the dial, four tiers in one scene with a WARN, a 0.5 dial skipped and a
120 dial clamped to 95). The S2_* tampers (7 kinds; 6 on the gate's sample, whose damaged job prints no tier line) are each
refused in `--stages 2` mode. A Blender probe of the weld steps alone
(`weld_probe.py`, scratch) was the arbiter for the Romanic: the welded mesh's positions, corners, UVs and edges hashed
equal from the first run, the sharp count and the normals did not until the two rules above. The review of that work found
the gate blind to the weld's edge order, its sharp_edge set and the custom-normal shorts it carries (the MESH row hashed
positions, corners, materials and UVs only, so a mis-copied normal on a part under its target passed): the row now carries
the edge list, the sharp_edge attribute (the importer writes it, all false, beside the custom normals - so only on a mesh
with file normals; a mesh-level operation keeps it; a BMesh round trip - the edit-mode split, the decimate, the weld - writes
it back only when an edge is marked: three Blender probes of the fixtures settled the rule) and the shorts per corner,
in both dumps and both renders - the rig_anim drill's 145 jobs hold them through its four stages too -, with S2_* tampers
on each; a fixture with a scaled, turned node in a weld tier holds the distance rule (o.dimensions after transform_apply).

**Step (c), stage 2 of item (5), the soup tiers (2026-10-16).** The RIGGING and SHROUD tiers run no weld: the script hands the raw
mesh to `_dissolve_limited(_rb, 5.0)` and then `bmesh.ops.triangulate` on every face, and part 1 left both recipes that take
them to Blender by name. `editor/BlenderDissolve.cs` is `bmesh.ops.dissolve_limit` (`BM_mesh_decimate_dissolve_ex`, Blender
5.1.2): the EDGE phase heaps every input edge with two faces by `bm_edge_calc_dissolve_error` (-cos of the face angle when
the faces are contiguous, invalid otherwise) against -cosf(angle) - the angle `math.radians(5.0)` into the float property -
and joins pairs from the top while the cost holds (`BM_faces_join_pair`: when the faces share the vertex twice over the edge
one is reversed; `BM_faces_join` builds the n-gon from the two rings' edges minus the shared one, sorted by winding
(`bm_edges_sort_winding`), reuses a double when `BM_face_exists` finds one, copies each new corner's data from the old corner
at the same vertex, kills the old faces and leaves the shared edge wire; the joined face re-enters the heap through its edges,
whose costs are recomputed from the new normal), then kills the edges left wire in reverse slot order and the vertices left
alone; the VERT phase heaps every input vertex with exactly two edges by `bm_vert_edge_face_angle` (pi minus the angle at the
vertex, scaled down by the face angle where the two faces meet) and collapses from the top while under the limit and not
degenerate (`bm_vert_collapse_is_degenerate`: the vertex's two faces projected on their dominant axis, the sign of each
corner's cross product before and after the collapse, and a point-in-triangle test for the other faces' corners);
`BM_vert_collapse_edge` -> `bmesh_kernel_join_edge_kill_vert` splices the edge, drops a degenerate loop or a duplicate edge
it makes, and the kernel's own kills reuse slots through BLI_mempool's free list as every creation here does. Face normals
are tri/quad/Newell (`normal_tri_v3`, `normal_quad_v3`, `normal_poly_v3`) and the operator's NORMALS_CALC recomputes them
all when it finishes. `editor/BlenderPolyfill.cs` is `bmesh.ops.triangulate` (`BM_mesh_triangulate` tag_only on every face
of four or more corners, the mapping variant: a double it would make is kept): a quad takes `BM_face_triangulate`'s BEAUTY
rule (`is_quad_flip_v3` first, then `BM_verts_calc_rotate_beauty` on the projected corners: the diagonal whose two
triangles score better by area and perimeter), an n-gon goes through `axis_dominant_v3_to_m3_negate` into 2D, then
`BLI_polyfill_calc` (sign 1: ear clipping that alternates CLIP_EVEN and the sweep, the concave and tangential corners in a
balanced kd-tree whose ear test is precomputed per candidate) and `BLI_polyfill_beautify` (every interior half-edge in a heap
by `BLI_polyfill_beautify_quad_rotate_calc_ex`, rotated while negative, the neighbours re-costed); the triangles become
faces through `BM_face_create_verts` in the polyfill's order (edges ensured (v2 v0), (v0 v1), (v1 v2)), the last one swapped
into the original face's slot and the rest killed. `BlenderVehicleRig.Stage2.cs` runs `_dissolve_limited` exactly as the
script chunks it: at or under 4,000 faces one call over every vertex and edge in slot order; above it, the faces'
`calc_center_median` (float32 sum, times 1/len) are BSP-split at the median along the widest span (Python's `max - min` in
double, the first widest axis, a stable sort, `len // 2`, the second half popped first) until every cell holds at most
4,000, then per leaf the edges whose two faces lie in the cell and the vertices whose faces all do, each list in index
order, one dissolve_limit per leaf when either list is non-empty - the greedy order the script fixed on 2026-10-12. The
dial's base is the raw count on a soup tier, `use_smooth` is set on the weld tiers only. Measured: the drill's "dissolve
pass" named-left rule is gone, so any stage 2 decline FAILs; 22 of the 24 recipes equal row for row after both stages
(307,475 rows, the two FBX left by name) - the khelandion's 91 and the Wespe's 26 parts through the dissolve, the Wespe's
141k-vertex shroud through the BSP cells -, 36 fixtures equal, three new (`fx_c_soup_flat`: a flat 6 x 6 grid dissolved to one
quad - 50 faces to 2 - and cut back to two triangles with its UVs; `fx_c_soup_L`: an L-shaped strip whose concave hexagon takes
the ear clipping's kd-tree, 40 faces to 4, beside a lone flat quad on the quad rule; `fx_c_soup_bumpy`: a 4,800-face bumpy
grid, over the cap, dissolved per BSP cell to 182 faces), equal from the first run of each. `Tests/VehicleRigDissolveTests.cs`
holds the flat grid's dissolve to one quad (4 vertices, the Newell normal, the UVs carried) and its triangulation, the
bumpy grid's four coplanar strips with their straight-run vertices collapsed, the hexagon's Newell normal, the ear clipping's
cover of a square, an L and a U (n - 2 triangles inside the ring, the area summed; sign 0 detects the ring's direction as
sign -1), and the beautify's choice of the short diagonal on a kite with the rotate rule's contract both ways.
Review of PR #177 (2026-10-16): a valid 4,002-triangle source reproduces a cross-cell splice. The first BSP cell joins two
triangles, collapses their collinear rim vertex, and splices away an existing edge queued for the second cell. Blender's
wrapper raises `TypeError: edges: 0 BMEdge has been removed`; the model now records the same death before `to_mesh`, rather
than leaving the case unmodelled. The stage comparison checks its exact exception and preceding log lines. A permanent unit
regression and `DIES:2:fx_d_chunk_splice` hold the case. `BMeshTests` also pins the two-disk edge lookup after a topology edit
puts duplicate edges in different disk orders (the author's concurrent follow-up supplied the lookup fix).
`fx_c_soup_attributes` holds custom normals, vertex colours and two UV layers through the soup's joins, collapse and
triangulation. The colours part was not true when the review wrote it: the stage rows' MESH row carried no colour layer at
all, so a plant that stopped the vertex collapse copying corner colours passed every drill (found verifying the review by
plant, 2026-10-16; the weld tiers of part 1 had moved colours unseen too). The MESH row now ends in a colour field, shared
by both dumps (`tools/riganim-drill/scene_rows.py`) and the C# render: every colour attribute in code-point order of its
name, its domain and the SHA-256 of its bytes (a BYTE_COLOR read back exactly as round(color_srgb * 255), the decimate
drill's reading; any other type hashed as floats under its type's name, so it cannot match a model holding bytes). Every
stage stayed equal with colours compared (rig_anim 134 of 145 through four stages, vehicle_rig 60 of 62), the same colour
plant now FAILs on `fx_c_soup_attributes` alone, and a format tamper is refused by both drills. The stage 2 value tamper
(`S2_MESH_colours`) is written only when the job the tamper copies come from has a colour layer, and today's (the first
all-stage glTF job) has none, so it does not run; the plant above is the evidence that a changed colour is caught. Full positive comparison: all 24 saved recipes and 38 fixture jobs, 60 of 62 equal after both stages,
307,490 rows, the two FBX sources left by name; 1,762 unit tests pass. Independent temporary Blender probes also matched
4,400 polygon/grid/soup cases in vertex and edge order, face winding, material/smooth flags and UVs, including degenerate,
non-manifold and inconsistently wound meshes. These probes are review evidence; the committed regressions run in the gate.
Remaining source-read branches still need dedicated fixtures (double-face reuse, degenerate refusals, kill-degenerate and
kill-duplicate, wire cleanup, tangential/desperate polyfill, concave-quad flips, triangulate doubles); randomized matches
do not prove each branch was reached.
Scoped out, named: a name listed twice in one tier's list would name its second datablock differently
(the Lab lists a part once).

**The dissolve's delimit is NORMAL, not empty (2026-11-25).** The paragraph above read the script's
`bmesh.ops.dissolve_limit(...)` as delimit 0 because the call gives none. Blender gives an operator's unset flag slot the
first value of its enum (`bmo_op_slots_init`), and `bmo_enum_dissolve_limit_flags` starts with `NORMAL`: a manifold edge
whose two faces are wound against each other is a delimiter and is never joined, and a vertex with such an edge is judged
by its plain edge angle. The port joined those faces, turning one of them over first (`BM_faces_join_pair`). Every
fixture and every other recipe of the sample was equal with the rule wrong, so none of them held it; the 4,400 temporary
probes named above list inconsistently wound meshes among their matches, but no committed case held the dissolve on
them. Found when `hms_roberts_1940_split_fused` came under the 40 MB sample limit after a re-fuse: one RAILING
part of 133,133 vertices, 123,842 left here and 124,369 in Blender. How it was narrowed, for the next mismatch of this
kind: both sides dumped, for that part, every face's centre as bits, each BSP cell's face list, each cell's edge and
vertex lists, and the element counts after each of the 64 cells (an instrumented copy of the script's `_dissolve_limited`
against the same rows from `DissolveLimited`). Everything up to the first dissolve was equal; after the first cell the
vertex counts were equal and the face counts six apart; 16 of that cell's 2,185 edges ended differently; Blender, handed
each of those edges alone on a copy of the mesh, dissolved ten and kept six, and the six were the ones whose two faces run
the same way along the edge. Now held by `Tests/DissolveDelimitTests.cs` (14 cases, managed and native: the pair of
triangles, a strip wound -, +, +, -, a vertex on a delimiter edge with a bend under the limit, one between folded faces
with a bend over it, and the control wound alike; every count is Blender 5.1.2's with the slot unset) and by the drill
fixture `fx_c_soup_wound` (Patch: a flat 7 x 7 grid with a third of its cells' second triangles turned over, 49 vertices
to 29 through the dissolve; Seam: a grid whose upper half is turned over with a 4 degree zigzag between the halves, 49 to
6). Planted: the code before the fix fails the fixture on Patch (6 against 29) and 12 of the 14 cases; with the edge half
kept and the vertex half removed from the managed code, the fixture fails on Seam (11 against 6) and the Roberts part
again (123,942).

**Step (d), stage 3 of item (5), part d1: the frame every rig shares (2026-10-16).** Stage 3 is 1,382 lines of branches keyed on
the role lists, so it is ported by branch: `editor/BlenderVehicleRig.Stage3.cs` declines a job by name ("stage 3: the ... is not
modelled yet") when a list a later part ports is non-empty - turrets, guns, muzzles, cradles, trails, rotors, tail rotors,
sails, flags, oars, tracks - and the drill (`--stages 3`) counts that job as left, any other decline as a FAIL. What part d1
runs, against vehicle_rig.py 1515-2896: the wheel clustering - per wheel name `find()` (a missing one is the script's VEHICLE
ERROR with the part list as Python prints a list of str, and exit 1), the part's `world_bbox` (`VehicleProbe.WorldBox`: the
local bound_box corners through matrix_world), `(max(s), c, s, name)` sorted by `-max(s)` (Python's stable sort keeps the list
order on a tie), a part joining the FIRST cluster whose anchor centre lies within `0.75 * m` of it (Vector.length: float32
products summed in double from the last component) - the armature `VehicleRig` (object and datablock names made unique),
`Root` (0,0,0)-(0,0.25,0) and, under the wave rock, `RootHull` (0,0,0)-(0,0.2,0) beneath it as the body bone; `rock_on` is
`(rock_deg > 0 or pitch > 0) and rock_frames >= 2` with Python's `min(45, max(0, x))` (a NaN amplitude clamps to 45), a blank
pitch reading 2.4, and a frame count of 0 or less taking the clip's (at least 2) - so the Lab's one-frame cycle leaves the rock
off; one `Wheel_%02d` bone per cluster at the anchor's centre, its tail `c + axle * max(0.05, max(s) * 0.25)` in float32
(`axle_axis`: X, Y or Z forced by argv[6].upper(), else the thinnest extent, the first on a tie), parented to the body bone;
leaving edit mode is `RestFromEditBones`, the BONE and PB rows in depth-first order with children in creation order. The
RUDDER, PRESERVE and FLIP sets resolve their names through `find_opt` (a missing one is a WARN) and print their lines (the
preserve dial as `%.0f`). The skinning gives every part the script holds (the scene's meshes with vertices, in scene order)
one vertex group - its cluster's bone, else the body bone - at weight 1, an Armature modifier on VehicleRig and VehicleRig as
parent (local transform and parent inverse kept; the armature is the identity). The join per bone groups the parts by bone, a
rudder, preserve or flip part keyed apart (`__rud__`, `__keep__`, `__flip__` + its name, in that precedence), joins each group
into its first member - `BlenderRigAnim.JoinMeshes`, rig_anim's join factored out of its stage 4 unchanged (the rig_anim drill
equal as before, 134 of 145) - frees the joined objects' names and renames the survivor `Mesh_<key>`, the object's own name freed
first and the new one made unique (a part still holding `Mesh_Wheel_00` gives the wheel group `Mesh_Wheel_00.001`). Measured:
10 of the 24 recipes equal row for row through stage 3 (Ribauldequin, the organ gun with 147 wheel parts in two clusters,
the Jurassic gatling, Bremen, the Teutonic's 21 meshes, the Romanic, the Svea, the Dragon, the Espana, the canoe with its
RootHull), 12 left at stage 3 by name, the 2 FBX by name; 41 of 42 fixture jobs equal, the tread fixture left; 457,526 rows
(FULL). Four fixtures hold the branches no recipe takes: `fx_r_wheels` (two tires thin along Y, an off-centre bolt joining
the first, a cube wheel whose tied extents give X, the tire listed twice, the rock's RootHull, a rudder also listed as preserve,
a missing name in each set, a body part named `Mesh_Wheel_00`, an animated part joined into the hull), `fx_r_axis` (the axle
forced to Z; a one-frame rock cycle), `fx_r_many` (101 clusters, the last `Wheel_100`; a 0.1-wide wheel on the 0.05 length
floor; a hundred tied sizes), `fx_r_missing_wheel` (find()'s exit in stage 3, `EXIT:3:`; the exit fixtures now name their
stage in a table). Eleven plants, one per rule, each caught on its own job with a row difference: the axle tie, the RootHull,
the one-frame cycle, the rudder/preserve precedence, the length floor, the stable sort, the 0.75 threshold, the name
collision, the WARN lines, the exit, and a wheel bone's head moved by 1e-6 (caught on Ribauldequin). The first plant run
reported all eleven caught when every job had died of a missing Newtonsoft.Json beside the plant's exe; the harness now
refuses an exception as a verdict. `Tests/VehicleRigStage3Tests.cs` holds the axle on ties and Python's repr of a part name
(quotes, backslash, control characters; the missing-wheel fixture also names a part with a quote). Not held by a committed fixture: a mesh object without
vertices (left in the scene unskinned by `mesh_objects()`; a glTF primitive cannot carry none), the blank argv[21] (the Lab
always writes the pitch), the joined objects' freed names being reused later in stage 3.
A source-reading review of part d1 before its PR found four defects; each is now fixed, fixtured and planted. (1) The join
drops nothing: Blender's `join_materials` adds the EMPTY slot for a member without material slots (its faces take it) and drops
the set again only when the active has none and nothing else joined - vehicle_rig keeps material-less meshes, rig_anim drops
them, so only the vehicle path meets it (`fx_r_slotless`: a slot-less active, a slot-less second member, two slot-less parts).
(2) find()'s exit prints the missing name with a plain `'%s'` (the part list is repr'd): `fx_r_missing_wheel` misses
"Ghost's wheel" beside a part named Bob's. (3) `Object.bound_box` is the bounds of the LAST EVALUATION (`bounds_eval`), not of
the mesh: `bm.to_mesh` only tags, every `bpy.ops` call updates the view layer before it runs (`bpy_operator_function.cc`), so a
part reduced by stage 2's last active tier with no decimate after it reaches stage 3 with its pre-reduction box - measured
(`fx_r_stale`: a wheel whose weld drops its extreme corner; Blender's Wheel_00 length 0.25000125 is the stale extent's, the
current mesh gives 0.25). The model keeps each part's pre-change box from its tier's to_mesh until the next evaluation (the next
active tier's `mode_set`, the decimate's `evaluated_depsgraph_get`, stage 3's `mode_set`); stage 2's own `o.dimensions` reads it
too; six jobs reach stage 3 with a stale box, one wheel is measured on it. (4) Nodes in no glTF scene go to the importer's
"Orphan Nodes" collection, listed after the scene's own objects - and that collection is NOT in the view layer when the script
runs (measured, the reviewer's reading was the scene order only): `_apply_transforms`' `select_set` raises inside `_guard` (the
crash line, exit 1: `fx_r_orphan`, and `fx_r_noscene` whose one scene lists no node), and a source whose ONE mesh is such a
node dies unguarded at the split's `view_layer.objects.active =` (`fx_r_noscene1`: "RuntimeError: Error: ViewLayer
'ViewLayer' does not contain object 'Hull'" - Blender's operator error ends in a newline, which the dump harnesses now write as
a backslash and an n, keeping the DIES row one row under its seal). The stage model orders scene objects by collection
(`SceneObject.Collection`) at the import, the second model, the split and the armature's link. Also: static tracks rig as plain
body parts (`tracks_static` empties `track_names`; `fx_b_merge2` is now equal through stage 3), and `max(0.05, nan)` is 0.05.
Six plants, one per fix, each caught on its fixture - the stale-box plant first passed: the fixture's twin was the vertex the
weld KEEPS, so the mesh still reached the extreme; the corner and the twin swapped, it bites. Measured after: 10 of 24
recipes and 47 of 47 fixture jobs equal through stage 3 (457,633 rows), 12 recipes left at stage 3 by name, the 2 FBX by name;
1,776 tests.

Review of PR #178 (2026-10-16): `find()`'s missing-part list differed for valid names containing non-breaking spaces or
invisible format characters: Python repr escapes them, while the port wrote them literally. The missing-wheel fixture now
contains both and failed before the fix. `PyStrRepr` uses the pinned Blender runtime's Unicode 15.1 printability ranges;
.NET Framework and Mono carry older Unicode data, so their category tables would also misclassify newer printable names.
Eight additional examples and an independent checksum of repr over all 1,112,064 Unicode scalars hold the escaping,
quote choice and supplementary characters (Blender 5.1.2 / Python 3.13.9). Unit suite: 1,785 passing.
The gate previously tested damaged rows only through stages 1 and 2; a sealed stage-three bone edit passed that comparison.
It now requires the intact `fx_r_wheels` seed to be fully compared with no named decline, then rejects 15 independently
sealed stage-three changes: added/changed logs, frame, object matrix/parent, mesh positions/loops/UV/colours, weights,
wheel-bone length/rest/parent, pose location and action range. Each must fail in the stage-three comparison, independently
of the parser and checksum. All 15 fail for the intended reason; the intact control passes. FULL=1 VEHICLERIG_KEYS=1 positive comparison: 57 of 71 jobs equal through stage 3, 457,633 rows (all 47 fixtures and 10 of
24 saved recipes; 12 later rig branches and two FBX sources left by name). Three independent temporary native jobs also
match for freed object-name reuse, blank pitch's default RootHull, and NaN pitch with a one-frame cycle. Those branches
still lack committed native fixtures.

**Step (d), stage 3 of item (5), part d2: the sail, rigging on the sail, the flag (2026-10-16).** Against vehicle_rig.py
1895-2023 and the skinning loop's fold bands: the sail parts (`find_opt`: a missing name is a WARN) go on ONE `Sail` bone
whose head sits at the sails' box centre in x and y and at the KEEL LINE less 0.05 in z - the keel the lowest z of every
mesh's eight world `bound_box` corners (`matrix_world @ Vector(c)`: the float32 products summed in double, rounded to float),
the box from the same corners, `0.5 * (a + b)` and `keel - 0.05` in double before `Vector((...))` rounds them - and whose tail
rises by `max(0.3, 0.25 * height)` (a float32 add). Under argv[71] == "1" (`sail_fold`) three bones chain below it,
`SailF1..F3`, their heads at the box centre on the fold cuts `top - h * q / 4.0` (h = `max(1e-6, height)`), each tail
`max(0.1, 0.25 * h / 4.0)` down; each sail vertex then skins to the bone owning its height band (its world z against the cuts,
`<`), a group per non-empty band in band order, and the join unites the bands by name in object order. A sail part also listed
as a wheel keeps its wheel cluster's bone but skins to the Sail. With a sail found, the rigging parts ride the Sail bone
(`find_opt`, a missing name skipped silently) as ONE mesh of their own (`__rigsail__`, never `Mesh_Sail`, which the export
doubles); without one, rigging stays on the body. The flag parts go on one `Flag` bone - struck: the head at the keel line
less 0.05; under `flagfold=`, hinged at the flags' top - its tail up by `max(0.3, 0.25 * height)`; `flagfold=` reads
`max(-175, min(175, float(deg)))` and `max(1, int(float(frames)))` (blank: 0 and 12). The lines keep the script's order:
SAIL, RIGGING, then RUDDER, PRESERVE and FLIP, then FLAG; the fold bands print per sail part in the skinning. Measured: 14 of
the 24 recipes equal row for row through stage 3 (the 1861 frigate, Salegs and the Great Eastern with a sail, the BGM-71 with a
struck flag - all equal on the first run), 8 left at stage 3 by name, the 2 FBX by name; `fx_r_sail` (an upright canvas grid
and a topsail falling into all four bands, the topsail also a wheel, rigging on the sail, a missing sail and a missing rigging
name, a struck flag, a wheel) and `fx_r_flagfold` (a flag folding -30 degrees over 8 frames, a missing flag name, rigging
without a sail) equal on the first run; 63 of 73 jobs equal (FULL, 457,785 rows); 1,785 tests. Nine plants, one per rule,
each caught on its job (the keel's offset and its set of meshes, the fold cuts, the band direction, the rigging's own mesh, the
sail winning over a wheel, the flag's hinge, the 0.3 rise floor, the sail WARN). No recipe takes the fold, rigging on a sail
or the flag fold (Triconter folds and the Khelandion rigs, both left for their oars).
The source-reading review of d2 found no geometry or skinning divergence, but argument parsing that was not Python's: (1)
float() is not .NET's TryParse - Python first turns a non-ASCII space into ' ' and a Unicode decimal digit into its ASCII
digit, strips only the ASCII whitespace (so "\x1c3\x1f", which str.strip() reduces to "3", is NOT a number), takes one sign,
then inf/infinity/nan or a decimal whose underscores stand only between digits ("1_0" is 10.0; "1__0", "1_", "--inf", "+-nan"
raise); int() is the same with digits only; str.strip() is str.isspace() (.NET's whitespace plus \x1c-\x1f, less U+180E).
`VehicleProbe.Input.PyFloat`, `PyNumberAscii`, `PyStrip` and `TryPyInt` now follow it, every case measured against Blender's
Python 3.13.9 (`Tests/VehicleRigPythonArgsTests.cs`, 53 cases; the vehicle probe drill holds the shared parser). (2) The
sail-fold and oar dials (argv 72, 73, 75 and 56-59) are parsed unconditionally between the reduce tags and the dials, so a value
Python cannot parse kills the script there - `Args.FoldDie`, fixtures `fx_d_sailfold_frames`, `fx_d_sailfold_inf`
(OverflowError) and `fx_d_oar_lift` ("1__0"). (3) flagfold= frame counts keep Python's exact int (3e9 prints 3000000000).
(4) `fx_r_sail`'s canvas lay FLAT: glTF is Y-up, and the rotation meant to stand it up laid it down, so the sail's rise and the
fold drop sat on their 0.3 and 0.1 floors; it now stands 4 tall (rise 1.15, drop 0.2875), with a jib that is also a rudder
(banded, keyed apart), a burgee that is sail and flag (banded inside Mesh_Flag), a halyard that is rigging and flag, and an
animated sail part; `fx_r_flagfold`'s flag stands 3 tall (rise 0.75). Plants: the underscore rule (three tests), the fold
dials' death and the sail rise pinned to its floor (the drill). After: 66 of 76 jobs equal through stage 3 (457,837 rows);
1,838 tests.

Critical review of PR #180 (2026-10-16): malformed turretreduce tags exposed error text that did not match Python's
repr(): an apostrophe must select double quotes when possible, and non-printable Unicode spaces and control characters
must be escaped. The C# reduce-tag parser now uses the existing Python repr implementation for these diagnostics,
including the shared Gun and Window paths. Five new unit cases fail before the fix and pass after it; the full script
also reproduces the quote and non-breaking-space mismatches (`fx_x_turret_quote`, `fx_x_turret_space`). Additional native
fixtures exercise Wheel -> Turret -> Gun order, the 95% clamp with two material regions, and exactly 0.5% skipping the
whole turret tier, including its weld. 1,862 unit tests pass. The Turret bone remains the separately deferred stage-three
part d3; reduction is compared before that named decline.
The FULL native run with key rows covers all 24 recipes and 62 fixtures: 72 of 86 jobs equal through stage 3
(454,529 rows), 14 explicitly left by name (12 later stage-three branches, two FBX). All three turret geometry
fixtures equal at stages 1 and 2 before their named stage-three decline.

Critical review of PR #179 (2026-10-16): the shared float parser still used Framework's decimal conversion and Unicode
tables. Against Blender 5.1.2's Python 3.13.9, 3,080 independent decimal/special/Unicode cases found 485 differences:
414 overflow exceptions, 13 rejected digit blocks, and 58 different bit patterns (including signed NaNs). The parser now
rounds an exact decimal rational once to binary64, ties to even, returns infinity on overflow, preserves signed zero and
NaN, and uses Python's Unicode 15.1 decimal blocks. Standalone probe/prep/decimate compilers reference System.Numerics.
Permanent tests pin 1,200 generated decimal results and the numeric character transform for all 0x110000 codepoints to
native Python SHA256 checksums. `fx_r_numeric_pct` proves the geometry consequence: a decimal just above the rounding
boundary above 0.5 must run the BODY weld (24 vertices to 8); Framework rounded it to 0.5 and skipped the tier.
`fx_d_sailfold_overflow` proves 1e309 becomes infinity before int() raises the script's OverflowError, and
`fx_d_unicode_fold` accepts a Kawi digit before the next dial raises ValueError. All three fail against the original PR.
`fx_r_flat_sail` also covers the zero-height sail's 1e-6 clamp, an entirely missing rigging list, and flagfold=| defaults.
Argument variants can remain positive after the fixture editor runs; its Unicode output is explicitly UTF-8.
The corrected parser matches all 3,080 independent cases; 1,854 unit tests pass. The FULL native run with key rows
compares 70 of 80 jobs through stage 3 (454,499 rows): all 56 fixtures and 14 saved recipes equal, eight recipes left
by name for later stage-three branches and two for the FBX importer.

**Step (d), stage 3 of item (5), part d3: the turret, the gun assembly, the trails (2026-10-16).** Against vehicle_rig.py
1657-1850. `_combined_bbox`: each part's world box, `min(c - s/2)` and `max(c + s/2)` over Python floats, the Vectors'
`(mn + mx) / 2.0` and `mx - mn` in float32 - one `Turret` bone at the turret parts' centre, its tail up by `max(0.05, extent *
0.25)` (`find()`: a missing name is the stage 3 exit). The gun assembly is the guns, then the muzzles not already listed (the
TUBE), then the cradles (one `Gun` bone for all of it, on the Turret when there is one). With four or more tube vertices (their
world points by `Matrix @ Vector`, per part in list order and per vertex in index order) the longest extent's axis (the first
on a tie) gives the two ends - `max`/`min` keep the FIRST point of a tie - and the end nearer the body bone's head is the BREECH;
a marked brake pins the muzzle at its point farthest from the breech; the head sits at `breech + (muzzle - breech) * gun_pivot`
in float32, and the script prints the pivot, the gun-local fire origin and, over the WHOLE assembly, the GUNSPAN line (the
breech and muzzle bone-local, and the extent `max - min` of the points' `dot` with the span's normalized direction, in double).
mathutils' rules, from the source: `length` and `dot` sum float32 products in double from the last component; `normalized()`
sums the SQUARES in double (`len_squared_vn`) and multiplies by `1.0f / float(sqrt)`; `cross()` is float32. Under `recoil_dist >
0` with a tube: the bore direction, the slide `|bore| * recoil_dist`, the arc radius `slide / tan(radians(3.0))` (the tangent as
Blender's Python computes it, 0.05240777928304121), the arc axis `bore x Z` (`bore x Y` when that is shorter than 1e-4, a vertical
bore), the pivot `tube centre + normalize(axis x bore) * R`, a `RecoilArm` bone there on the Gun and a `Barrel` bone at the tube's
centre on it carrying the tube and the brake (the cradle stays on Gun). The trail bones: per trail name (`find()`), the arm's
points, fewer than 4 skipped, its longest axis, the end nearer the body bone's head (`<=`) the HINGE, a zero-length arm
skipped, `Trail_%02d` by the name's index (skipped names keep theirs), the tail `max(len * 0.5, 0.05)` down the arm. Measured: 17
of the 24 recipes equal row for row through stage 3 - M114 (recoil, a cradle, two trails), the Wespe (a gun, pivot 0.36) and the
Jagdpanzer (its static tracks rig as body parts since d1's review) new, equal on the first run -; `fx_r_turret` (two turret
parts, a gun on the turret with a brake capping the tube's far end and recoil, a trail arm, a three-vertex trail and a trail of
four coincident vertices, neither boned), `fx_r_cradle_only` (a cradle and no tube: the span from the cradle, recoil on but no
split), `fx_r_vertical` (an upright tube: the arc axis from the Y fallback), `fx_r_missing_turret` / `fx_r_missing_trail` (the
stage 3 exits) equal on the first run. `fx_r_turret`'s first tube put its offset through the node scale, so the brake sat near
the breech, not at the far end its comment claimed - every rule still ran equal, but the fixture now has the geometry its
comment names. The same pass found thirteen more dials Python reads among the names (`float()` of argv 29, 30, 32, 34, 35, 38,
43, 44, 47, `int(float())` of 33, 39, 40, 45): a bad one now dies where Python reads it, in argv order with the names files and
the reduce dials (`fx_d_trail_frames`: int(float("nan")), `fx_d_gun_pivot`: float("x")). Ten plants, one per rule, each caught on
its job (the breech end, the brake's pin, the brake on the tube, the pivot, the gun on the turret, the recoil radius, the vertical
bore's axis fallback, the trail hinge, the trail's four-vertex minimum, the dial death). 63 of 63 fixture jobs and 80
of 87 jobs equal (FULL, 454,850 rows); 1,854 tests.
The source-reading review of d3 found no divergence in its arithmetic, branches, lines, bones or overrides (both breech ends,
both hinge ends, the marked tip, the vertical fallback, recoil with a cradle and the exits all traced), but the NAMES FILES were
not read as Python reads them: `open(path, encoding="utf-8")` iterated by line - universal newlines, a BOM kept as U+FEFF on the
first name (it is neither a space nor a newline), each line `str.strip()`ped (which takes \x1c-\x1f, .NET's Trim() does not) - and
open()'s errors: an empty path ("@" alone) is `FileNotFoundError: ... ''`, a directory `PermissionError: [Errno 13] Permission
denied`, where the C# crashed with ArgumentException / UnauthorizedAccessException (both measured in Blender's Python). A file
that is not UTF-8 dies of a UnicodeDecodeError whose text names the byte's offset in the reader's chunk: not modelled, the job is
left to Blender by name (`Args.Unsupported`, only when nothing earlier in argv died). Fixtures: `fx_r_names_ws` (a line wrapped
in \x1c..\x1f finds its wheel), `fx_r_names_bom` (the BOM stays: the wheel is not found, the exit), `fx_d_names_empty`,
`fx_d_names_dir`, `fx_d_dial_before_names` (a dial dying before a later names file). The review's unexercised d3 branches got
fixtures too: `fx_r_turret` now carries the rock (RootHull under the turret, gun and trail), a turret part also a wheel, the brake
also listed as a gun and a mantlet as gun and cradle (the de-duplication), and its three-vertex trail first (the arm is
Trail_01); `fx_r_spike` (a three-vertex brake and no gun under recoil: fewer than 4 tube points, the defaults);
`fx_r_gunpoint` (a tube of four coincident vertices: no GUNSPAN, a zero bore - and stage 4 then DIED dividing by it,
`DIES:4:`, until the 2026-11-07 fix below); `fx_r_pivot_end` (the pivot at the muzzle under recoil); `fx_r_turret`'s Ring now rings the dome. Two script
defects found on the way, reproduced bit for bit and recorded in the backlog. Plants: the old Trim(), the BOM stripped, the
directory's PermissionError (the drill fails on each target). After: 71 of 71 fixture jobs and 88 of 95 jobs equal
through stage 3 (FULL, 454,970 rows); 1,854 tests.

The d6 oracle (2026-11-06): before the tread rig is ported, the script it would be held to was made sound on the two defects found
sizing the port. `fx_r_tracks_fallback` (live tracks on the wheeled rig; an 8-vertex belt has no link pitch, so the tread takes the
carrier-blend fallback) and `fx_r_tracks_recoil` (the same with a tube under recoil 8 units below the tracks) run all five stages in
Blender and are LEFT by name on the C# side (the tread rig, d6). The fallback made its vertex groups from a set, in Python's
randomized string-hash order (Blender ignores PYTHONHASHSEED): two runs gave the nine groups in two orders. `sorted(_names)` in
`vehicle_rig.py`; the drill now dumps the fixture once more in a Blender run of its own and holds the two dumps equal row for row
(the WORK row, the seal and the work folder's name aside) - with the sort reverted the step fails on the VG rows. The recoil sign
test read the module-level `_tc`, which the track skinning and conveyor loops had rebound to the last track's centre; the arc's
pivot sits R = slide / tan(3 deg) off the bore, so the sign flips once the tracks' centre is more than R off it - the fixture's
tube hangs 8 units below the tracks (R = 5.6), and the old script swung the barrel 0.28 units TOWARD the target, the fixed one
0.28 back (Blender, the exported GLB sampled at the kick frame). The tube centre now travels in `recoil_geom`. No saved recipe
changes: the Jagdpanzer's tracks are static, the Bradley (live tracks, an .fbx) has no recoil, and no Lab golden carries either
line. Review of PR #257 found that reverting the recoil fix still passed the drill because both tracked fixtures are LEFT
before C# compares their actions. The second Blender run now requires both fixtures, checks the nine carrier groups in sorted
order, and imports the exported tracked-recoil GLB to measure the evaluated tube skin and Barrel joint at frames 0, 2 and 16.
Both must move approximately 0.28 units backward along the fixture's X axis and return. Permanent old-centre and no-kick
controls must produce measurable exports that fail this numerical assertion; crashes and missing artifacts fail the drill.
Removing or duplicating either fixture also fails rather than silently skipping the repeat. The port itself stays deferred: re-measured the same day, the Bradley is left at stage 1 by name as a skinned .fbx even
with the native FBX reader (the vehicle import's direct-versus-round-trip leave), so d6 would still turn no recipe equal.

The tread rig, first part (2026-11-16, d6): the carrier-skinned conveyor is modelled, so the tracked fixtures are COMPARED,
not left. What had to exist first: `BlenderSubdivide.cs` (bmesh.ops.subdivide_edges, one cut, grid fill - `BlenderSubdivideTests`
against `blender_subdivide.txt`, what `tools/vehiclerig-drill/blender_subdivide_oracle.py` printed: six meshes, up to three
passes on one BMesh, the whole state after each pass; a census test fails if a branch of the operator is not taken), and
polygons in the stage model (`MeshData.PolyStart`: the MESH row hashes Blender's loop_start / loop_total, so a wrong face
layout fails the row). The vehicle_rig drill holds three fixtures equal at every stage and the GLB byte for byte, and FAILS if
one of them comes back left: `fx_r_tracks_fallback` and `fx_r_tracks_recoil` (the 8-vertex belt: 8 -> 94 vertices, 104 faces of
392 corners) and `fx_r_tracks_roads`, written because the 8-vertex belt reaches only the default wrap bands and two of the nine
groups' regions - a ribbon belt round a sprocket, two road wheels, an idler and a return roller (176 -> 428 vertices; all four
bands measured on eight or more vertices; every one of the nine groups holds vertices). Planted once each: the under-band's
fade factor 0.7 -> 0.6 fails the roads fixture alone at stage 3; a polygon's corner normals replaced by its first corner's
fail the export rows and the bytes of both 8-vertex fixtures. Two readings that cost a run each: `rotation_mode = 'XYZ'` on a
bone still in QUATERNION turns the identity into the Euler (0, -0, 0), and the exporter's pose reset does the same - a
carrier's rotation is never keyed, so the -0 stays in its PB row; and the weights of a vertex need not sum to 1 (the smoothing
normalizes, then drops every share of 0.005 or less). `VehicleRigTreadTests` (7) hold the shape and the named leaves. NOT
modelled, left by name: a tread whose link pitch is found (`stage 3: the tread's link-cell rig (d6: a link pitch was found)`,
the Bradley), rigid links, a tread with no sprocket or idler cluster (the script's own ValueError), and at stage 5 the
inside-out fix, winding flip, the double-sided shell (including role-driven doubling) and the Two-sided pass on or beside
a polygon tread. NOT checked: nothing ran in
Unity or in the game; no saved recipe takes the new path (the Bradley has a link pitch), so the evidence is the fixtures.

The tread rig, second part (2026-11-16, d6): the LINK BONES. A tread whose link pitch is found is cut into cells along a path:
tangent to tangent round the wheels' band circles, arcs sampled every 0.02, resampled to 512 points, pulled onto the tread's own
centre line (the vertices' mean per sample, smoothed over one link each side), cut at the one of 24 phases that crosses the fewest
edges; the cells on a wrap arc and the advance's margin each get a bone, a straight run one shuttle bone, the nine carriers go.
The script makes those bones in a second edit-mode session; an edit bone keeps its head, tail and roll through one, so the C#
builds the rest once with the final bone set (the fixture's 119 BONE rows are the check). Stage 4 sets each link bone's pose
matrix whole on every frame - Translation(P1) @ rotation_difference @ Translation(-P0) @ rest, into the bone's space under its
parent's pose at that frame, read back as location, Euler and scale (no compatible-Euler pass) - and keys location and rotation;
with link bones the ground wheels roll at the belt's advance instead of the drive wheel's rim ratio. `fx_r_tracks_hybrid` (the
rigid fixtures' pitched belts without treadmode: the cell clamp, 55 link bones and 2 shuttle runs per track, 119 bones, 684
fcurves, 3,348 keys) is equal at all five stages, the GLB byte for byte, and the drill fails if it is left. The BRADLEY
(`Bredley_Low`, the one saved recipe with live tracks: 28 link bones and 2 shuttles per track, 79 bones, 396 fcurves, 5,496
keys) is equal at all five stages - measured, at the time, against Blender's glTF ROUND TRIP of the `.fbx`, which the
Bake Tests showed to be the wrong oracle on 2026-12-09 (the direct-import paragraph, "The vehicle_rig drill's `.fbx`
oracle is the direct import", is the current claim). Its file first differed in two images: the metallic-roughness textures the FBX reader
composes from two files' pixels, where Blender's side of this drill carries the PNG its own image writer made (sRGB, gAMA, cHRM,
eXIf, oFFs chunks, another deflate stream). Measured before deciding anything: 0 of 50,331,648 pixel bytes differ in each. So the
vehicle_rig drill now does what the FBX model drill does for a composed image: only a PNG identified as composed by the FBX reader
whose bytes differ from its IMG row is decoded on both sides (Blender's out of its own exported file, whose bytes must hash to the row); with every
pixel equal Blender's bytes stand in, and the rest of the file - the JSON, every other view - is still compared byte for byte.
The `EXPORTS` line counts them (`pixelImages`), a `PIXELS <job>` line names the job. Planted: one bit of one pixel flipped fails
both images by pixel and channel. NOT modelled, left by name: Rigid links (`treadmode=links`), and the stage 5 passes on a
polygon tread. NOT checked: nothing ran in Unity or in the game - the Bradley's C# rig has not been looked at there.

**Wheel centre (2026-11-23, `wheelcentre=area`, PR #314).** Eight fixtures: `fx_r_wheel_centre` (a three-bladed screw whose
box centre lies 0.19 off its shaft; a fan whose 1 x 1 hub is the anchor with one small blade beside it, the blade listed
twice and weighed once; a main rotor of a triangular plate that must keep its hub), `fx_r_wheel_centre_box` (the same model
without the tag: no line, the anchors' box centres), `fx_r_wheel_centre_x` and `_z` (the axle forced: the pivot keeps the box
centre along it), `fx_r_wheel_centre_flat` (a wheel of one zero-area triangle: the `*** WARNING`, the box centre kept); and
three with the tag on LIVE TRACKS, where the four wheels the tread's wrap bones copy (sprocket, idler, first and last road
wheel; all four wheels of the pitched belts) each carry an off-centre shard so the bone leaves its anchor's box centre:
`fx_r_tracks_centre` (the nine carriers), `fx_r_tracks_hybrid_centre` (the conveyor's link bones), `fx_links_centre` (rigid
links). The drill requires all eight equal through the export and the C#'s own note of the branch. It states parity only -
that the port repeats the script. That the bone lands ON the shaft is held by `Tests/VehicleRigWheelCentreTests.cs` (the C#
stages on a screw of 2, 3, 4, 5 and 7 blades); `WheelCentreTests` in `Tests/test_vehicle_rig_math.py` holds the script's
helper (its centroid). The Blender drill executes the bone block. A separate batch-mode Unity check loaded the saved
Hunley recipe with `wheelCentre: 1` through `VehicleLabWindow.GenerateHeadless`. The window and recipe reader produced
the same arguments, and the C# export reported (0.005, 6.006, 0.312) in the status box.

The concave-face cases use an L-shaped polygon with an area centroid of (1.5, 0, 1) in the wheel's plane. Both
winding orders give that centroid. The original triangle fan gave (1.75, 0, 1.167) by counting area in the notch.
A native Blender rig of a `.blend` containing the L-shaped wheel exported at the corrected pivot.

**The Sail and Rudder rows' 2-sided box (2026-12-18, `saildouble=off` / `rudderdouble=off`).** Eight fixtures.
Five are stage 5's role model again (a hull, a Flip part, a canvas, a flag, a rudder, a Preserve part, rigging on the
Sail bone, oars): `fx_f_sail_single` (the canvas left; the flag and the rudder doubled), `fx_f_rudder_single` (the rudder
left), `fx_f_both_single` (both left; the flag alone doubled), `fx_f_global_single` (both left under the Double-sided
switch, which still doubles the hull, the Flip part, the flag and the rigging on the Sail bone) and `fx_f_alone_single`
(a hull, a canvas and a rudder: nothing left to double, so no inset is measured and no "made two-sided" line printed).
`fx_e2_sail_curl_single` is the curled sail with the box unticked (the fold chain on a canvas that is not doubled).
`fx_r_sail_single` and `fx_r_sail_rudder_single` are `fx_r_sail` under each tag; its jib is listed as sail and as rudder,
a rudder's own mesh that under the fold carries the groups of the bands it hangs in (here SailF2 and SailF3; the lowest
band is the one named `Sail`), so the Rudder box decides it. The drill requires
all eight equal through the export, the C#'s own note of the branch and Blender's `VEHICLE not doubled:` line in the
census (stage 5's notes join the census since this change). It states parity only. What a correct run doubles is held
from the input: `RoleDoublingTests` in `Tests/test_vehicle_rig_math.py` runs the script's own rule on twelve mesh shapes
under the four settings (with both roles doubling it must equal the one line every recipe ran before), and
`Tests/VehicleRigInProcessTests.cs` generates a sail and a rudder of ONE triangle through the C# stages, so the written
file's triangle count is the layer count: 2 doubled, 1 with the role's tag, 1 with the tag under the Double-sided
switch, 2 under the other role's tag. `Tests/VehicleRigArgsTests.cs` holds the tags on the argument line, the recipe
keys, the window's save, load, reset and argument filling and the rule that a Rudder with its box unticked is no rig
work on its own; `Tests/VehicleLabRulesTests.cs` the refusal of a project script older than the tags;
`tools/vehiclerig-drill/UnityVehicleGenerateTests.cs` (`RoleDoubling`) the window in batch Unity: Generate with both
boxes unticked and with neither key, the boxes saved, loaded, cleared by a recipe without them and by New model, and
Verify's wording and projected vertices with the global Double-sided switch on and off.
`Tests/VehicleRigTreadTests.cs` covers native export of a polygon rudder with its box unticked in either global setting.
The C# backend still defers a polygon mesh to Blender if it needs the role's own shell with the global switch off.
The real-data figures are in the [Vehicle Lab quickstart](Vehicle-Lab-Quickstart.md#sails-and-rudders-that-are-two-sided-already).
Twenty-four planted defects in the original implementation
each failed its named test: the script's rule ignoring either switch, doubling the rigging on the Sail bone or dropping the
flags with the sails, the Double-sided switch doubling an unticked role (script and C#), a tag read for the other role
(script, C#, the argument line, the recipe reader), the C# ignoring the tag or its role pass ignoring the switches, the
role line's wording and the line of the meshes left, the tag on the fast path, an absent key read as unticked, the
Rudder's rig-work rule in both directions and at the window's gate, the window's load and reset, Verify's projection,
and the old-script refusal accepting one tag or never firing.

**A back side on its front's own positions under the unticked box (2026-12-18, the review of PR #387).** A reviewer's
probe on the C# backend: a cloth of 72 triangles a side whose back lies exactly on its front ships 144 triangles
unticked at dial 0, and 70 at a dial of 1 % - the weld tier's weld merges the two sides and one of two faces on the
same vertices is dropped; ticked, the doubling gives the back again. With the box unticked, the Sail and Rudder tiers
track faces with identical corner positions across the weld. Generate warns after the tier summary when the weld removes
one of those faces. The ten `fx_f_twin_*` fixtures cover positive and negative dials, dial 0, the ticked box, a rudder,
shared vertices, separate skins and different materials. The material-and-sliver fixture checks that the positive dial
can collapse a nearby sliver without warning about the intact two-sided cloth. The drill requires byte-identical exports
and four warnings on each backend. `fx_f_sail_flag_single` checks that a flag also listed as a sail still doubles, even
when its vertices all use a lower Sail fold band. The join key identifies flags and banners independently of those weights.
`Tests/VehicleRigInProcessTests.cs` checks the warning and exported triangle counts for both dial directions, including
the different-material case with and without a collapsing sliver. The user's galleon, rebuilt with the
change, prints no warning and exports the same counts. The same round added, in batch Unity (`RoleDoubling`): a lone
rudder shuts the gate with its box unticked and opens it ticked (two fixtures under `recipes_gate`, no stage job), and an
project script needs the doubling tags for an unticked role and the weld warning when that role has an active dial. The second reviewer ran 129 jobs of their own on both backends at the PR's reviewed head (tags with
negative and positive dials, the fold with Double-sided and the inside-out fix, a rudder or sail also Preserve, Two-sided
or Flip, a second merged model, polygon tread parts, direct FBX quads, tag spellings, the fast path, and the branch
script against master's with no tag): 123 equal in bytes and lines, 5 the C#'s named fallback, 1 a C# exception on an
FBX polygon part at a negative dial that is the same with the boxes ticked (handed to Blender; not this change). Left
as they are, hand-listed inputs only (the Lab gives a part one role): a rudder that the `twosided=` file lists too is
neither doubled nor seen by the Two-sided pass under `rudderdouble=off`, and the `VEHICLE not doubled` line names every
tag present, also one whose role has no part. Only the exact value `off` switches a doubling off, as the other tags
read theirs. Not covered: the box drawn and clicked (no test draws the window); a back side on the front's own vertices
gets no warning (nothing is welded, so nothing is counted).

**Wheel parts (2026-12-14, `wheelgroup=part`).** Eight fixtures, five on one model: two axles, each one part 1.8 long and 0.52
thick (the rear 1.81, so it sorts first), their centres 1.0 apart - inside 3/4 of the rear's largest extent, so by distance
both go to one hub -, a tire with a bolt in its reach, and the rear axle listed twice. `fx_r_wheel_group` (the tag, the axle
forced to X: a wheel per part, the doubled name still one wheel, the bolt a wheel of its own), `fx_r_wheel_group_off` (the
same model without the tag: the axles on one hub, the bolt on its tire's, no line), `fx_r_wheel_group_auto` (the tag on
the Auto axle: every diameter the part's largest extent), `fx_r_wheel_group_len` (the front axle 1.2 long: under the tag
with the axle forced a diameter is read ACROSS the axle, so both axles are 0.52 wheels), `fx_r_wheel_group_centre` (the tag
beside `wheelcentre=area`, the bolt a Secondary wheel), `fx_r_wheel_group_z` (the axle forced to Z: a post 2.0 tall beside
a disc 0.5 across, which takes the first bone), `fx_r_tracks_wheel_group` (the tag on live tracks, the conveyor, with the
axle forced to Y and Secondary wheels: every lug a wheel of its own) and `fx_links_wheel_group` (rigid links at the
wheels' pace with a return roller 0.4 long and 0.24 across). The drill requires all eight equal through the export, the
C#'s own notes of both branches (every part its own wheel; a diameter across the forced axle smaller than the largest
extent) and Blender's line in the census. It states parity only - that the port repeats the script. That
the wheels come out right is held from the input: `WheelGroupTests` in `Tests/test_vehicle_rig_math.py` runs the script's
own lines from the parts' boxes to the hubs (the two axles by distance and under the tag, the saved recipe's shaft cut
lengthwise that distance must keep together, a part listed twice, parts far apart, no wheel, and the diameter: across each
forced axis under the tag - on parts longest ALONG that axis, their two other extents unequal and in both orders -, the
largest extent on Auto and without it), and `Tests/VehicleRigWheelGroupTests.cs` runs the C# stages on the ram in small,
a wheel in shards, far parts, a post beside a disc under each forced axis (the larger wheel across the axle is the first
bone; without the tag the post is) and a cart whose two axles differ in length (through stage 4: equal wheels are given
no scaled speed), and reads the bones' heads, tails, axes and mesh sizes. The two classes do not
hold the same list of shapes: the cut shaft is in the script's tests only, the wheel in shards in the C#'s only.
`Tests/VehicleRigArgsTests.cs` holds the tag on the argument line and the recipe field, `Tests/VehicleLabRulesTests.cs`
the refusal of a project script older than the tag, or with the tag and without the diameter across a forced axle. Twenty-two planted defects each failed a test: the tag ignored, a
doubled name made two wheels, the line printed without a wheel (each in the script and in the port); the tag read
case-insensitively, sent on the fast path, turned on by an unknown recipe value, sent instead of `wheelcentre=area`; the
reach by distance narrowed; the diameter read as the largest extent under the tag, read across the axle without the tag
(script and port; the port's by the by-distance test, not the one predicted), taken along the forced axle; the bone's
length following the diameter; the refusal never firing; and, after the second review, the port reading the wrong pair of
axes under a forced Y and under a forced Z, the script the wrong pair under Y, and the refusal accepting the first
version of the script. On a copy of the reported model (a battering ram, three fused parts) the C# route gave, by
distance, the byte-identical file the Lab had written and a wheel mesh whose centre travels 103.7 over the clip; under
the tag two wheel bones whose meshes travel 0.04 and 0.06 (measured in Blender on the exported GLB). The window itself
runs in batch Unity (`WheelGrouping` in `tools/vehiclerig-drill/UnityVehicleGenerateTests.cs`, in the `RunChecks` and
`Run` modes of `tools/vehiclerig_unity_generate_drill.sh`; nine rows): `GenerateHeadless` on the fixture with the setting
(four wheels, the script's line) and without it (two), which also holds the window's argument line to the recipe
reader's; the setting loaded from a recipe, saved by `BuildRecipe`, kept through a reload, cleared by a recipe without
it and by New model; and Verify's report under both settings. The fixture's probe boxes let it check both the
wheel counts and the diameters: the doubled name counts once, and the reported diameter uses the forced axis
in per-part mode. The owner then set the dropdown on the reported model in the Lab, generated,
baked, and saw the wheels turn in place in the Animation Lab's preview of the baked clip (2026-12-14) - on the first
version of the change, before the diameter across a forced axle; on that model the two differ only in which axle is
Wheel_00. NOT checked: nothing was seen in the game.

Review of PR #291 (2026-11-17): composition provenance follows both source imports through material gathering, including an FBX
merged into a GLB job. Ordinary source PNGs still require identical bytes; the job's filename does not grant a pixel-only exception.
Five regression cases cover source-byte preservation, alternate composition encodings, a merged FBX, one changed pixel channel,
and an oracle image that does not hash to its evidence row. The source-byte and merged-FBX cases fail the original comparison.

The tread rig, third part (2026-11-16, d6): RIGID LINKS. The five fixtures of `recipes_rigid` were a Blender-only check
(`blender_rigid_tread_check.py`, which stays); they now also run through the stage comparison, the two that are the script's
own errors under keys naming the stage (`DIES:3:fx_links_full`, `DIES:5:fx_links_fallback`). Held: `fx_links`, `fx_links_dense`
and `fx_links_tight` equal at every stage, the GLB byte for byte (fx_links: 125 bones, 852 fcurves, 528,384 keys under
VEHICLERIG_KEYS=1 over a 628-frame circuit); `fx_links_full` dies in stage 3 with the script's exception and every line printed
before it (the VEHICLE ERROR last); `fx_links_fallback` (one pitched belt, one 8-vertex belt that keeps its nine carriers)
runs four stages equal and dies in stage 5 on the bone wall. The drill's stage 3 and stage 5 blocks did not know a death (only
stages 1, 2 and 4 did): both now compare the exception text and the stop's lines, and the drill script requires the two death
lines and the three equal exports by name. What is modelled: the budget ((126 - every bone + the carriers) // tracks), the
merged-links warning, the source link (most faces, chord one cell long, lowest), `bmesh.ops.duplicate` on a face list (faces
in mesh order; per face its vertices, then its edges, then the face - `DuplicateFaces`), each copy's vertices laid into its
cell's frame, the original vertices deleted, `custom_normal` removed; the clip stretched to frames x circuit cycles; per frame
the chord's angle (atan2 of the float32 chord, in double) about Y between the two chord middles, the pose read back as a
quaternion and negated when it flips against the frame before. Two readings: the exporter's pose reset leaves a QUATERNION
bone's Euler alone (a rigid link was set to XYZ once, so its (0, -0, 0) survives - the reset used to zero it), and evaluating
every curve at every frame of a long circuit costs the square of the clip (2 min 15 s for a 2,000-frame unit test; 2 s with
the evaluation limited to the links' parent chain - the fixtures stayed equal). `VehicleRigTreadTests` (9). NOT checked:
nothing ran in Unity or in the game; the time a rigid-links Generate takes in the Lab is not measured.

Review of PR #292 (2026-11-17): Generate's cancellation/deadline callback now reaches tread path fitting, rigid-link instancing
and duplication, and each frame of the link animation circuit. Stage boundaries alone let those loops continue after a cancel
or the five-minute limit. Six regression cases cover cancellation and deadlines after subdivision, during a circuit, and through
the Generate wrapper, which preserves the previous output without temporary files or a Blender fallback. The four stage-level
cases fail without the polls. Uninterrupted results remain held to Blender by the stage and export comparisons above.

The tread rig, fourth part (2026-11-16, d6): the FINISHING PASSES on a tread mesh of polygons. `FaceNormalsAny` is
BM_face_calc_normal's three cases (normal_tri_v3; normal_quad_v3, the cross of the diagonals; Newell's sum from the last corner for
a larger face); the doubling's face copy keeps every corner (it built triangles: the first run gave 704 corners for Blender's
784); the inside-out fix's face centre is the corners' sum times 1.0f / len; the Two-sided scene takes a polygon mesh's loop
triangles (`FbxModel.Tessellate`) and one twin entry per polygon whose corners make at most three distinct positions (a face of
more can equal no triangle's set). Fixtures, each equal at every stage and byte-identical, and required by name in the drill:
`fx_r_tracks_double` (the shell: 94 -> 188 vertices on the belt), `fx_r_tracks_roads_double` (both passes on the ribbon belt of
n-gons: 428 -> 856), `fx_r_tracks_insideout` (0 islands reversed), `fx_r_tracks_inverted` (the belt wound inside-out: 1 island
reversed - written because the first two never reversed one) and `fx_r_tracks_twosided` (a sheet beside the tread: 2 faces
doubled). Left by name: a part that is both a live tread and Two-sided (`stage 5: the Two-sided pass on a mesh of polygons (a
subdivided tread, or a direct FBX import's part)` since 2026-12-09), a polygon tread marked Flip, and a polygon tread requesting a shell for its Sail/Flag/Rudder role with global
Double-sided off. A tread without a sprocket or idler cluster also remains a named fallback. NOT checked: nothing ran in Unity
or in the game.

Review of PR #293 (2026-11-18): the inside-out and double-sided finishing passes now poll Generate's cancellation/deadline
callback during mesh conversion, normal calculation, island traversal, face copying and shell displacement. The original
implementation never polled on these newly supported polygon paths. Four polygon regression cases fail that implementation;
four wrapper cases also check that an interruption preserves the previous output, leaves no temporary file, and does not
report completion or select Blender after a deadline. Capability and changelog limits now include the Flip and role-shell
fallbacks retained in the code, rather than claiming that Two-sided on a tread is the only case left.

The source-skeleton fast path (2026-11-16, rigfast): `BlenderVehicleRig.Fast.cs`. The script runs it inside what the drill calls
stage 1 and exits 0 after its own export, so a FAST job has no stage rows: the drill holds its exit, every VEHICLE line (the
DONE line's output path normalized) and the exported file through `GlbRowsCompare` - rows and bytes -, and the in-process
wrapper's file and lines. Fixtures: `fx_fast_wall_126` and `fx_fast_wall_127` (one bone spun -Z; the second prints the bone-wall
warning) - both were left by name until now -, `fx_fast_two_x` (two bones, the axis forced to X, +90 degrees), and three
refusals under EXIT:1 keys on FAST lines (`fx_x_fast_bone`: a spin bone the skeleton has not, with the bone list;
`fx_x_fast_flip`; `fx_x_fast_second`: a second model). The drill script counts a FAST line with an EXIT: key as a stop, not as
a fast run, and requires all six by name. The source's own clip is exported beside the new one (the fixture's source has an
action called Spin already, so the new one is Spin.001). Planted: the Euler written to the next axis fails the channel rows and
the bytes of all three exports. `VehicleRigFastPathTests` (8) hold the refusals' lines and their order on a model without a
skeleton. NOT covered: the Ehrhardt (the one saved fast-path recipe) is a skinned FBX and is left at the vehicle import by
name, as before; nothing ran in Unity or in the game.

Review of PR #294 (2026-11-18): `rigfast` only warns when a `parttx=` tag is present; it never calls the mesh path's placement
reader. The C# argument parser now preserves that presence without opening the unused file. Four unit regressions cover
missing files, directories, locked files and an empty path, all of which threw before the fast path could print its own
warning/refusal. A control keeps placement-file loading on the mesh path. The required positive fixture
`fx_fast_missing_placement` completes rigfast with `parttx=@<missing file>` and compares every line and the full exported GLB
against Blender, including the Generate wrapper; this makes four required fast-path exports and three required refusals.

The gun's recoil defects (2026-11-07): the recoil-side entries open since October, fixed in `vehicle_rig.py` and in the C#
port in the same PR so the parity drill holds each fix (the fixtures are TAKEN by the port, unlike the tread's). (1) The arc's
bore came from `gun_axis` (trunnion -> muzzle): at a pivot of 1.0 the trunnion is the muzzle and the difference is a float32
residue - +Y on `fx_r_pivot_end`, exactly zero on the Wespe's coordinates (the arm then sat on the Barrel with no arc). Now
from `gun_bore` (breech -> muzzle); the port's `boreD` the same. (2) A tube whose marked points coincide (`fx_r_gunpoint`)
gave a zero span, a zero radius and a `ZeroDivisionError` in stage 4; the script now says `VEHICLE RECOIL *** WARNING: the
tube's breech and muzzle coincide (a zero span)` in stage 3 and makes no arm and no Recoil clip; the fixture moved from the exit
set to the ordinary recipes and completes. (3) The breech clearance searched `"Mesh_" + recoil_bone` (`Mesh_RecoilArm`) while
the tube rides Barrel as `Mesh_Barrel`, so no rig ever printed one - and had it found the mesh, `_trun` was bound only when the
deploy block elevated the gun (a NameError otherwise) and the rotation it applied to world points was the pose bone's
quaternion, which lives in the bone's frame. Now the Barrel mesh, `_trun = gun_axis[0]` (the Gun bone's head, the lift's centre)
and `deployed_world["Gun"]`, the same lift as `Quaternion(_ax, angle)` about the world axis the deploy block already computes.
The port models the block in float32 as mathutils computes it: `(world @ co) - trun + back`, rotated by the world quaternion,
`+ trun`, the lowest z against the lowest static vertex, the difference and its `%.2f` in double. Two unit cases hold it to
numbers derived from the fixture's input: a 4-unit tube at z -0.1..0.1 over a floor at -1 with a 0.25 stroke along the bore
prints `0.90 above the model's lowest static point (Z -1.00)`; the trunnion at the breech, 45 degrees of lift and a 0.75 stroke
put the breech corner (the trunnion is the breech VERTEX, at z -0.1) 3 sin45 lower, at z -2.22, `1.22 BELOW` (the new `fx_r_recoil_buried` takes that branch in the
drill, with three e3 fixtures at 45 degrees; the other recoil fixtures take the clearance line). The initial drill alone with live
Blender: PASS, 152 of 165 jobs equal (13 left by name), 8 jobs with the clearance line and 4 with the warning; the plant (the
port's bore from `gunAxis` again) fails on `fx_r_pivot_end`. 2,517 unit tests. Saved recipes: the M114 is the only one with
recoil on a tube (pivot 0.25, 45 degrees of lift, a 0.15 stroke): its bore is now the breech->muzzle direction instead of
trunnion->muzzle, the same line, so its arm and Recoil keys move by a float32 rounding of that direction (measured by the plant: the
arm's pivot z -1.00974929 -> -1.00974917, one ulp, and the same on `fx_r_turret` and `fx_e3_offaxis`; not re-checked in game), and its bake now prints the clearance the Editor-Tools walkthrough once measured by eye.

Review of PR #258 also reproduced reversed deploy elevation at a muzzle pivot: fixing only the recoil arc left the lift
plane and sign derived from the collapsed trunnion-to-muzzle vector. Blender and C# now use the full bore for Deploy too,
keeping the trunnion as the rotation centre. Six unit cases require the bore's vertical component to equal sin(elevation)
at pivots 0, 0.5 and 1 for +45 and -45 degrees (both muzzle-pivot cases failed before the fix). For the 4-unit tube and
1-unit stroke at pivot 1, +45 correctly warns at Z -3.64, 2.64 below the floor; -45 reports 1.61 clearance. The two new
`fx_r_pivot_end_raise` / `fx_r_pivot_end_lower` fixtures hold both directions to Blender through export.

Critical review of PR #181 (2026-10-17): the strict names reader's exception handling covered positional arguments but
not names inside defaultreduce/shroudreduce/windowreduce tags. Directories and non-UTF-8 files could escape as CLR
exceptions, even when Python had already stopped at an earlier dial or tag. Both paths now use the same error
classification; reduce tags print str(exception) as the script does, unsupported decoding leaves a named fallback,
and later tagged files are not opened after an earlier error. Six unit cases and seven native fixtures reproduce
the original failures, including the first-error precedence. The native cases also exposed that VehicleRigDrill
rejected Args.Unsupported itself: it now accepts that exact parser-produced reason, while retaining rejection of
unexpected stage-one declines. Positional UnicodeDecodeError and a tag's caught decode error are both exercised.
All 1,860 unit tests pass. An independent 64-scene sweep of rotated guns and trails, varied sizes and pivots,
turrets, cradles, recoil, and wave rock matches Blender through stage 3.
The FULL recipe/fixture run with key rows compares 93 of 102 jobs through stage 3 (454,974 rows): 17 saved recipes
and 76 fixtures equal, five recipes left for later stage-three branches, two FBX sources, and two names-file
decoding cases explicitly left to Blender. The new directory and error-precedence fixtures compare exactly.

**Step (d), stage 3 of item (5), part d4: the rotors (2026-10-17).** Against vehicle_rig.py 1545-1608 and the cluster bone loop.
Each non-empty group (the main rotors, then the tail rotors) is ONE cluster appended after the wheel clusters, its bone named on
from theirs (`Wheel_%02d`). The pivot: per name `find()` (a missing one is the stage 3 exit), the parts' world boxes, their
centres summed in float32 from zero and times `1.0f / len` (mathutils' Vector division). MAIN: the hub is the part whose centre
lies nearest that mean (`min` keeps the first of a tie), the pivot its box centre, the axle its vertices' least-variance direction:
`np.cov` of the points through `matrix_world` minus their mean, `np.linalg.eigh`, the first eigenvector's components as float32,
`normalized()`. Blender's numpy 2.3.4 has no external BLAS: `cov` is a sequential mean, a sequential `average`, `X -= avg`, a
sequential `dot` and `* (1 / (n - 1))`; `eigh` is lapack_lite's DSYEVD('V', 'L'), which for a 3x3 runs DSYTD2, DSTEQR (implicit
QL/QR, its selection sort) and DORM2R - ported line for line in `editor/BlenderNumpy.cs` (f2c LAPACK 3.2.2, the old DNRM2's
scale/ssq) and matched bit for bit, covariance, eigenvalues, eigenvectors and axle, on 3,000 Blender-numpy clouds of ten shapes
(random boxes, flat and banded discs, the same turned, blade strips, near lines, axis boxes, centimetre models, tiny clouds)
under .NET and Unity's Mono; ten of them pin it in `Tests/BlenderNumpyTests.cs`. Branches it does not port (DSYEVD's, DLARFG's
or DLARTG's rescaling of a tiny or huge entry, DSTEQR's non-convergence, a covariance of fewer than two points or a non-finite
one) leave the job to Blender by name; no recipe or fixture reaches them. TAIL: the pivot is the mean, the axle 90 degrees about
the vertical from the boom - `(0, 0, 1) x (model centre - mean)` flattened to horizontal, the model centre the mean of every mesh's
box centre - or (0, 1, 0) when that is shorter than 1e-6. `axis_arg` (argv[6], the wheels' override) forces the main axle,
`tail_axis_arg` (argv[28].upper() when not blank) the tail's; a forced main axle skips the eigh (the script computes it and
discards it, catching any failure). The tail trim (argv[29], [30]) when either exceeds 1e-6: `Vector.rotate(Quaternion((0, 0, 1),
radians(yaw)))` - `angle_wrap_rad` in float32, `normalize_qt_qt`, `quat_to_mat3`, `mul_m3_v3` -, then the pitch about `(0, 0, 1) x
axle` when that is longer than 1e-6, then `normalize()`. The bones: the main rotor's tail along `ax * -1.0 * max(0.05, extent *
0.25)`; the tail fan's along the in-disc direction nearest up (`(0, 0, 1) - ax * ax.z`, or `(0, 1, 0) - ax * ax.y` below 1e-3,
normalized) with `align_roll(ax x that)` - `ED_armature_ebone_roll_to_vector`, the importer's port. Two VEHICLE lines per group,
the second with the axle as Python's `repr` of a tuple. Measured: 20 of the 24 recipes equal row for row through stage 3 - Bell
(the main axle forced Z), RAH-66 (the hub's eigh axle, an eight-part tail) and the Ilya Muromets (a tail rotor, a preserve part)
new, equal on the first run. Fixtures for the branches no recipe takes: `fx_r_rotor` (a tilted 16-sided mast hub with an action
- transform_apply bakes the action's first key and leaves the world at the identity -, two blades, the hub also a wheel and a
blade also a turret part, a three-part tail trimmed yaw 12.5 / pitch -7.25, the wave rock), `fx_r_rotor_forced` (the main forced
X beside a wheel, the tail forced Z: the in-disc fallback to +Y, the yaw leaving Z as it is and no pitch axis),
`fx_r_rotor_centred` (two unit-cube blades tied on their distance - the first is the hub, three equal eigenvalues - and a tail
above the model's centre: the (0, 1, 0) axle), `fx_r_missing_rotor` (the stage 3 exit) and the argument variant
`fx_r_tail_args` (the tail axis "x", the trim yaw "-inf" and pitch "nan": a NaN axle that `normalize()` zeroes, `align_roll` on a
zero vector) - all equal on the first run. Thirty plants: 27 caught on their jobs; `matrix_world @ v.co` replaced by the
bare vertex is equivalent (every mesh's world is the identity after transform_apply, the animated mast's too); dropping
`X -= avg` and dividing by n instead of n - 1 move only bits the axle's float32 hides, and the unit test catches both, with a
descending eigen sort and a dropped DLARTG sign fix. 87 of 89 fixture jobs and 107 of 113 jobs equal through stage 3 (FULL,
455,358 rows; left by name: the two oar recipes, the two FBX sources, the two non-UTF-8 names files); 1,885 tests. Next: (d) part d5,
the oars.
The source-reading review of d4 traced every operation against the script and Blender's C sources and found no divergence (the
plain wheels' path byte-identical, the forced main axle's skipped eigh equivalent). Its gaps: the hub chosen after a part listed
before it was reached only by RAH-66 - `fx_r_rotor` now lists a blade first -; no tail-only rig - `fx_r_tail_only` -; and the main
hub of fewer than two vertices was declined although the script handles it: Blender's numpy (measured) gives an all-NaN covariance
for one point, `eigh` raises LinAlgError (DSTEQR never converges) and the script's `except` takes the axis of least spread of the
parts' centres - `sum((c[i] - mean[i]) ** 2)` in Python floats (`**` is the C runtime's `pow`, now `BlenderTrig.Pow`), `min` over
range(3) keeping the first of a tie - with axle_src "least-spread (numpy missing)". Ported, with `fx_r_rotor_point` (a POINTS
primitive of one vertex as the hub, listed second, strictly nearest the mean) equal; two plants on it caught (the most spread
instead of the least, the first listed part as the hub). A unit test pins Eigh3 on a zero matrix (the identity, as numpy returns
it) and its decline on NaN; the scaling guards are documented unreachable from float32 coordinates. After: 89 of 91 fixture jobs
and 109 of 115 jobs equal through stage 3 (FULL, 455,410 rows); 1,886 tests.

**Step (d), stage 3 of item (5), part d5: the oars (2026-10-17).** Against vehicle_rig.py 2033-2230 (the bones), 2244-2256 (the
skinning) and 2877 (the join key). The oar parts (find_opt: a missing one is a WARN; a name listed twice is two entries, its islands
twice) are split into connected islands as `_oar_islands` walks them: `bmesh.from_mesh` (the edges created in mesh order, each
appended to both vertices' disk cycles), then per vertex in index order a depth-first walk - a stack popped from its end, each
vertex's `link_edges` in disk order from v->e -, the island's points `matrix_world @ co` and their float32 mean. The recovery
tolerances are fractions of the oar points' diagonal (`math.sqrt(sum(... ** 2))`: UCRT `pow`, a compensated sum): merge eps
0.00786, min span 0.01387, the beam centre the y midpoint. Per bank (+1 first; an island's side by its centre's y against the
centre, `>=`): the pole direction is the span-weighted sum of each long-enough island's PC1 (`_oar_pc1`: the float32 mean, the
scatter in Python floats, 40 rounds of the power iteration from (1, 0.3, 0.1) - each row a compensated sum into a float32 Vector,
a zero length stops it, so a point of no scatter returns (1, 0.3, 0.1) unnormalized), each signed to the first; a bank whose sum is
shorter than 1e-6 is skipped (its islands' vertices end in no group). The rake line uses `math.atan2` (UCRT) and `degrees`. The
islands' centres are projected on the plane across the direction (`e1 = dp x (0, 0, 1)` or `x (1, 0, 0)` past |z| 0.9) and joined
single-linkage: a grid of `int(u / eps)` cells (toward zero), the 3x3 neighbourhood, `j > i` within eps by `math.hypot` - CPython
3.13's own `vector_norm` (the larger's exponent scaled out, exact squares, Neumaier sums, one differential correction), not
`sqrt(a * a + b * b)` -, union-find with path halving (`parent[ra] = rb`), the clusters in the order of their first member. Per
cluster an `Oar_%03d` bone: every vertex of its islands skinned to it (oar_skin's insertion order makes the group order); under
`abs(roll) > 0.01` the whole oar turned about its outboard PC1 by the roll signed per bank (`Quaternion(axis, angle)` and `mul_qt_v3`)
and written back through `matrix_world.inverted()` (the adjugate) - the island lists are shared, so a part listed twice turns twice -;
the oarlock at the dialled beam distance on the oar's outboard axis (or, for an oar parallel to the hull, the vertex nearest it);
under a length off 100 the oar stretched along its axis about the oarlock; the tail `0.6` down the axis. Then the pivots line
(its mean a compensated sum) and the recovered line. CPython 3.12+'s `sum()` of floats is NOT a sequential sum: from the int start
0 the first float is taken exactly and every later one by Neumaier's compensated addition, the compensation added once at the end
(`[1.0, 1e-16, 1e-16]` gives 1.0000000000000002); `BlenderVehicleRig.PySum` ports it, and d4's least-spread rotor fallback uses it
too. Measured: 22 of the 24 recipes equal row for row through stage 3 - the Khelandion (three parts, 96 oars, roll 90, length 120)
and the Triconter (41 parts, 32 oars, roll 35, pivot 0) new, equal on the first run. Fixtures: `fx_r_oars` (two parts, raked oars
of pole, blade and oarlock ring - three islands each - and one raked the other way, a missing name, a part also a wheel),
`fx_r_oars_roll` (one part on both banks listed twice, roll 25, pivot 60, length 150; its node 1e-7 off the identity, which stage 1
still turns into an identity world), `fx_r_oars_odd` (exactly vertical oars - dyadic sizes make the float32 mean and so the PC1
exact -, the other bank only rings: skipped, its vertices in no group; the pivot and length dials clamped), `fx_r_oars_ghost` (no
oar found), `fx_r_oars_split` (shafts and blades in two parts - every cluster spans both -, a one-vertex island, ring stubs placed
in eps units against the grid: one in the next cell but farther than eps, one merged across the following cell boundary),
`fx_r_oars_args` ("nan" roll and pivot, "inf" length) and `fx_r_oars_inf` (an infinite roll: NaN geometry, Blender dies in stage
4 - DIES:4: -, left at stage 3 by name because which NaN, its sign bit, follows each compiler's operand order). Thirty-four plants:
32 caught on their jobs (the infinite roll's decline among them); the union direction is equivalent (the clusters come out in the
order of their first member either way); a sequential sum is below the drill (the unit test catches it: its 20 random cases are lists
where the two differ). `Tests/VehicleRigOarTests.cs` pins `math.hypot` (24 random pairs where it differs from the naive root, plus
zeros, subnormals, a huge pair, infinity beside NaN) and `sum()` (20 random lists, negative zeros, infinities, an overflow, NaN), as
Blender's Python computes them. 117 of 122 jobs equal through stage 3 (FULL, 456,386 rows; 1,945 tests; left by name: the infinite roll, the two FBX sources,
the two non-UTF-8 names files). Next: (d) part d6, the tread rig.

**The oars follow the hull's length axis (2026-12-23, the Galliot: "the oars start to fly in the air").** The oar block read Y as
the beam, in the script and in its port alike, so the two agreed bit for bit on a wrong rig: no parity drill can see a defect both
sides share, and every oar fixture and both oar recipes had their hull along X. The beam is now the horizontal axis across
`_hull_length_axis` (the rock's rule, one function for both; C# `HullLengthAxis`): the dial when it names X or Y, else the longer
horizontal extent, for the oars over the parts that are not oars. Held three ways.
*Against the old code as oracle:* on a copy of the Galliot's file (the saved recipe with group O marked Oar) the new rig equals the
old code's rig of the same model turned to X first (Yaw -90), turned back - 22 oars each side of the comparison, every oarlock
within 0.000002, every oar's axis within 0.000001 at each of the 25 keys (read from the two exported GLBs by a one-off script
outside the repo - the model is the user's, so this measurement is not in the gate; `oar_twins.py` below is its kept form); the old
code on the model as imported gives 44 bones of 44 to 3,765 vertices with oarlocks up to 389 from the ship, the new one 22 bones of
1,986 to 2,024 vertices, each 4.14 long and 0.08 thick. *Against Blender:* the Galliot's own job through `vehicle_rig.py` and through
the C# with the drill's dump script and comparator (the gate's sample leaves the recipe out, its source being over 40 MB): 5 stages
equal, 469 rows, the exported GLB byte for byte (also a one-off: the Galliot is not in the gate). *By fixtures*, each the twin of
an earlier one turned a quarter turn (`quarter_turn`: a swap and a negation, so every coordinate keeps its bits). The claim "the
turned rig is the twin's rig turned" is measured in the drill, on Blender's exported GLBs, by `tools/vehiclerig-drill/oar_twins.py`
(every Oar_ joint's place, its axis at rest and at each of the 25 keys; a bijection by nearest place; equal key times; tolerance
0.00001; and the same pair UNTURNED must be over 0.1 apart, so a pair the turn does not move cannot pass). Six pairs, 56 joints,
1,400 keyed axes, worst distance 0.00000086: `fx_r_oars_yhull` against `fx_r_oars` (15 bones, four of them lone oarlock rings; the
X fixture also marks one bank a wheel, the oar bones are what is compared), against `fx_r_oars_forced_x` (the same banks beside a
hull longer along Y: the dial names X) and against `fx_r_oars_alone` (the same banks and no hull: X as before, though the banks'
own box is 5.76 along X and 6.48 along Y); `fx_r_oars_yhull_odd` against `fx_r_oars_odd` (exactly vertical oars: the pivot snapped
by the X distance); `fx_r_oars_yhull_centre` against `fx_r_oars_centre` (a ring exactly on the beam centre between mirrored banks:
the +1 bank's on both hulls); `fx_r_oars_yhull_roll` against `fx_r_oars_roll_keyed` (roll 25, pivot 60, length 150; sweep 48, dip
12, lift 15, rake -20 - `fx_r_oars_roll` itself is no twin: its node is 1e-7 off and its stroke the default one, and the drill
requires that pair to FAIL the check, with a rig against an unturned copy of itself as the second pair that must fail). Without a
twin: `fx_r_oars_forced_y` (the dial against the hull's box; one oar exactly across the hull) and `fx_r_oars_roll_wave` (the wave
on, the dial on Auto: the oars read the hull along X, 4.00 long without its oars, while the rock measures every part and says
`auto (Y longer: 7.74 vs 4.00)` - one dial, two rules; the drill requires both lines of that job). The drill also requires each of
the fourteen oar fixtures equal through the export, and the Y branch taken on the five written for it on both sides (the C#'s
MODEL note and Blender's COVER row, each at least 5; 5 and 5 in the live run). `fx_f_signed_zero` (a
yawed hull with oars, kept for an export sample) now forces X so that its sample stays the one recorded: the same log and the same
bytes as before the change.
*The review of the first commit* (an independent read of the diff, nothing run) found the main path clean and two leftovers of the
old assumption, both in fallbacks: an exactly vertical oar's dip axis fell back to "along X", and a lone ring (a small cube, its
scatter the same along every axis) keeps the direction of PC1's start vector (1, 0.3, 0.1) as its axis - neither turned with the hull, so the first twin claim was false for six
bones the printed numbers could not show. Both turn now (the start vector for a hull along Y is (-0.3, 1, 0.1)), and that is what
the GLB comparison above holds. It also named two fixture gaps, both closed: the bank test's `<=` exactly on the centre (the centre
pair), and `fx_r_oars_alone`, whose banks were longer along X so that measuring the oars gave the same answer as having no hull.
*Twenty-six plants* in the C# (every changed line reverted or broken, one per copy, from a harness outside the repo; a plant counts
only when a fixture's log or GLB differs from the unplanted run, itself equal twice): 25 caught on the fixtures written for them, the 26th (the pivot divided by the
wrong axis's component) by a decline no fixture expects (`stage 4: the stance axis of a bone with no inverse`, on the across-the-hull
oar). That oar exists because the first run left a plant uncaught: the "parallel to the hull" test on the wrong axis, invisible
until an oar has no component along the hull at all. The first rule tried (the longer extent of the WHOLE model, the rock's own
input) was wrong and the existing fixtures said so before Blender ran: `fx_r_oars_roll` is 4.00 long and 6.51 across with its oars.
Not covered: the rock's Auto still measures every part, oars included; a hull at an angle between the axes (Orientation is for
that); and the other readers of "the hull runs along X" - the sail strike's flip axis, the flag held below the keel, the inside-out
fix's radial - which this change leaves alone. `Tests/VehicleRigHullAxisTests.cs` pins the rule (the dial without measuring, the
longer extent and its line, boxes together, the tie and no box); `Tests/test_vehicle_rig_math.py` the beam centre's axis.
*The review of the PR* (a second independent read, nothing run: the two later commits and the docs) found no difference between
the script and the port and every fixture on the branch its comment names. What it found was around the code. (1) The dial is one
field: X or Y left from the wave rock, kept while the wave is off, now decides the banks too. Measured: none of the 69 saved
recipes forces it; the changelog, the two tooltips and the guide say it. (2) One dial, two Auto rules, and three texts called them
one setting - corrected, and `fx_r_oars_roll_wave` holds the case. (3) The twin evidence cited a script that was in no repo and
compared one pair on an uncommitted variant: `oar_twins.py` and `fx_r_oars_roll_keyed` are the answer, and three defects planted
in copies of the port each fail the check on the pair written for them - the start vector not turned (`fx_r_oars`: place 0.023,
axis 1.42), the bank sign (axis 0.41), the vertical oar's fallback (`fx_r_oars_odd`: axis 0.44) - with the unplanted copy passing.
(4) The script's beam index was a module global named `_ob`, which the tread code overwrites further down: no effect, since
nothing read it afterwards; it is `_obi` now. (5) Two comments named the wrong case for the start vector. Not done: the rock's
Auto was left measuring every part (a change to the rock's own rule; the two differ only where the oars make a model wider than
it is long), and no
fixture has points of no scatter at all on a hull along Y (the same line as the ring's, so a plant there is still caught).
**Two drills red on master with no code change, found by this change's parity run (2026-12-23).** The GLB writer drill sends
Blender the two largest and two smallest registry files as written, and writes no file over 200 MB: the Cog's 268 MB `_Spin.glb`
(written 12-22) was the largest, never written, and Blender was handed a path that did not exist ("Please select a
file"). The sample is now taken from the registry files that were written, and a NOTE says how many fell out. The FBX model drill
counted `D:/3DModels/Nina/Nina_mesh.fbx` (117 MB of the TEXT form, on the drive since 12-22) as a failed comparison: the reader
throws its named refusal and the row was an ERROR. Blender's Python importer refuses the same file ("ASCII FBX files are not
supported", measured on the fixture), so the row is a named SKIP now (`FbxDocument.AsciiRefusal`), a text-form file Blender DID
import is a DIFF, and `text_form_fallback.fbx` holds the shape in the fixture list.
*After the review of the PR:* the reader's test for the text form was a leading `;`, narrower than Blender's (its importer calls a
file ASCII when the start reads as UTF-8 text), so a byte order mark, a blank first line or a missing comment header would have
been the same red row. `FbxDocument.IsTextForm` reads the first 8,192 bytes as Blender does, with one difference on purpose: a
control character other than tab, line feed, form feed and carriage return is not text (a file of zero bytes is ASCII to Blender
and no FBX of either form; it keeps "not a binary FBX", and on the model drive it would still be an ERROR row).
`text_form_bom_fallback.fbx` is the second fixture (a mark, a blank line, no header, a two-byte character); `model_verdict.py`
requires a `text_form` fixture to be left for that reason and no other; the verdict line counts these rows apart (3 in the live
run: Nina and the two fixtures, "read by NEITHER side") where they were counted under "left to Blender by name". Four plants in
`IsTextForm` (the old test, control characters as text, a character cut by the 8,192-byte window, surrogates allowed) each fail
`Tests/FbxDocumentTests.cs`, and one in the verdict fails `Tests/test_fbx_model_verdict.py` (6 tests, 5 before). The DIFF branch
has no fixture: no file is known that Blender's importer reads and this test calls text. The GLB writer drill now carries the
files over 200 MB in its verdict line (4 in the live run: the Cog's and the Galliot's fused files and their `_Spin.glb`) and
fails when the registry has files and none were eligible. It uses full source paths to select the eligible registry
files and requires one Blender result per sampled path. The FBX model drill requires Blender's explicit ASCII
refusal before reporting a text-form skip. The oar twin check requires a complete rotation channel for every oar.

**Step (e), stage 4 of item (5), part e1: the Spin action, the wheels, the rock (2026-10-17).** Against vehicle_rig.py 2905-2978,
3179-3357, 3459-3477 and 3705-3710 (the drill's stage 4 ends before the inside-out fix). `bpy.data.actions.new("Spin")` takes a
name the existing actions leave free (an imported clip named Spin makes ours Spin.001 - and the purge later removes it, unlinking
the armature); the action's slot (OB<armature>) appears with the first key; frame_start 0, frame_end the longest period (the Spin
frames, the rock's when it is on), each subsystem repeating `max(1, int(round(clip / period)))` times. The WAVE ROCK keys the body
bone: the roll axis forced (X/Y) or the meshes' longer horizontal extent (world_bbox over objs, min/max into float32 Vectors), turned
by the heading (`Vector.rotate(Quaternion)`), the pitch axis `(0, 0, 1) x roll`; per sample `Quaternion(roll, A sin(...)) @
Quaternion(pitch, B sin(... + phase))`, `to_euler('XYZ')` (normalize_qt_qt, quat_to_eul's two solutions), keyed at
`int(round(t * clip))` - a sample on a frame already keyed moves that key, value and handles by the delta. The WHEELS: an idler
(static tracks: the rearmost cluster per side, the frontmost the other carrier) turns at the dial x the idler speed, snapped to its
spoke symmetry; a wheel whose cluster bottom sits above the ground band (15 % of the scene meshes' height over their lowest corner)
keeps the dial; any other non-carrier, non-rotor wheel rolls at the dial x (largest / its own size) x the road speed, snapped only at
road speed 1. `_wheel_symmetry` looks `Mesh_<bone>` up by name, takes the bone's armature matrix (Matrix @ Matrix, double-summed),
its local Y as the axle, every max(1, n // 1500)-th vertex across it (CPython's hypot and atan2), the rim beyond 0.45 of the largest
radius, and for n = 2..24 the mean resultant of cos/sin(n theta) - sums COMPENSATED (PySum), UCRT cos/sin -; the smallest n within
0.8 of the best, none below 24 rim vertices or a best under 0.4. A wheel is keyed on rotation_euler (XYZ) at 0 and the clip; a ROTOR
on rotation_quaternion every frame about its local axle (Y, a tail X). Every Spin key is then LINEAR (the auto-clamped handles kept),
the objects that are neither the joined meshes nor the armature removed, the actions not named Spin/Deploy/Recoil/Furl purged with
a line each (their users unlinked), every non-armature object's animation data cleared. `frame_set` evaluates EVERY active action:
an object whose action survived the join ends stage 4 at its last evaluated frame (the C# evaluates the objects after the rock and
at the end - the only states anything reads); the pose ends at each channel's last key (the last frame_set lands on the clip's end,
where every curve has a key). The PB row now carries the rotation mode and the Euler (matrix_basis by eulO_to_mat3). Measured: 15
of the 24 recipes equal through stage 4; the census reaches the idler and ground-wheel snaps, airborne wheels (the Sikorsky's
propellers), the rock with keys replaced, rotors, an animated object, purged clips. Fixtures: `fx_e_rock` (forced X, heading 30,
two roll and three pitch cycles at a 45-degree phase over 24 frames, the Spin repeating twice), `fx_e_speeds` (static tracks with
road wheels between the carriers, road speed 1.5 and idler 0.5 as the Lab never writes them, a preserved animated part and no rock -
a body part joins into the hull and loses its action), `fx_e_rockdefault` (rock frames blank: the Spin's) and `fx_e_long` (200,000
frames: left by name). Twenty-seven plants: 26 caught; a sequential sum is below the drill (the unit tests hold PySum). The gate
compares stage 4 now, with an intact stage 4 control and seven S4_* tampers (a planted and a changed rock line, the current frame,
the armature's action, a wheel's Euler and rotation mode, the action's range). 100 of 126 jobs equal through stage 4 (FULL, 461,052
rows; left by name: 21 for e2/e3, the infinite oar roll at stage 3, the two FBX, the two non-UTF-8 names files); 1,945 tests. Next: (e) part e2.
The source-reading review of e1 found three divergences, all fixed: (1) after the rock's frame_set, `Object.bound_box` is the
EVALUATED mesh's - the meshes skinned to the rig DEFORMED by the posed hull (measured in Blender: a skinned cube's min z -1.0 before,
-1.345 after) - so the ground band now reads the linear deform (each weighted bone's pose_mat x inverse arm_mat, VehiclePoseMats with
the hull's Euler) - `fx_e_ground`: a long hull pitched 3 degrees drops the band below every wheel (all grounded on the undeformed
bounds); (2) frame_set writes each keyed channel's CURVE value, and a property assigned after the last frame_set keeps the assigned
one - the final pose is modelled that way (`fx_e_rock2`: four samples replace the key on the clip's last frame; on every fixture the
replaced key equals the last sample, the rock's angles being float32-quantised by angle_wrap_rad so the delta is exact - the plant
is equivalent there); (3) a non-finite Spin angle, rock heading or phase makes Python raise in round()/sin() - declined by name (the
Lab writes finite values). Also: keys insert in near-constant time with one handle recalculation per curve (a rotor at 100,000
frames had been quadratic), the worlds recompute after every frame_set, a stale evaluated copy is declined, `fx_e_rock3` (no wheels;
a heading under the auto axis), `fx_e_rockdefault` forced about Y. No fixture for a rock past 1,000,000 samples or 100,000 frames:
Blender samples every one (a 200,000-frame rock took 40 minutes in the dump). 103 of 129 jobs equal through stage 4 (FULL, 461,465 rows); 127 kinds of damaged evidence refused; 1,945 tests.

Review of PR #184: the ground band must use the evaluated armature pose from the final `frame_set`, before the final rock sample
is assigned to the original pose. Using that new assignment instead changed grounded/airborne classification and wheel speeds in
29 of 160 independent animation scenes. The port now snapshots the evaluated pose before that assignment and retains the final
sample in the original pose. `fx_e_groundeval` and `fx_e_groundeval_dense` reproduce the defect: a small wheel incorrectly turned
-960 degrees instead of Blender's -360, both with distinct frame keys and with repeated replacements at the final frame. The
no-rock control (`fx_e_groundeval_off`) still rolls at -960 degrees. Three unit cases cover the same behavior and the final pose;
the two rock cases fail before the fix and all pass afterwards (1,948 tests). All 160 independent scenes match Blender after the
fix, including every animation key, on both CLR and Unity's 64-bit Mono.

**Step (e), stage 4, part e2: rowing, Furl and the Spin holds (2026-10-17).** `BlenderVehicleRig.Stage4` now models
vehicle_rig.py 2986-3177: each oar's local vertical/dip axes, the mirrored sweep, lift/rake offsets and per-frame quaternion
keys over the shared clip; a separate Furl action with sail strike or draped three-joint curl (including reverse), a flying
or folding flag, and explicit sail/flag Spin holds. Stage 3 retains the measured dip and hinge axes. Furl's range includes
the longer of its sail and flag endpoints. Both actions preserve Blender's name allocation, slot, curve and key order, auto
handles and final LINEAR interpolation; the existing purge removes colliding `.001` actions as Blender does.

The native fixtures `fx_e2_rowing` and `fx_e2_rowing_still` distinguish key insertion from evaluation: rowing never calls
frame_set, so the scene can remain at frame 1 despite keys through frame 24. With the rock's shared 60-frame clip, a 24-frame
oar period repeats twice (round(2.5) is even). `fx_e2_stances` combines a reversed 360-degree curl, sag .98, a Y yard, a folding
flag with a different endpoint, and a wheel that evaluates Spin. `fx_e2_sail_strike`, `fx_e2_sail_curl`, `fx_e2_flag_flying`
and `fx_e2_flag_fold` cover the separate stances and holds; `fx_e2_action_names` collides with both authored names;
`fx_e2_clamps` post-edits blank frames, NaN curl and infinite sag; `fx_e2_missing` has no found sail/flag and creates no Furl.
`fx_e2_banner_flying`, `fx_e2_banner_fold`, `fx_e2_banner_alone`, `fx_e2_banner_stances` and `fx_e2_banner_insideout`
(Fix inside-out on: the script's own exclusion of the Banner group) (2026-12-15) hold the Banner role
(`banners=`): a streamer marked Banner beside the flag part, on the `Banner` bone, a mesh of its own, doubled at export. Since
2026-12-26 they run the default, the banner always shown: the `Banner` bone under the body bone, keyed in no clip, out of the
flags' box and hinge; beside a struck flag, beside a folding flag, with no flag at all (no `Flag` bone, no Furl clip), and
beside a curled sail. Each also lists the flag part under Banner (it stays a flag) and a Banner name the scene has not (the
flags' WARN). `fx_e2_banner_alone_fold` (Fold mode with no flag to fold; a wheel evaluates Spin) and `fx_e2_banner_sail` (a
curled sail and no flag: the Furl clip is the sail's alone) are the shown banner where the flags' dials find nothing to act
on. `fx_e2_banner_flying_hide`, `fx_e2_banner_fold_hide`, `fx_e2_banner_alone_hide` and `fx_e2_banner_stances_hide` run the
same models under `bannerHide` (`bannerhide=on`, the Deploy section's **Hide banners while moving**): the `Banner` bone under
the `Flag` bone, in the flags' box and hinge, as every banner was rigged before. The drill requires all eleven equal to Blender
through the export, the C#'s note for each branch (`the banner bone (always shown)`, `the banner bone (hidden with the flags,
bannerhide=on)`) and a Blender line for each (the two COVER rows), so a run in which every banner took one branch fails.
`tools/vehiclerig-drill/UnityVehicleGenerateTests.cs` (`BannerBox`, in `Run` and `RunChecks`) holds the window in batch Unity:
a recipe without the key generates the banner under the body bone with no `Flag` bone and no Furl clip, one with `bannerHide`
under the `Flag` bone and struck; the box loads, saves, survives a reload and is cleared by New model; Verify names which of
the two it will be; and on the Blender backend a project script that names the tag only in a comment is refused for a marked
Banner part with the box in either state, while a recipe with no Banner part still runs it. Unit side: `VehicleRigStage5Tests`
(the shown banner beside a struck and a folding flag - the Flag bone equal to the float to the model with no banner marked -,
banners alone in the four combinations of the box and Fold mode), `VehicleRigArgsTests` (the tag only for a ticked box beside a
marked Banner part, never on the fast path; the recipe key a JSON boolean or nothing), `VehicleRigNamesFileTests` (the tag read
as written) and `VehicleLabRulesTests` (the script refusal). Ten planted defects (the banner always a rider, the shown banner
under the Flag bone, the hidden one under the body, the Furl stance still naming flags, the tag without a marked banner or on
the fast path, a reader that ignores case, a truthy recipe key, a refusal that accepts the tag in a comment, a window that does
not load the key) are each failed by one of those tests by name.

Furl exposes a signed-zero rule in original-pose write-back: a constant negative-zero Spin channel cannot overwrite the
positive zero explicitly restored after authoring the stance. A nonzero evaluation followed by zero must still write that
zero. The lazy evaluator records actual frame_set calls and replays the intervening values only for that zero ambiguity;
it keeps handle recalculation outside per-frame loops. Unit cases cover wheel evaluation versus no frame_set, both sail/flag
modes, per-frame rowing, Python argument defaults/clamps, and limit checks only when the relevant parts exist. All 1,965
tests pass. Non-finite rowing angles and clips beyond 100,000 frames are left by name; e3 still owns Deploy and Recoil.

FULL=1 VEHICLERIG_KEYS=1: 24 saved recipes and 118 fixture jobs run natively; 21 of 24 recipes and 130 of 142 jobs match
through stage 4 (499,914 rows). Twelve named deferrals: two FBX, two non-UTF-8 names files, the infinite blade roll, six e3
jobs and the long-Spin limit. Another 160 deterministic random e2 scenes vary banks, rake/dip/lift, roll/stretch, clip periods,
curl/sag/reverse, flag folds, wheel/rotor evaluations and source action collisions; every key matches on CLR and Unity's
64-bit Mono. The previous 160 independent e1 scenes also still match. Ten temporary implementation plants (missing sweep
mirror, wrong lift sign, full instead of half sweep, omitted drape, omitted reverse, omitted strike, wrong flag hold,
unallocated action names, reversed quaternion composition and unconditional zero write-back) are all caught by native fixtures.
The drill now requires intact row and Furl controls and nine S4_E2* counterexamples. Changed key values/interpolation repair
both FC hashes and the outer seal, so they must be rejected by the model; together with the existing controls, all 136
damaged-evidence kinds are refused (129 without K rows). The stage-four census reports rowing, Furl and curled sails separately.

**Step (e), stage 4, part e3: Deploy and Recoil (2026-10-18).** Stage 3 retains the trail hinges/spades, gun axis and
bore, and recoil pivot/axis/centre/slide/radius. Deploy uses the source's five-degree direction tests, local world-up axis,
gun-elevation axis and sign, two keys per quaternion channel and LINEAR interpolation. The gun is raised only when Deploy
actually exists (trails and spread greater than .01). Recoil keys rest, optional held lead-in, a 15%-duration kick rounded
half-even, and the return; it holds every deployed trail/gun quaternion at both endpoints. Spin is restored afterwards.

Neither action calls frame_set. Recoil's view-layer update evaluates the active armature action at the existing frame,
without advancing unrelated object animations. The first independent run caught three such object-matrix mismatches;
fx_e3_action_names and two unit cases now distinguish this from a wheel's actual frame_set. Source collisions with Deploy,
Recoil and Spin preserve the original actions and purge the newly suffixed authored actions, including unlinking Spin.
The native fixtures fx_e3_deploy, fx_e3_deploy_only, fx_e3_offaxis, fx_e3_no_spread, fx_e3_negative, fx_e3_no_gun,
fx_e3_long_lead and fx_e3_vertical cover timing, direction warnings, elevation signs, disabled branches and the vertical
fallback. The existing fx_r_gunpoint now compares the script's stage-four ZeroDivisionError; a unit case holds that failure
(until 2026-11-07: the script warns in stage 3 and makes no arm, see the recoil defects paragraph below).

Sixteen new unit cases bring the suite to 1,981 passing tests; all 117 editor sources compile. Another 120 deterministic
independent scenes vary trail count, yaw/tilt, pivot, elevation, recoil fraction/timing, source actions, rock, wheels, flags
and oars. Every supported row/key matches Blender on CLR and Unity's 64-bit Mono. Ten temporary implementation plants
(wrong trail direction, missing elevation, floor instead of half-even kick, missing lead hold, missing deployed holds,
reversed kick, non-LINEAR Recoil, omitted armature update, unrelated object animation evaluated, and inclusive spread
threshold) are all caught. The drill requires intact e3 Deploy/warning seeds and ten S4_E3* counterexamples; changed key
values/interpolation repair both FC hashes and the outer seal before comparison. Non-finite Deploy angles and endpoints
past 100,000 frames remain named limits. The script's clearance search names Mesh_RecoilArm rather than Mesh_Barrel;
normal rigs consequently produce no clearance line (recorded as a source defect in Review-Backlog; fixed 2026-11-07, below).

FULL=1 VEHICLERIG_KEYS=1: all 25 saved recipes (now including rq4_global_hawk) and 127 fixture jobs run natively;
23 of 25 recipes and 146 of 152 jobs match through stage 4, with 501,773 compared rows. The six named deferrals are two
FBX, two non-UTF-8 names files, infinite blade roll and the long-Spin limit. The drill refuses 146 damaged-evidence kinds
(139 without key rows), including all ten new e3 controls.


**Step (f), stage 5: mesh finishing and GLB export (2026-10-18).** BlenderVehicleRig.Stage5.cs ports the inside-out
island test, XOR marked winding flip and inset duplicate back shells, including oar/preserve/rigging exclusions. BMesh
vertex/edge/face discovery and reversal preserve UVs, colours, raw custom-normal shorts and deform weights. Whole-model
inset bounds use the evaluated pose left by the last actual update; local inset divides by mean absolute world scale.
Welded sharp edges participate in export normals, and BMesh finishing activates the first UV layer while an untouched joined mesh keeps its inactive UV state.

The shared GLB exporter accepts the vehicle's full action ranges without changing the scene range; its rig_anim route keeps
its existing behavior. Orphan pose actions still export the current skeleton, material-less slots and neutral joints follow
the vehicle exporter, and mesh validation updates the final scene after the totals line. Export's action switching and final
frame restoration preserve the original pose, including negative zero reached after a nonzero animation sample. Curves are
converted once for sampling, avoiding quadratic allocation on per-frame rotor/rowing keys.

Both material scopes are combined with texture/image/sampler offsets rebased, including texture indices in extension objects.
Unnamed embedded images keep their import-local Image_N name before collision naming; a Wespe recipe exposed the difference.
Flat brightness and brightness absorbed by a texture tint are exported without mutating source material metadata. Pixel-edited
brightness, JPEG alpha requiring PNG re-encoding, and an auxiliary FBX preview are named deferrals; Blender remains the default
backend; Generate wiring follows this stage.

The eleven fx_f_* fixtures cover role/global doubling, winding XOR, corner layers, evaluated bounds, flat brightness, a Furl
action longer than Spin, merged textures and unnamed images, inactive UV state and sampled signed-zero write-back. Sixteen
unit cases bring the suite to 1,997 passing tests. Eighty independent scenes vary geometry, role mixes, yaw/tilt, wave pose,
sharp welds, layer combinations, action ranges and merged materials. Every supported scene/key/export row and every complete
GLB matches Blender on CLR and Unity's 64-bit Mono. Twelve S5_* corrupted copies change totals, geometry/layers/weights,
primitive/GLB hashes and material/image/texture metadata with repaired evidence seals; intact layer/merge seeds must first
compare fully, so a named decline cannot masquerade as detection.
Eleven independent implementation plants are caught: oar/preserve exclusions, winding XOR, inset size, evaluated bounds,
duplicated fold-chain weights, import-local image names, BMesh UV activation, sampled signed zero, sharp normals and full
action ranges. FULL=1 VEHICLERIG_KEYS=1 runs 25 saved recipes and 138 fixtures; 155 of 163 jobs compare through stage 5
with every scene/key row compared. All 112 supported exports match as complete GLB bytes. Eight named deferrals include the six from e3 plus pixel-edited brightness
and JPEG-alpha re-encoding. All 158 damaged-evidence kinds are rejected (151 in the default run without key rows).

**Step (g), Vehicle Generate wiring and backend acceptance (2026-10-18).** BlenderVehicleRigInProcess runs the same full
argv tokens as Generate, with the auxiliary preview request empty because the C# preview reads its output GLB. It collects
the five stages' ordered VEHICLE lines, distinguishes script exits/deaths from named fallbacks, preserves cancellation and
writes through a unique same-directory temporary file before replacing the output. Sixteen unit cases cover routing,
read-back, replacement, a cancellation/deadline after the temporary write, terminal script outcomes, reader/FBX/rigfast
fallbacks and merged inputs; 2,013 tests pass.

The recipe's generateRoute and HAF.VehicleGenerateRouteDefault select the backend. Absent fields/preferences retained
Blender at the initial rollout; the factory default changed to C# on 2026-10-27.
New/load/save normalize that state without leaking a previous recipe's choice. Headless acceptance can force a route and
reports the route actually used and its fallback reason. The existing window success marker, argument parity and gun-span
sidecar are shared by both paths. A successful C# run builds its live preview through HafModelRig and attaches its owned
assets with Spin first. The vehicle parity drill's --inprocess mode writes and reads every supported export, compares its
bytes and complete diagnostic order, and requires its wrapper/export counts to agree: 112 of 112 FULL exports match.

VehicleGenerateAcceptanceTest is a Bake Tests row that runs every recipe both ways. It compares complete GLB bytes, reads
both actual files, requires a bound rig within 256 joints, checks bone totals and gun sidecars, compares summary lines and
judges the Blender reference against the Lab golden. Named fallbacks never count as C# acceptance; a port crash fails.
Missing goldens are captured from Blender and require a second run. Provenance includes the recipe, primary source and any
second model. tools/vehiclerig_unity_generate_drill.sh runs this in an isolated licensed Unity project with copied goldens.
Seven fixtures exercise geometry, rowing/Furl, Deploy/Recoil, layers and merged materials; native checks cover recipe route
persistence/reset and the actual window preview. Unity's skinned vertices are compared at every 24-Hz frame against the
independent HafTransforms sampler of Blender's GLB, with action names/order, rest pose and source units checked. Mutated
GLBs, summary lines, sidecars and preview scale are rejected, and a second-model edit changes the provenance fingerprint.

The PR #284 playback regression runs the real, non-headless Generate entry point on both backends in the isolated
project, starting paused with an old preview clock. It requires a live clip, a cleared pause and playhead, a freshly
based tick clock, and a first tick that does not inherit time spent generating. It also checks the Console's selected
clip and movement of sampled skinned vertices. Restoring the old clock behavior fails both backends; the checks run
with `HAF_GENERATE_TEST_METHOD=RunPreview bash tools/vehiclerig_unity_generate_drill.sh` and in the full `Run` mode.

On all 25 saved recipes, both route selections generate byte-identical GLBs, diagnostics and sidecars; 22 use C#, two FBX
sources and Espana's JPEG-alpha export use Blender. The initial run correctly rejected Espana's older primary-source and
recipe hashes. After reviewing its October 18 re-fusion and recipe, a fresh Espana golden and Global Hawk's missing golden
were captured in an isolated Unity project and matched independent generations. All 25 recipes now complete with zero
failures; all 52 input fingerprints remain unchanged. The two verified captures were then copied into the local modding
project, preserving the old Espana golden separately; the isolated drill itself does not edit that project. The stale-golden
regression uses a changed synthetic recipe, preserves its old golden, retains a candidate and verifies the refreshed one,
so repairing a project golden cannot invalidate the regression. The [acceptance record](Vehicle-Generate-Acceptance.md)
describes the baseline review and the user's visual/runtime checks still required before changing the default; d6 stays deferred.

Vehicle Generate's backend labels reflect detected Blender availability, including the editor-default choice.
`BlenderExecutable.FindOnPath` resolves an actual file instead of treating the bare command name as an installed
executable. Three filesystem unit cases cover missing executables, quoted paths with spaces, PATH order, invalid
entries and removal. Native `RunAvailability` checks the unavailable/available labels, generates a supported rig
with no Blender resolver, and verifies that an unsupported input and a direct Blender request explain unavailability
without claiming completion or replacing the previous GLB. It runs in the normal native suite, or on its own with
`HAF_GENERATE_TEST_METHOD=RunAvailability bash tools/vehiclerig_unity_generate_drill.sh`.

**Where the Vehicle Lab's Verify report opens (2026-12-18; not yet seen in the user's own editor):**
`bash tools/vehiclelab_verify_place_unity_drill.sh` opens the real report window in a temporary, hidden batch editor with
graphics and reads its place from the native window. Verify is pressed twelve times: with the report's saved rect on the
other screen (Unity opens it there, the case the user reported), parked on the Lab's screen, open on the other screen,
closed on the other screen, pressed twice in a row while the report arrives, pressed twice with the Lab changing
screens between presses, and with the Lab on the other screen, at
the bottom right and at the top left of its own, and shown as a real window in a dock area whose native window the
drill moves by code. After every press the report must be on the Lab's screen and the placement must have ended (the
window's pending field is empty). After a move across screens it must be over the Lab (centre within 24 points, 40 for
the shown Lab) at the size it had; parked on the Lab's screen it must not move. At the two edges the whole native
window, title bar included, is read from Windows (`GetWindowRect`) against the monitor's work area. The two-screen
run has 55 checks. The original 49 checks failed as follows by
planted fault: no placement 14, the rect set once only 12, a second press deciding afresh 2, without Unity's fit 1, a
placement that never ends 14. It needs **two screens**: on one screen 7 of the 55 run and the script ends with
SKIP (exit 3; by the code, that path was not run on this machine), so it is not part of the gate. The drill writes the
report's and the Lab's rects in the editor's shared preferences. The launcher snapshots those values and restores
them when Unity exits, including after a crash or after the launcher stops Unity at its 300 s limit.
`VehicleLabVerification.ReportPlace` (the rule: which report stays, where a moved one goes) has 12 unit cases
in `Tests/VehicleLabVerificationTests.cs`; five faults planted in it each fail one (the right edge made inclusive, no
clamp, always centred, never shrunk, an unknown screen treated as known). Not exercised: an interactive editor, a real
click and a real drag (the drill calls `VerifySelection` and moves windows by code); a Lab docked in the main window or
maximised; three or more screens; a display scale changed while the report is open; the give-up after four sets; and,
by unit cases only, a screen whose bounds the editor cannot name, a report straddling two screens and one larger than
the screen.

**Verify without a graphics device (2026-12-18):** the same script first starts the editor with `-nographics`, as the
batch drills that press Verify run (the Generate checks, `tools/vehiclerig_unity_generate_drill.sh`). It writes a marked
rect into the editor's preferences, presses Verify twice, and requires the report in the log, the rect unchanged, no
report window and no logged error: 5 checks. With the guard taken out of `VerifyReportWindow.Open` three fail: the rect
reads 0,0,0,0 (the empty rect Unity saved for a window it could not show), a window exists, and Unity logs "No graphic
device is available". One run of the Generate checks after the change left a marked rect as it was (by hand, with a
row that is not in the repository: that drill's harness is covered by the parity stamp).

**Vehicle Lab filter resets (PR #296 review, 2026-11-19):** `bash tools/vehiclelab_filter_unity_drill.sh` runs the real
window in a temporary Unity project, without Blender. Mesh-part and source-bone recipes have a saved vertex threshold
of 100, parts with 3/20/200 vertices, interior/exterior visibility, marked roles, and centers beyond +/-999. The loaded
view and Show all must expose every row, preserve roles and generation arguments, and leave the freshly loaded
recipe clean. All 18 checks pass; the original PR failed eight, including restoration of the saved vertex filter after
the reset and the fixed +/-999 bounds. This checks the window's reset methods, not interactive arrow-key routing.

**Workshop group ticks (2026-12-07):** `bash tools/workshop_ticks_unity_drill.sh` runs the real Fuser and Splitter
windows in a temporary Unity project on a three-part GLB the harness writes. It ticks "Fix z-fighting" on one group and
"Leave out faces no camera can see" on another, saves the groups, and checks that the ticks come back in a reopened
window and through Load groups, that a saved untick stays off, that a Fuse writes them beside the source and the fused
output (and the output opens ticked), that a Split's output carries them, and that another file opened in the window
gets none. Checks 8-11 (the review of PR #349) hold that the sidecar REPLACES the window's ticks: the Splitter's
re-Probe after an untick saved in the Fuser and after a re-lettering, Load groups over ticks tried in memory since the
save, and a letter that empties dropping both ticks. The drill also exercises the re-split sidecar plan with existing
output groups, a re-Probe after Save groups removes the source sidecar, unmatched entries sharing an in-memory
group's letter, and how saved and unsaved Delete marks interact with restored groups. Run these 22 checks separately
from the gate because they start Unity in batch mode. Use `HAF_EDITOR_ROOT` to compare with a prior checkout.

**Vehicle Lab Save (2026-12-02):** `bash tools/vehiclelab_save_unity_drill.sh` presses the real window's Save in a
temporary Unity project and answers its questions through the window's seams (`askOtherModel`,
`confirmOverwrite`). It replays the loss of the Centurion's recipe - a recipe loaded, another vehicle in **Raw model**,
Save twice - and checks every answer: a new recipe leaves the loaded one and its backup byte for byte; an existing
recipe of the new name is asked about; Cancel leaves every file's text as it was; a re-point keeps the name and leaves
a separate backup that no later Save or re-point replaces (re-pointed twice between models called `scene.gltf`: two
backups, the first intact); a model with the loaded recipe's own file name gets a numbered new recipe; a hand-named
recipe and another spelling of the same path are not asked about; an unreadable or empty loaded recipe is, and writing
over it leaves the `.bak~` alone; a recipe without a source keeps its bytes in a separate copy; a recipe changed on
disk while the question is open is not overwritten; a reopened window asks before it overwrites a recipe it has not
read; a new recipe keeps an Output GLB of the user's own; parts probed from another file are asked about; so is an
emptied Raw model; a negative reduce dial survives Save and Load; a folder as Raw model never saves `.json`.
`HAF_EDITOR_ROOT=<a checkout without the fix>` is the counterfactual. Not part of the gate (it starts batch Unity); run
it after touching `VehicleLabWindow.SaveRecipe` or `VehicleLabRecipeRules`. Not exercised there: the real dialogs (their
wording, and that Unity puts the three buttons where `VehicleLabRecipeRules.Button` names them - the seams answer in
their place), the **Remove** button and the real Browse dialog (both live in the window's GUI code), and a backup that
cannot be written (Save then stops before it replaces anything; read from the code, no fixture).

**Vehicle Lab Generate after the source changed (2026-11-27):** `bash tools/vehiclelab_stale_probe_unity_drill.sh` runs
the real window in a temporary Unity project on a copy of a real fused model
(`HAF_STALE_PROBE_MODEL`, default the Skarv; SKIP when it is missing). The model's glTF names play the "before" and
"after" files of a re-fuse: `Fused_P_Material2_11` is probed and marked Wheel, then the source becomes the file in which
it is `Fused_P_Material2_11_Part_001`. The drill checks the following.
- an unchanged source generates without a re-probe;
- the rewritten source re-probes, generates and moves the Wheel;
- a marking renamed out of every group stops Generate. A stop must leave the session exactly as it was: nothing
  written, the same parts list, the same probe record, every marking where it was. A second press stops again, and with
  the file back both markings generate;
- the Raw model pointed at another file stops, and pointed back it generates unprobed;
- two marked members of one fused group fused into one row stop, naming both, and a manual Probe gives that row neither
  role;
- an unmarked part renamed to `…propeller…` stops, naming the role the probe would guess;
- a recipe-loaded session is not re-probed when its source is touched, and a re-Probe turns the check back on;
- a `logMessageReceived` hook rewrites the file before the first read is committed or during the second read for
  migrated placements. Generate stops and keeps the last accepted rows. With a stable source both placement reads
  succeed and Generate keeps the role and offset;
- a nested split child carries the nearer of two marked ancestors. Generate stops and names the farther marking
  when it would have no surviving part;
- a rigged source: the generator's skinned fixture (`fx_b_skinned`), its clip removed and its blended vertices given to
  one joint, so that the probe runs in-process and lists the bones. A bone the probe guesses as Turret and the user
  cleared to Default stays cleared when the file is merely touched, and Generate runs. A lost mesh marking on the fast
  path stops Generate.

Set `HAF_STALE_PROBE_BLENDER` to a Blender executable to run the optional OBJ scenario. It verifies that a refused
probe preserves the imported preview FBX byte for byte and keeps the preview instance. A subsequent manual Probe
publishes the replacement and cleans the staged files.

With `HAF_EDITOR_ROOT` pointed at the pre-fix `editor/`, the first scenario that changes the source fails
with the user's `VEHICLE ERROR: part 'Fused_P_Material2_11' not found`. Pointed at the PR's first commit (607a21b8),
29 of the first 46 fail: its stop had already replaced the session, its second press generated without the dropped
marking, and it generated the shared row and the guessed role. Pointed at the second (931040a0), five fail: the
review's second round (the rewrite between the two reads, the touched rigged source, the fast path's mesh marking).
The record's rules are unit cases in `Tests/VehicleLabRulesTests.cs`. The probe record is a `[SerializeField]` string.

**Definition lists after a database edit (2026-11-24):** `bash tools/definition_caches_unity_drill.sh` runs the real
list readers of the Model Factory, the Resize Lab, the Sound window and the District Factory in a temporary Unity
project, against stand-in definition databases (the windows find a definition by its type name). It adds a pawn
without saving, saves one, sets a pawn's profile to Boat and to a human profile, renames a pawn, adds districts,
imports a file that is no `.asset`, deletes a database, and builds a database whose file name lacks the word the
scans search for (they find it by a sub-asset's name). The unsaved pawn and district must be listed by the function
each Pick button reads through; a saved change must be listed with no click. Control rows show that the lists are
kept between changes; without them a reader that kept nothing would pass. It also holds the boat answer to the exact
name asked, a new entry (plain and animated) on Keep Model, and a stored entry without `normalsMode` on Recalculate.
The drill also confirms that a fresh read finds the first unsaved district when the kept list is empty and that
the health panel reports visual-level and affinity problems from a suffixed database. All 52 checks pass. Sixteen planted defects,
each run through the drill, each fail rows:
the asset hook off; the generation never moving; the hook judging by file name; the hook counting every path; each
of the four lists kept for the session (the reported defect is the Model Factory's); the boat answer kept; the boat
keys ignoring case; each of the four Pick functions without its re-read; the new entry back on Recalculate; and
`ModelDef`'s own default changed to Keep Model. An earlier plant found a row that passed for the wrong reason (a
list last read a generation earlier scanned again by itself), and a later pass let two plants through for the same reason (the Resize Lab's and the Sound window's Pick functions without their re-read); every list is now read before each change, and those eight plants were run again. The drill
is not part of the push gate. It does not click a Pick button, and it does not prove that the button, the pre-bake
check and Validate pack call the function it tests; those call sites are one line each.

PR #212 review guards: missing, blank and unrecognized backend preferences use the C# factory default, while valid
recipe/editor choices keep their precedence. The wrapper's timing labels describe its actual stage boundaries (rig,
skinning and join together; then clips; then mesh/export preparation), and completion remains the last log line.
The suite has 2,200 cases. Unity `RunAvailability` covers native/managed labels, Blender availability and valid/blank/
invalid defaults, generates with a blank preference and no Blender, and checks preservation of an existing output on
unavailable fallback. The original PR fails five new unit cases and fourteen Unity availability checks. With the fixes,
the Unity check passes with `HAF_NATIVE_KERNELS=0` and with the shipped DLL loaded; the generated GLB bytes match.

Review of PR #176 (2026-10-15): a full run found the organ gun's newly recorded custom-normal shorts differed after
stage one's loose split. Blender's separate operator decodes the source BMesh normals into a vector layer and
re-encodes that layer on each copied component; copying the original shorts misses that quantization. The model now
uses BMesh's triangle normals, reciprocal-length normalization and fan averaging for that round trip; the surviving
first component keeps its original data. A measured two-triangle regression (a unit test) and the organ gun in the FULL run hold
it - the pre-review build fails the organ gun's custom-normal hash after the split and the fixed one does not (verified by
running both builds on its dump); `fx_b_split_normals` exercises the path but its small panels re-encode to the same shorts, so
it passes either way.
**Superseded 2026-12-21 (review 8, HMS_Bellona.fbx):** Blender's re-encode is not repeatable. Its encoder
(`bm_mesh_loops_custom_normals_set`) allocates its corner-normal array uninitialized, and a fan whose normals sum to
exactly zero (a zero-area face, two opposite faces) builds its space from that unset slot: 5 Blender runs on Bellona gave
5 different GLBs (through the glTF exporter's 4-decimal rounding and vertex dedup, whole rows reordered), and the C#
differed stably in mat2. `vehicle_rig.py` now parks the shorts in a plain corner attribute across the separate
(`separate_loose`, both the probe's and the rig's split), so no part is re-encoded, and `SplitLoose` copies the shorts
(the re-encode above is gone). Measured: 3 of 3 Blender runs on Bellona byte-equal, and equal to the C#'s file. Held
on both sides: the drill fixture `fx_b_split_zero_fans` (a collinear triangle and a flat fold, each a copied part with a
zero-sum fan; through the glTF import the old separate gives other shorts on both parts, so a `vehicle_rig.py` back on
it fails the job against the C# - `fx_b_split_normals` passes either way, as above), and
`The_loose_split_keeps_every_corners_custom_normal_shorts` for the C# (every corner of both parts against the source
corner it came from; the re-encode put back, shorts from the next face, from a vertex's first corner or from the other
part each fail it). Blender supplies a unique temporary attribute name, and only the source and its new parts
are restored. A source or another mesh can have its own `_haf_clnor` attribute. The split changes the output of a
source with custom normals: the organ gun exports 13,228 vertices instead of
13,232 (same triangles); its Lab golden moves.
The documented bad-dial/later-missing-file mismatch is fixed too: the first positional read failure wins in the
script's interleaved order, held by a unit test and `fx_d_reduce_before_names`. Both dump parsers now validate the
three added MESH hashes (edges required, sharp edges/custom normals optional); sealed unit counterexamples and four
new negative cases per drill prove malformed hashes cannot pass even without a stage model. Optional-hash model
tampers now turn an absent attribute into a valid alleged hash instead of malformed text, so their rejection tests
the stage comparison independently of the parser. Independent Blender
probes also matched the weld's target maps on 120 near-coincident point sets and its topology/UVs on 60 seamed boxes,
including duplicate surfaces.
The full stage comparison runs all 24 recipes and 33 fixtures with every key recorded: 53 jobs agree on 307,213 rows,
with two FBX sources and two dissolve jobs left by name. The focused organ-gun/fixture drill rejects 102 damaged
evidence cases, including eight stage-two model mutations.

**Step (h), the acceptance row (2026-10-14).** `editor/RigRouteAcceptanceTest.cs`, the Bake Tests row "Does the GLB
rig route bake what the FBX route bakes?" (off by default: two full animated bakes per entry), is the backlog's gate
before the GLB route becomes the editor default. For every animated registry entry with a .glb/.gltf source it bakes
the recipe twice under throwaway names (`BakeSmokeTest.PREFIX`, the delete guard's and the registry filter's), `rigRoute`
"blender" then "csharp", through `ModelFactoryWindow.ConfigFor` and `UniversalBaker.BuildAnimated` as the Bake button
does, and compares what the Factory made in Unity: the Amplitude outputs present and non-empty on both
(`BakeSmokeTest.MissingAssets`); for every role (`RigPreviewPath` resolves either route's rig and clip), both rigs posed
at the role's clip's FIRST FRAME (since 2026-10-27, below), the bones by name, the skinned mesh's triangle count, bounds
and the SET of vertex positions (the FBX import splits vertices at seams, the glTF carries them split already: duplicate
counts may differ, the position sets may not - a grid lookup within 1e-3 of the rig's extent, both ways), the root
bone's placement and every bone's first-frame transform, the clip's length and, at every clip frame (at least 24 Hz) and
both imports' curve keys, every bone's world transform (position, rotation and scale) and the skinned vertices
(`SkinnedMeshRenderer.BakeMesh`); and each role's non-empty baked clip collection and pose stream: the same bone count,
frame counts equal or ONE apart, and byte lengths compatible with that (`PoseStreamParity.Compare`, unit-tested: the SDK's
`FrameCount` is ceil(length x frame rate), and Unity's FBX import reads a 212-frame clip as 8.833334 s where the GLB
route's is 8.833333 s). Two tolerances: the FIRST FRAME stays strict (1e-3 of the
extent, 0.06 degrees for rotation and matrix axes, 1e-3 relative axis scale); the CLIP accepts 0.6 degrees of rotation,
1.5% of the extent for position and 1% relative scale **in each bone's matched parent space**. For root bones this is world space.
Non-bone wrapper transforms are included in that relative matrix.
Unity's keyframe reduction acts on local curves, so allowed errors accumulate through a bone chain; a fixed world-angle
or world-scale cap incorrectly rejects deep rigs. Rotation and `lossyScale` alone also miss shear: matrix axes remain
part of both comparisons. In clips, the observed allowed quaternion difference can be amplified by a non-uniform
static helper; its stretch bounds the additional matrix-axis and axis-length changes. With no quaternion difference,
the axis-direction check stays at the strict rest margin. Bone-local scale changes, normalized to each rig's rest,
still have a direct 1% cap. See Unity's [rotation compression metric](https://docs.unity3d.com/2021.3/Documentation/ScriptReference/ModelImporter-animationRotationError.html)
and [position compression metric](https://docs.unity3d.com/2021.3/Documentation/ScriptReference/ModelImporter-animationPositionError.html).
The positional and scale margins are this row's acceptance policy; they do not equate Unity's percentage errors to mesh
extent. Skinned vertices retain the 1.5% base allowance, expanded only as needed by the **observed** displacement of
weighted bones' bind-space bounds, plus the strict rest allowance. This covers accumulated accepted pose errors without
letting unweighted sockets widen the mesh tolerance; wrong weights with identical bone motion still fail.
`BakeResult.rigRoute` says which route a bake took ("blender", "csharp",
"csharp-fallback" with the port's reason in `rigRouteNote`): a recipe the port leaves to Blender by name bakes through
the FBX route both times and is a SKIP that says why; a port crash is a FAIL.

**The row's first run (2026-10-27): 8 of 23 entries equal, 15 not - five causes, each drilled on the two routes' files
imported the Factory's way in a batch Unity project, then fixed where it belonged.** (1) The two exporters define a
bone's default transform differently: Blender's FBX exporter writes the POSED matrix at the frame the script pins (the
clip's first frame - `rig_anim.py`'s `_export_one`), the glTF exporter the armature's edit rest; the SDK's skeleton takes
its per-bone Local from the skeleton prefab and encodes every role's clip relative to it (`ClipCollection.Reimport`
instantiates `skeleton.Prefab`), so the Factory's GLB import now poses its prefab at the primary clip's first frame
(`UniversalBaker.ImportGlbRig`, the clip sampled at 0 before the prefab is saved) and the row samples both rigs at the
role's clip's first frame before its "rest" clauses (a role's clip may start elsewhere than the primary's; eleven of the
fifteen were this: LightCruisers, SteamFrigates, SteamTransports, TOW-Infantry, SiegeHowitzersCar, TowedGunHowitzers,
Abominations, DroneSquadFPV, Lembos' oar and sail, part of ReconDrone and AntiTankIFV). (2) The FBX route shipped a
STALE translation: the rebake keys the pose bone's CURRENT value, a bone translating in one clip left its last-frame
location on the pose bone, and the one-frame idle slice `Spin[0..0]` - no location curve for it - evaluated that value
at export (the AntiTankIFV's tread links sat 0.45 units from Spin's frame 0; probed in Blender: `pb.location` =
`(-0.544, -0.124, 0)` before the export, no fcurve). The glTF exporter resets pose bones between actions, and the port
models that; the script now resets every pose bone's channels after the rebake, mirrored in `BlenderRigAnim.RunStage3`.
(3) An FBX-born glTF keeps its centimetre root (the ReconDrone's `RootNode.0` at 0.01) above the whole rig; the FBX
route has no such node (the script exports armatures and meshes only) and the SDK composes uniform-scale TRS per bone, so
`ImportGlbRig` folds a uniformly scaled, unanimated, mesh-less, joint-less wrapper of every joint and renderer into the
rig (`FoldScaledWrappers`: translations, bind pose rows, rigid vertices and position curves x the factor). (4) Unity's FBX
import welds vertices equal in every attribute across the whole mesh and drops the triangles that collapse; Blender's
glTF exporter deduplicates per primitive. The Lembos imported 27,424 triangles from the GLB against 27,420 from the FBX,
and the GreatGalley's duplicates cost enough quad pairs (the SDK pairs triangles on shared edges, `QuadEstimate`) to
push 233,398 triangles past the eight-fragment cap the FBX import's mesh fits (129,934 estimated quads against 120,914;
welded 129,865 with exact attributes, eight chunks). `HafModelRig.BuildMesh` welds the Factory's mesh the same way
(`WeldEqualVertices`: exact position, normal, uv and influences). (5) The pose stream frame count, above. `tools/
riganim_unity_import_drill.sh` holds (1), (3) and (4) on fixtures ("offset", "wrapped", "dupes") and (5) on the rule's
cases; the push gate's rig_anim drill holds (2) row for row. The in-game check of each model playing
its roles stays the user's; the row green on every entry and that check together flip the default. The comparison
itself is executed by `tools/riganim_unity_import_drill.sh` (licensed Unity and Blender, a temporary project): equal
imports and a real FBX/GLB pair (the same fixture slimmed by rig_anim.py and by rig_anim_glb.py) pass, with Unity's
default FBX compression and without it; a socket rotation of 0.4 degrees passes and one of 2.02 degrees fails; size,
duration, intermediate motion, subframe keyed excursions and absent/empty role pose streams fail. A cancel keeps the
verdicts made so far. Owed: the row's run.

**The row's second run (2026-10-28, after PR #214 and the Factory's deployment): 21 of 23 equal, two not - both drilled the
same way.** (6) The folded wrapper's NODE was still in the chain: `FoldScaledWrappers` zeroed its scale and left the transform,
the FBX route has no such node, and the SDK's skeleton counts every transform under the root as a bone - the ReconDrone's
pose stream held 89 bones on the GLB route against 88. The fold now removes the node: its children move up to its parent at
its place with their world transforms kept (the wrapper's own translation and rotation compose into theirs, as the dropped
empty's did into the armature on the FBX route), the clips' curve paths lose its segment, and the import drill holds the
wrapped fixture to the plain one's transform count. (7) The UniversalTanks (the T-62's deploy conversion) had its right drive
gear 0.0061 units from the GLB route's at the first frame, with 1,390 vertices off: the reset of (2) ran after the rebake, but
the slicing evaluated frames again and refilled the pose bones from the curves that still existed, and the strip of
constant location curves then left a bone's location on the pose bone - probed in Blender before the export: `pb.location`
= `(0.0034, -0.0092, -0.0003)`, no fcurve, the active action the idle slice; the GLB route (and the source's node) had the
gear at rest. The script resets every pose bone's channels AGAIN after the strip, mirrored in `BlenderRigAnim.RunStage3`;
the rig_anim drill holds the two to each other. What remained was the row's own tolerance: the same entry's `Box_001.030`
(a drive wheel spinning 9 degrees a frame, then jittering by tenths) measured 0.617 degrees between the routes at 1.875 s
against a 0.6-degree clip tolerance; measured against the source's own keys (slerp between the glTF's samples), the GLB
route was exact to the thousandth and the FBX route 0.617 degrees off - Unity's FBX import keeps 117 of its 378 keys (the
importer's default keyframe reduction, rotation error 0.5 degrees) and interpolates between them. The clip tolerance is 1
degree now, with that measurement in the comment.

Review of PR #216: native Unity counterexamples reproduced broken animation paths under a retained parent,
changed skinned motion when the removed wrapper has translation/rotation and its direct child is animated,
and a destroyed skin root when glTF's optional `skin.skeleton` names the wrapper. The fixes retain the ancestor
path, compose the wrapper's static TR into direct-child position/quaternion curves, and select a live common
ancestor for that renderer's bones. Seven fixture variants cover nested animated wrappers, a nonuniform ancestor, position-only and rotation-only
children, subframe skin samples, curve resolution, live root references and a repeated fold. The original code
fails four assertions on the initial three fixtures; the fixes pass the full native import drill (worst sampled
world-vertex difference below 0.000003 units) and all 2,221 unit tests. The C# slim
cache revision also changes for the post-strip pose reset, so a reused extract receives the new output policy.

**The row's third run (2026-10-28, after PR #216): 22 of 23 equal, one not - the UniversalTanks' hull `Box_001.002` at
12.083 s, 1.018 degrees between the routes against the 1-degree clip tolerance.** Measured the same way as (8): the source's
own keys put the hull 51.556 degrees from its first key at that frame, the GLB route 51.556, the FBX route 50.555 (105 of 378
rotation keys kept by Unity's import). The row stops at its first failing frame, so each run had shown one deviation; the pair
harness then took the whole-timeline census with the row's metric (every frame, every bone, parent-space: 47,628 samples):
1,447 over 0.5 degrees, 41 over 1 degree, none over 1.5, the maximum 1.365 - `Box_001.087` at 13.375 s, a bone that jitters
by tenths, where the source and the GLB route are both 0.288 degrees from the first key and the FBX route 1.225 (97 keys
kept). These source spot checks and reduced FBX key counts support the compression explanation; the cross-route census
measures the sampled differences and does not prove the cause of every deviation or bound unsampled times. Unity documents
[rotation compression error](https://docs.unity3d.com/2021.3/Documentation/ScriptReference/ModelImporter-animationRotationError.html)
as the angle between compressed and original quaternions. The 2-degree comparison ceiling is an empirical policy informed
by this census; the other 22 entries passed at 1 degree with every frame sampled. First-frame, position and scale tolerances
remain strict. The real defects of the first two runs measured 5 to 90 degrees.

Review of PR #217: the original change breaks two existing native Unity rejection tests, which still use 2 degrees as an
excessive error. Updated cases verify that 1.365 and 1.98 degrees pass, while 2.02 and 5 degrees fail, on both weighted and
unweighted three-bone chains. The unweighted socket negative control also uses 2.02 degrees. This tests acceptance and
rejection around the new policy without relying on floating-point rounding at exactly 2 degrees. The comments and evidence
above distinguish the observed route differences from Unity's documented compression setting. The repaired native import
drill reports zero failures, and all 2,221 unit tests pass.

Review of PR #214: six native Unity counterexamples fail the original code and pass the fixes. Welding preserves close
but distinct positions, normals and UVs, and removes collapsed index triangles even without duplicate vertices. Wrapper
folding adjusts a shared skin's bind poses once and tests scale uniformity relative to its magnitude; shared meshes and
tiny nonuniform wrappers retain their animated world geometry. Four added unit cases catch asymmetric rounding and
impossible encoded frame lengths (2,208 cases pass). The installed SDK's `ClipEntry.Reimport` stores held bones once,
rotation-only frames in pairs of three words, and translating/scaling frames in three/four words; an extra frame can add
zero, 12 or 16 bytes per bone. Native checks cover both directions, valid twelve-byte streams and incomplete words.
The port revision invalidates pre-reset slim caches. A focused native run on the registry's GreatGalley, Lembos,
AntiTankIFV and ReconDrone still generates/imports all four: the Lembos has 27,420 triangles and GreatGalley fits eight
fragments. This is automated compatibility evidence; the complete acceptance row and in-game check remain owed.

Review of PR #172 (2026-10-14): native Unity reproduced false failures for three-bone chains with 0.4-degree
local rotation errors or 0.6% local scale errors, and a false pass for opposite socket shear despite equal world
rotation and lossy scale. The parent-space and matrix-axis checks above fix both. Native regressions cover weighted
and unweighted chains, excessive local errors, opposite shear, wrong weights with identical bone motion, and
allowed rotations versus excessive bone scales beneath static parents stretched 2x and 100x. The
real FBX/GLB pair still agrees with the default FBX compression and without it.

Review of PR #171 (2026-10-14): native Unity counterexamples reproduced false passes for a rotating unweighted
socket and motion that agreed at only the first/middle/last frames. The row now checks full world transforms at rest,
every clip frame and source key. Missing or empty pose streams on both routes no longer compare equal (`-1 == -1`);
all baked roles require their own non-empty collection and pose stream. Instantiated roots retain their imported
position, rotation and scale; resetting them to identity previously hid placement errors. The same native drill covers these regressions
and a real Blender FBX/GLB pair. The clip-time tolerance was then widened to Unity's compression allowance (the
user's call, 2026-10-14: the difference is the FBX import's keyframe reduction, not floating point and not the port).

Review of PR #170 (2026-10-14): `tools/riganim_unity_import_drill.sh` runs the real Factory GLB import in an
isolated Unity project. Five fixtures check exact bone names (no picker-only `#index` suffix), 125-byte action names,
action names starting with `_`, independently persisted role subassets, primary/movement previews, translation scaling,
and zero-based clip times. A two-material fixture deliberately reverses the material order and samples the atlas:
the blue submesh stays blue and the red submesh stays red after saving/reimporting the materials. The clip container's
asset filename starts with `_`, so Unity cannot rename it into a playable empty clip; previews select the subasset by
identity instead of name. A playable action beginning with `_` gets a non-reserved Unity clip alias, while its
GLB/sidecar identifier stays intact. The ordinary picker keeps its indexed node paths and Blender track names.

`RigAnimIntegrationRulesTests` checks that forced rebuilds or changed sources/tools retry a cached Blender fallback,
sidecars round-trip full action IDs (tabs/newlines included; old TSV caches remain readable), and the JPEG acceptance
exception ignores only explicitly re-encoded image indices without mutating the compared models. Other image bytes,
names and all scene/animation fields remain compared. `fx_g_jpeg_declared_png` holds a JPEG whose source declares PNG:
the wrapper's GLB still carries the correct JPEG type inferred from its bytes. JPEG wrapper files are checked against
the already oracle-verified export with the source image payload substituted, and complete role/action mappings are
compared. The Unity acceptance summary counts byte equality and image-excepted equality separately.

Review of PR #169 added nine `fx_f_review_*` export fixtures. The four Unicode clip cases hold action ID ordering,
Python lowercase (including dotted I, final sigma and Deseret), and code-point ordering to Blender. The four UV cases
hold a texture naming `UVMap.001` to the **joined** mesh's layers (added by another mesh, already present, absent,
and shared by two original meshes). All eight exports are byte-identical to Blender; the JPEG albedo case compares
structure with its encoded image bytes explicitly unmeasured. Five `S5_X_*` plants reject unknown export row kinds,
export rows before stage 4 or after DONE, stage rows after the export, and a claimed export death with file rows. `GlbRowsCompareTests`
also refuses missing, doubled and short GLB rows when JPEG encoding prevents a byte comparison; its intact control
reports that limitation without claiming byte equality. The drill counts byte-identical files from `EXPORT ...: equal`
rows only, excluding the coverage-summary row about unmeasured image bytes.

Review of PR #168 (2026-10-14): seventeen additional rig-animation fixture jobs hold bone-name allocation (the 63-byte
UTF-8 limit, the exact-limit control, a sequential collision and a dormant role clip), socket names (long ASCII and
Unicode names, a repeated overlong request), Python's Unicode code-point ordering (sibling prefixes and the socket's
parent-first gate, translation and filter diagnostics), and external image identity (dot and parent-directory URI aliases, distinct-file control).
Bone setters and new sockets use Blender's bounded, unique names; the script's dormant-curve patch still uses its
literal requested-name map. Images are shared by resolved file path, as `images.load(check_existing=True)` does.
The shared Python-name formatter also escapes private-use and control code points; six unit cases cover those
spellings and verify that printable Unicode, including newer supplementary characters, remains literal.

Review of PR #167 (2026-10-13): six additional stage 3 fixture jobs hold the bone-cap threshold and the conversion
fold's keepTranslations paths. A stored nominal `0.001f` is slightly above Python's double `0.001` threshold: the
weighted leaf must survive, with weights just below and above as controls. The fold builds its keep-path set from
literal bone names, while the fcurves use escaped RNA paths; ordinary names keep their location curves, names with
quotes or backslashes have them stripped as `rig_anim.py` does. Both the set and the residual check use that same
literal spelling. These are parity fixes in the C# model; the Python script's behavior is held by the oracle.

Review of PR #165 (2026-10-13): nine additional stage 3 fixture jobs cover repeated role assignments (last value,
first insertion position), quoted and backslash bone names (both the raw prefix's exit and the escaped prefix's match),
out-of-range primary and role slices (each returns the named Blender fallback), and long role tags whose synthesized
action names collide after Blender's 255-byte UTF-8 truncation. Against the original model, eight jobs failed and the
primary-frame fallback control passed; after the fixes, seven jobs match Blender row for row through stage 3 (including
the two script exits), and both frame-limit jobs match stages 1 and 2 before returning the named fallback. These jobs
are part of `riganim_fixtures.py` and run in the normal rig_anim drill, bringing its fixture total to 54. The model still
reproduces the script's literal escaped-path bone filtering; this review does not change `rig_anim.py`'s behavior.

Review of PR #148: the sanitizer now prints the number of escaped path keys, as the script does, when quoted bone
names share a prefix (one garbage key can remove curves from two bones). Confirmed with the real sanitizer in Blender.
`ExportDrillTests` run the actual comparator and pin its completion envelope: exactly one matching final `DONE`, one
block per job, no fatal or unknown rows, no contradictory exit/death/file records, a valid written-file row, and an
explicit `EXPORTLEFT:` marker for a fallback even when the script dies. The live export tamper lane also rejects
malformed completion and written-file records, duplicate jobs, fatal rows, and changed animation indices.
Export workers record their own completion timestamps; the duration excludes the decision comparisons and replays
that run before the parent collects their results. The shell regressions pin this timing, preserve failed worker
statuses, and reject missing completion metadata.


*Review before the PR* (an independent agent; 101 generated jobs through the real script over 13 fixtures, 49,732 role
curves and 851,116 keys equal): NO executed defect. It confirmed by execution what I had not fixtured: deploy ends at
fmin and past fmax, the return at 0, 1, 2, 7 and 50, settles of 0.5, 1.5, 2, 0 and -3, three fire segments with steps,
a point segment, a reversed segment, a one-frame window, wheels thin along each axis, rings of exactly 8 and 7
vertices, forced axes in any case, 1 to 2,000 frames, degrees of 0, -0, 1e-3, 720.5, -120.5, substrings among
look-alike names, names with both quote kinds and a backslash in the repr, a pair-merged wheel (its group names no
bone: logged as not found), the contract path with 142 parts and the recoil, the wheels and a leg scale together, the
bone order read through the wheel-error list on five recoil shapes, the rotation-mode conversion through its eul2,
gimbal and identity branches. Taken from its notes: a non-ASCII axis is AUTO (no such string upper-cases to X, Y or
Z), the normalize helper multiplies by the float32 reciprocal as `normalize_vn_vn` does (unobservable here: the rests'
columns are unit), `wheels_negative_turned` holds the conversion through a general quaternion. Noted, not held:
Python's numeric syntax with underscores is left by name as elsewhere; a bone name with a TAB cannot be dumped by the
tab-separated oracle; a CAMERA part cannot be drilled through step 7 (a camera leaves the file at the import, as before).

*Review of PR #145*: the bind's imported custom normals missed the Python setter's component clamp to `[-1, 1]`
([Blender's RNA declaration](https://github.com/blender/blender/blob/v5.1.2/source/blender/makesrna/intern/rna_mesh_api.cc#L329)).
Normals such as `(2, .5, -.25)` were normalized directly instead of clamped first, giving a different direction
and different stored shorts; very large finite normals also differed. The shared `EncodeCustomShorts` now clamps
before normalization, after the smooth/flat decision uses the original normals. Four unit cases hold Blender's
exact shorts, and three permanent bind jobs cover positive, negative and large components. All 85 additional
independent jobs agree after the fix (random hierarchies, shared meshes, mixed primitives, degenerate faces and
normal magnitudes); the shared encoder also serves the probe and prep, checked by the full pre-push gate.

*Review before the PR* (an independent agent; 29 generated jobs through the real script, 383 meshes and 2,557 vertices
bound, every stage-6 row equal): NO executed defect. It confirmed by execution what the port claims and I had not
fixtured: group names cut at 63/64 ASCII bytes and around multi-byte characters (an emoji cut, `€` runs, two parts
equal to byte 63); a sharer culled by the degenerate cull or stripped leaves one user (no copy) while its orphan
datablock keeps its name at 0 users and BLOCKS the copy's number (`Plate.001` present -> the copy is `Plate.002`);
four-way sharing in case-folded, non-ASCII-last object order; two glTF meshes both named `Plate`; nameless meshes;
numbered names at the edge (`Plate.2147483648` copies to `Plate.2147483648.001`, `Plate.2147483647` to `Plate.002`,
`Plate.` to `Plate..001`, `.001` to `.002`, `007` to `007.001`, `Plate.0001` to `Plate.003`); 255-byte shared names
whose copies are the 254- and 253-byte names; the skip threshold on each entry kind (diagonal, rotation, translation,
just under and over 1e-6, under an animated part at the identity, a datablock shared across an identity, a moved and a
near-identity node); custom normals unchanged through shear, mirror, zero and 1e-30 scales; the bind at frame 12, with
the root-motion anchor, with a RecoilArm added, with parts named `StaticRoot`, `DeployArm`, `arm`; points, lines,
strips, fans, unindexed and 8/16/32-bit indexed primitives, a shared POSITION accessor, an unreferenced vertex, mixed
normals per primitive. Notes: `math::transform_point` starts its sum from +0 (`result(0) +=`), so Blender's order is
`(((0 + x c0) + y c1) + z c2) + loc` - it differs from the port's only when all four terms are -0, which needs a -0
world translation that `BKE_object_to_mat4` never gives (fixtured, unreachable); a file with `KHR_mesh_quantization`
required is refused by `GlbReader` before the port starts (Blender imports it) - a reader gap, not this step's.

*Review of PR #138*: the imported pose rows at the bind and last frames (`PB2`, `PB3`) must name every expected
armature/bone exactly once, with all ten held values. A matching row count cannot substitute duplicates for missing
bones, and unknown names cannot skip comparison. `missing_imported_pose.py` keeps a passing single-job control and
plants sixteen mutations: one or all rows missing, a duplicate replacing another bone, an unknown armature or bone,
all identities and values replaced, and a truncated or oversized row, at each frame. Each must fail for its specific
validation reason.

*Review of PR #139*: the snapshot loop uses a wider counter so an `int.MaxValue` endpoint terminates. Requested
frames are clamped to Blender's `scene.frame_set` bounds before evaluation, while snapshot keys retain the requested
frame: a negative extreme can no longer overflow the baked-key index of a clip that starts after frame zero. Six
Blender fixtures exercise both Int32 limits on a late clip, an imported armature and the contract path. The range
parser also refuses trailing NUL characters, which .NET's integer parser accepts and Python's `int()` rejects;
four unit cases cover starts, ends and speed steps.

**The Clip Range picker's in-process rig** (step 4, 2026-10-03): `HafUnityFrameTests` hold the preview frame's arithmetic
without Unity — the X mirror's conjugation of rotations, matrices and matrix nodes; Unity's skinning formula fed the rig's
matrices (the joints' world matrices, the inverse bind matrices, the vertex, all mirrored) against the reader's posed vertex;
Blender's track names. The Bake Tests row *Does the glTF clip player match the reader?* (`HafModelRigHeadlessTest`, also in the
headless lane) builds the rig for every registry model and fixture in Unity, samples each clip at its first and middle frame,
bakes every skinned mesh through Unity's own skinning and sets every vertex beside the reader's pose within
`1e-4 * max(1e-3, largest absolute coordinate) + 1e-4`, calculated separately for each pose.
The `clip_switch` fixture holds restoration of both other nodes and other properties
when switching clips; `path_clip` holds animation binding for node names containing `/`; `unicode_clip` holds the actual
Unity clip names against Blender's whole-character, 63-byte truncation; `far_clip` holds independent tolerances for a
distant pose and a later pose at the origin. Unit tests also cover multibyte track names and collision suffixes.
What no drill outside Unity can hold is the PREVIEW the Lab builds from the probe's parts: the Bake Tests row *Does the
in-process probe preview match the Blender preview?* (`VehicleProbePreviewGateTest`, no Blender needed) sets it beside
Unity's import of the preview FBX the last Blender probe left for the same source, part for part by name — bounds centre
and size within 1e-3 of the extent, the facing of the faces — and fails on a leaked Unity mesh. A single-part FBX
root is matched by its mesh's original part name, because Unity renames that root to the file name. The allowance
for stale previews is at most five percent of distinct matched parts; a mismatch on a one-part model fails.
The sheared-child job holds the bounds of children and descendants after detachment. The Lab routes geometry the
kernel does not yet evaluate (morph targets, bone-parented meshes, animated second models and animated/placed
first-model skinned meshes) through Blender; `VehicleProbeMergeTests` holds this routing policy.

**`VehicleProbePreviewHeadlessTest.Run`** runs in Unity with `-batchmode -nographics -executeMethod
VehicleProbePreviewHeadlessTest.Run`. It checks the preview frame against coordinates measured from Blender's FBX
export imported in Unity, normals perpendicular to a nonuniformly scaled panel, and destruction of both complete
and partially built previews. It also checks material colours against the imported FBX's sRGB values (Unity's FBX
importer converts Blender's linear colours on import: measured in the project's import cache on the Salegs Revenge's
probe FBX, 0.137255 -> 0.4062), BLEND/MASK/OPAQUE
alpha handling, brightness preserving alpha, imported root names, and rejection of reversed winding on a single
part while allowing five percent of stale parts in larger models. Run it in a Unity project with the HAF editor
package installed; it exits nonzero
if an invariant fails. The probe comparator's normal rays retain Blender's forward-matrix arithmetic; rendered
surface normals use the inverse transpose.

A file too large for Unity's 32-bit standalone Mono is probed on the 64-bit .NET runtime instead, and the drill says so. The names come from a port of the
importer's own tree construction (`compute_vnodes`: creation depth-first from the parentless nodes in index order,
armatures at the joints' deepest common ancestor, skinned meshes moved or split off under them, meshes on bones moved
to children named after the mesh, cameras taking names first) and of Blender's two unique-name rules (a datablock
takes its base's smallest free number, a bone counts up from its own tail — `main_namemap.cc` and
`BLI_uniquename_cb`, read from Blender 5.1's source); twenty-eight **naming fixtures** (files, as the drill counts them)
(`tools/vehicle-probe-drill/naming_fixtures.py`) hold one rule each, and Blender confirms every one. Seven of them
hold the unique-name rules, a case per branch of the source (non-ASCII and overflowing tails, 255- and 63-byte
limits, past 1,023 duplicates, numbers used up, a purged object freeing its number): the first port was one rule for
both, right on every real file and wrong for every duplicate with a numeric tail of its own. Five exist
because no real file had the shape: a self-review found that not one of 105 files carried a second skin, a camera whose
name clashes, a non-unit rotation or a taken loose-part name — and four of the five fixtures built for those failed
against Blender before the code was fixed. A PASS on every real file proves the rules the files exercise, no more.

**The recipes are the product's own oracle**: each stores the parts Blender's probe listed when it was saved (5,214
parts across 22 recipes). `recipe_check.py` sets every stored part beside the C# probe of its source. A recipe is user
data and can be STALE (saved before its source was re-cut or re-fused), so a difference is not a verdict by itself:
the source of every differing recipe is put to Blender as it is today, and only a C# row that differs from
**Blender's** fails.

Full run (`FULL=1`): **105 of 105 files, row for row** — 31 registry sources, 20 recipe sources, 31 Khronos samples,
23 fixtures; 9,793 rows; C# 9.8 s (reading 1.7 GB included), Blender's probe 91 s in one process without the preview
export. Recipes: 17 of 20 the same; the other three differ from today's Blender exactly as they differ from the C#
probe (stale). The visibility (3b) and inside-out (3c) verdicts are compared since 2026-10-02, as above; the
inside-out field is the one with three parts said and not solved.

What the comparison taught, kept as rules in the code: Blender keeps only the vertices a primitive USES; its import
state is a blend of every clip one frame in (hence `posestart=1` — on the registry's rigged files a sail's box read
77 units off, at the folded pose of another clip); a part's box is its LOCAL box's corners through the world matrix;
a node given by a matrix is that matrix decomposed and recomposed (a Lab source's sheared matrix moved four boxes by
0.15 %); a skinned part's box is posed, a rig bone's is at the importer's guessed bind pose, through the armature.
And what the Lab's real sources taught the READER, which the registry never had: 2,133 primitives sharing 162 vertex
accessors (decoded per primitive: 4 GB — one array per accessor now, and the writer writes it once), and a source that
*requires* `KHR_materials_pbrSpecularGlossiness` (read and carried now: its effect is a material's payload).

**`Tests/GlbRobustnessTests.cs`** (2026-10-02): the reader and writer beyond the happy round trip — a **corruption
sweep** (the full fixture truncated at every 4-byte boundary, every byte of its JSON chunk replaced four ways, every
byte of its BIN chunk set to 0xFF, ten broken containers, a `.gltf` with missing or malformed sidecars) where every
outcome must be a read or a refusal by name, never a crash-type exception, and whatever the reader accepts the writer
writes or refuses by name (planting the removal of one accessor bounds check: the sweep fails on `ArgumentOutOfRange`
at JSON byte 1595); the written bytes are the same under the invariant, Dutch and Turkish cultures and a Dutch read
gives the same model; eight threads reading and writing at once get the sequential bytes.

**`tools/workshop_compact_drill.sh`** (2026-10-02) is the proof that the Workshop's compaction leaves out only what
no node can reach. The real `GlbDisconnectedParts.Compact` runs over every `.glb` in the folders of the Lab's recipe
sources — the Workshop's outputs as the operations wrote them before they compacted, orphans and all — and over the
fixture library; and through a real operation (the first mesh node removed, which orphans its mesh and compacts on the
way out) over the fixtures and the Khronos samples: other exporters' layouts — interleaved, sparse, skinned,
animated — that no Workshop file has. For every file something was left out of, the **GLB reader**, which shares no
code with the Workshop, reads the file as it was and as it is: the first, less the meshes no node uses, must equal the
second field by field (`HafModelDiff`); a second compaction must find nothing more; and **Blender** imports original
and copy of a sample (every pair under `FULL=1`) and must report the same for both *as printed* — the same importer on
the same live data, so "close" is not accepted. A refused compaction (an extension the tool does not follow, or
nothing would remain) is listed, not failed. First full run (2026-10-02): 28 of the 91 Workshop files had something
to leave out, 1,322 → 757 MB; 24 of the 35 fixtures and samples compacted after a part was removed; Blender agreed on
all 29 pairs. Unity ships its standalone Mono as a 32-bit process, so the two largest sources are verified on the
64-bit .NET runtime instead, and the drill says so. `Tests/GlbCompactTests.cs` holds one
hand-built fixture per branch of the compaction (a view two meshes share, an interleaved view, a shared vertex
accessor, skin/animation/image data, a sparse accessor, unused bytes with every mesh live, the refusals), each judged
by the same reader comparison.

**`tools/check-exit-status.sh`** (2026-10-02) exists because a drill's verdict was twice read from the END of a
pipeline — `CMP=$(python compare.py … | tr -d '\r'); crc=$?` — where `$?` is `tr`'s and always 0. The vehicle probe
drill carried that line from PR #112: for a day the gate that says the C# probe's rows equal Blender's printed the
comparator's FAIL lines and then PASS (it had no failure to hide in that time: 47 compared, 0 failed, once it could
fail). The compaction drill was written with a copy of it, which an external review caught. The guard refuses the
shape — a `|` and then `; name=$?` on one line — in every gate script, and checks its own pattern against the line
that cost us first. It does not see a status read on the next line or a verdict never read at all; it is a net for
one shape, not a proof.

**`tools/glb_writer_drill.sh`** (2026-10-01, step 2) first checks every **source**: each `extensions`/`extras`
object must sit at a path the model carries (`tools/glb-reader-drill/carried_paths.py`; the reader does not model the
rest, so the writer would drop it and a reader-vs-reader compare could not tell) — else FAIL by file and path. The model
carries extras on accessors referenced as a primitive's indices, including the Workshop's
`hafSplitWeldCells` and `hafMirroredWindingCorrected` notes. The guard checks the primitive references
(`Tests/test_carried_paths.py`), and the field comparison checks the extras after reading the written GLB.
The drill then
writes every registry model and the fixture to disk with the real `editor/GlbWriter.cs`, reads each written file back
and compares it with its source **field by field** inside the drill (every vertex of every attribute, every index,
material field, texture, sampler, image byte, skin matrix, animation key, the asset's extras and the scene's name; the
first difference is named: `DIFF <file> <field>`), writes the read-back model again and compares the bytes as they
stream (deterministic on real files), then reads the written files with the reader drill (every value must equal the
original's) and has Blender import the written sample (every value must equal what the C# side read from the
original; `FULL=1` for all). Full run: 32 of 32 both ways, 726 MB written to disk in 0.8 s. Since 2026-11-06 the C# side runs
on Unity's 64-bit embedded Mono through `tools/deploy-drill/MonoHost.cs` (as the FBX scene drill does), not the stand-alone
32-bit `mono.exe`: under the parity gate's thirteen parallel drills the 32-bit process ran out of memory writing the 121 MB
`salegs_revenge_split_fused.glb` (116 of 117 written) and passed alone minutes later. Measured on the move: 117 files,
1,419 MB, written and read back equal in 3.5 s; the two largest sources (160 MB and 121 MB) written by both runtimes give
the same bytes in the same wall time (4.3 s each for the pair); the 200 MB cap stays as a time bound. It found that material
extension payloads (`KHR_materials_specular`, clearcoat) carry texture references Blender needs — six files lost
images until the model carried a material's `extensions` verbatim; the field compare then found 12 files whose
sampler settings (filters, wrap) came back as glTF defaults, and the source check found 6 files whose `asset.extras`
(Sketchfab author and licence) were dropped — both carried verbatim now (the value summaries could see none of it).
Each guard was proved by planting the drop it names and watching it fire.
Counting alone could not tell a wrong matrix chain. The pose both sides evaluate is **animation 0 at time 0**
(`HafTransforms.PoseAt`; Blender with its NLA tracks dropped and the active clip at frame 0 — its untouched import
blends every clip through the NLA, a pose no file defines), and a skinned vertex goes through the spec's weighted joint
blend over both influence sets on both sides (`HafTransforms.WorldPositions` / `WorldNormals`; Blender's armature
modifier). Measured on scp-682: Blender's untouched import is the blend (area 384.6); the undeformed mesh (394.6)
appears only once the pose is reset — a reset the drill once did itself, which had made a wrong rule look right. A sample by default (the largest, the smallest, the
animated ones), every file with `FULL=1`; the comparison and its tolerances are `tools/glb-reader-drill/compare.py`. SKIP
without the project (hosted CI) or without Blender. Full run 2026-10-01: 31 of 31 unique files agree on everything; the
reader took 1.7 s for 784 MB, Blender's importer 14.4 s plus its boot.

### Schema parity is in-repo and mandatory

The editor package, shared `Haf.Schema`, runtime `ModelEntry`, and regex fallback now live together. Therefore
`tools/check_schema_parity.sh` has no sibling checkout and no best-effort `[SKIP]` path: every push compares the
writer, generic reader, regex fallback, GUID hand-lists, and shared types from the same revision. A missing fallback
key is still dangerous because malformed JSON can silently lose it, but the guard is now symmetric by construction.

The parity and hand-list guards were **fault-injected before being trusted**: a UI-edited field with no ownership-list
entry and a deleted `Regex.Matches` line each turned the matching step red and named the offending field.

### The docs guard (`tools/check-docs.sh`)

The docs publish **three** ways — the repo, the [Pages site](https://sswelm.github.io/HumankindAssetFramework/)
(which rewrites relative `.md` links via `jekyll-relative-links`), and the wiki (`tools/sync_wiki.sh`) — and all
three resolve *relative* links. So one moved page breaks three surfaces at once, silently. The guard checks:

1. **every relative Markdown link and `#anchor` resolves** — anchors are derived from the target's headings using
   GitHub's lowercase/punctuation/whitespace and duplicate-suffix rules;
2. **every page in `docs/notes/` opens with the `ARCHIVED NOTE` banner** — the convention that makes the
   maintained-vs-archived split mean something rather than being a folder name;
3. **no basename collides across `docs/` and `docs/notes/`** — the wiki page namespace is flat, so a collision
   would have one page silently overwrite the other;
4. **schema version and the shared-field count agree with code**, rather than with another prose copy;
5. **maintained Pages docs do not use `../` links** that Jekyll would publish outside the project site;
6. **a fresh wiki generation succeeds**, contains no empty/missing internal targets, and its tracked sidebar includes
   every maintained page;
7. **retired pre-package claims stay out of current guides** (cross-repo editor paths, missing helpers, hardcoded
   guest identity). Historical review pages remain intentionally untouched.

Fault-injected: a dead file link, a valid file with a nonexistent heading anchor, a banner-less note, and a planted
`docs/notes/Textures.md` collision were each caught with a named failure, and the baseline returned to green.

Run it any time by hand: `bash tools/check.sh`. **Enable the hook once per clone:**

```
git config core.hooksPath tools/git-hooks
```

(Casing matters on case-sensitive filesystems: this repo's folder is lowercase `tools/`; ENCReload's is `Tools/` —
the mismatch has already eaten files once, commit `db40e73`.) The hook (`tools/git-hooks/pre-push`,
version-controlled) then blocks a failing push; bypass only in a real emergency
with `git push --no-verify`. Deliberately **not** in the gate (too slow / need Unity, Blender, or the game): the Blender
golden-master `deploy_regression.sh`, the in-editor bake tests, and the in-game binding report — those stay manual.
So does `python tools/drill-merge2.py` (six Blender launches, 1–2 min): it generates its own fixtures and drills the
Vehicle Lab's second-model merge through the real `vehicle_rig.py` — a glTF morph target keeping its position,
per-axis scale under a rotated root, a mirrored source facing outward. Run it after touching the merge block.

### Wiki publication after CI

The public GitHub Wiki is a separate Git repository, so merging Markdown into `master` does not update it by itself.
The CI workflow's `publish-wiki` job closes that gap: after `build-test` succeeds on a **push to `master`**, it clones
the wiki into the runner's temporary directory, runs `tools/sync_wiki.sh`, stages the generated result, and pushes only
when the staged tree changed. A non-documentation merge is therefore a no-op.

The write boundary is intentional: the workflow defaults to `contents: read`; only this job receives
`contents: write`, and its event condition excludes pull requests. The sync generator still owns stale-page cleanup and
link validation (sidebar coverage is enforced by `check-docs.sh` in `build-test`), so a broken generation fails before
the wiki commit is created.

**The Bake Tests goldens, re-blessed** (2026-10-11). A run of the Workshop and Lab rows failed on eleven goldens; the
failures were run down outside Unity (`WorkshopGateTest.Exercise` rebuilt as a console program per commit, `git bisect
run`, headless renders of the fused files old against new) and none came from the deploy port: every Workshop difference
is the underside rule of 2026-09-26 (the HMS Svea crow's nest) and the exposed-hull-panel rule of 2026-10-04, with the
old and new renders pixel-identical; the Lab rows are the Gun section of 2026-09-26 (the pivot, the GUNSPAN line) and the
in-process probe's naming (the Wespe); the Khelandion's dissolve row changed without an attributable commit and is noted.
One standing defect found on the way: the salegs split's "23 split children are not one island" fails on
2026-09-25 too. The eleven goldens were re-blessed (`ENCReload/Tools/{workshop,lab}_golden`, the old copies kept as
`.bak-2026-09-25`); the dragon's preview FBX is stale and the battleship has no preview (both named, not fixed).

**What that re-bless could not say, and now can** (2026-10-12). The eleven files were rewritten by hand to the failing
run's values — a golden had no way to tell a run's capture from an editor's save, and no run followed. Three things
changed:

- **A golden carries its provenance.** Every golden the Workshop and Lab rows capture starts with one header line
  (`BakeGoldenRules.Compose`): `# golden captured=<UTC> editor=<commit> in.source=<hash> [in.recipe=<hash>] sum=<checksum>`.
  The editor commit comes from git's own files (`GitStamp.ShortHead` on the package's resolved path — a plain checkout or a
  worktree); the input hashes are the first 16 hex digits of the SHA-256 of the source bytes (and, for the Lab, of the
  recipe JSON); the checksum is FNV-1a over the golden's own lines. `BakeGoldenRules.Judge` reads the header before any
  line: a checksum that does not match is **EDITED** (a FAIL even when the run now produces the edited value — "restore
  it, or delete it and run again to re-bless"); an input hash that does not match makes a changed result **stale by
  input, not by code**; a changed result against an intact header names the capture stamp, so the suspects are
  `git log <stamp>..HEAD -- editor/GlbDisconnectedParts*.cs`. A golden without a header is **legacy**: compared as before,
  and given its header by the first Unity run that matches it (`BakeGoldenFiles.Judge`) — verified, not re-blessed. The
  checksum detects body edits that leave the header unchanged; it does not authenticate the header or prove that Unity
  wrote it. Legacy goldens have no such check until a matching Unity run adds a header. The Khelandion dissolve row,
  "without an attributable commit" above, had none because the script was NOT deterministic: the first run with headers
  gave a third value (2236 verts dissolved, after 2252 and 2239), and the Wespe's shroud moved with it. The chunked
  `_dissolve_limited` in `vehicle_rig.py` handed each cell's edges and verts to Blender in Python set order — by object
  address, different per process — and a limited dissolve is greedy over that order. Fixed the same day (the lists are
  sorted by element index after an index refresh; `Tests/test_vehicle_rig_math.py` guards the source); six headless runs
  of the helper alone measured 2254 / 2258 / 2249 unsorted and 2261 three times sorted. An earlier sentence here blamed
  the project's local script copy of 2026-09-15; that was wrong. The two Lab goldens are re-blessed once after the
  project's `Tools/vehicle_rig.py` is synced to the package copy.
- **The gate reads the headers** — `tools/check-goldens.sh`, seconds, no source needed: every golden under
  `Tools/{workshop,lab}_golden`, a planted one-character edit must come back EDITED or the step fails itself; SKIP without
  the project.
- **The Workshop row runs outside Unity** — `tools/workshop_golden_drill.sh`: the row's own `WorkshopGateTest.Exercise`,
  compiled from any checkout's `editor/` (`HAF_EDITOR_ROOT=<checkout>`), on every recipe source against the project's
  goldens, writing nothing into the project (candidates to `--out`, a missing golden is NOGOLDEN, a child that is not
  one island is named with `GlbDisconnectedParts.ExplainIslands`). Run at five commits it put every moved count on the
  underside rule (09-26) and the hull-panel rules (10-04), and showed the 64-bit .NET runtime producing Unity's own values
  on all 21 sources — so a FAIL here is a count that moved, not a runtime. A golden is still blessed by the Unity row only.

The salegs row is **fixed**, not re-blessed: the "children not one island" were the Workshop's weld tolerance — a
ten-millionth of each mesh's own diagonal, which for a child part 600 units from the origin is 15–28x finer than a
float32 ulp there, so one-ulp noise from an earlier fuse read as a gap; and a same-grid-cell test, which split two points
a tenth of a cell apart whenever a cell boundary fell between them. `ExplainIslands` printed the numbers (every gap
0.1–1.1 ulp); the tolerance now uses each axis's ulp plus a cross-axis noise allowance capped at a hundred-thousandth
of the mesh diagonal, then tests distance across neighbouring cells (`GlbDisconnectedPartsTests`: a shared edge one ulp
apart at x = 600 is one island; a 0.02-unit Y gap at x = 100,000,000 remains two islands). The 20 other Workshop goldens
did not move; the Espana battleship reads 1,838
source islands for 1,843 (five
noise-split pieces joined) and is the one golden to re-bless in Unity (delete it, run twice). The dragon's preview FBX
stays as named above.

**In the push gate since 2026-12-07.** `tools/check.sh` runs `workshop_golden_drill.sh --gate` against the checkout
being pushed. It uses Unity's compiler and reference assemblies and runs in .NET Framework. It skips if the
project is unavailable. A changed source hash is reported as NOT JUDGED even when its counts happen to match, and
the drill still checks the Workshop invariants. A manual run fails when the counts differ. The summary counts
matches, changed inputs and missing goldens. At least one source must match for the check to pass.

The original drill found 19 failures in 53 sources. Fourteen were #320's intended removal of hidden twins, three
were re-cut sources (Saleg's Revenge, sns_dragon and Espana), and two (Barbaros and hms_roberts) produced split
children whose seams came apart in the next Probe. Split records the parent mesh's weld tolerance on the generated
indices. The child can reuse that tolerance even if a different primitive set it. Ordinary input meshes still use
the decoded positions their triangles reference. The Unity row captured 45 goldens and passed 53 of 53 on the next
run. The original .NET drill then passed 53 of 53.

The in-editor tests all run from **one window** — `Tools ▸ HAF ▸ Bake Tests…` (Smoke / Features / Conversion rows,
each with a plain-language explanation, live per-row PASS/FAIL, and a durable `Logs/haf_bake_tests_report.txt` per
run; see [Factory-Manual.md](Factory-Manual.md) §11 — including what SKIPPED means, what a fresh
package install reports, and which rows need Blender). The
gate earned its keep on day one: standing it up surfaced three latent schema drifts (a wrapper field the plugin read but
the baker never wrote, two runtime-only keys, and a `float?`-cast the parity script mis-classified), all fixed to green.

### The hand-list gate (`tools/check_handlists.sh`) — four blocks

This project's signature bug class is a **hand-maintained list of fields that must stay in step with a type**. Each
instance shipped a real bug before it was gated, and each gate compares the list against the type mechanically, so
the next added field fails the push instead of being silently dropped:

| Block | The list | The bug it shipped |
|---|---|---|
| Factory ownership rebase | every UI-edited field re-applied on Save | `combatZ` silently reset to 0 the day it landed |
| Animation Lab ownership rebase | same shape, the Lab's 63 fields | same class |
| Vehicle Lab recipe round-trip | every `Recipe` DTO field written **and** restored | the canoe's wave config vanished; took GLB forensics to recover |
| Clone GUID reset (2026-08-22) | every `int[4]` GUID cleared on a copy | `clipIdleAlt2` inherited, pointing the clone at the **source's** ClipCollection |

Each block is drilled the same way: plant the omission, watch the gate name it, restore. A gate nobody has seen
fail is not yet a gate.

### The dead-sentinel gate (`tools/check-member-shape.sh`)

Sibling of the dead-default `TryParse` gate, one layer down. The banned shape:

```csharp
bool loaded = true; try { loaded = Convert.ToBoolean(GetMember(unit, "IsLoaded")); } catch { }
if (!loaded) continue;
```

`GetMember` swallows its own exception and returns **null** for a missing or renamed member — and
`Convert.ToBoolean(null)` is `false`, `Convert.ToInt32(null)` is `0`. **They do not throw.** So the `catch` never
runs, the initializer is dead, and the variable takes the converted-null value instead of the default written
beside it. Two live sites had exactly this and then skipped their work on it: on a game rename the respawn pass
and the vanilla re-scale would each have stopped running, silently and permanently.

The fix is the one the `ParseFloat` policy already states — **the fallback is a return value, never a variable the
call can overwrite** — plus a `Try*` pair for the sites whose intent is *"if I cannot read this, leave the thing
alone"* (they used `catch { continue; }`, which never fired either):

```csharp
if (!MemberBool(unit, "IsLoaded", true)) continue;              // fallback returned
if (!TryMemberLong(br, "AxisIndex", out long axis)) continue;   // absence is a state you can branch on
```

**This does not replace the binding catalog.** The catalog is what makes a rename *loud* at startup; this stops a
call site from advertising a local defence it never had, so the two are not mistaken for one another.

Drilled on the day it was written (2026-08-23), and the drill paid immediately: the first version of the gate
caught the `catch { continue; }` form but **missed the headline dead-initializer form** — its regex could not
cross the `;` inside `GetMember(…);`. A planted violation exposed that in one run. The corrected gate then found
**ten more sites the hand review had missed**, all two-line declarations that a single-line grep never saw, and
one **false positive** — `Convert.ToInt32(GetMember(o, "Count") ?? -1)`, where the `??` supplies the fallback
before the convert, so that sentinel really is reachable. Excluded by name, because a gate that cries wolf on
correct code is a gate people learn to bypass. Tests: `Tests/MemberReadTests.cs`, including an **oracle** test
asserting `Convert.ToBoolean(null) == false` — the premise the whole bug class rests on.

### The binding-catalog surface guard (`tools/check-catalog.sh`)

`bindcheck` (below) validates every binding **in** the catalog, so its green light is a statement about the catalog —
not about the code. On 2026-08-21 a review measured the difference and found **84 member names read by name at
reflection call sites that were not catalogued**, several on functional paths behind silent catches
(`FacingAngleOffset`, `IdleAudioEvent`, `CurrentTechnologicalEraIndex`, `BonesCount`) — the CHANGELOG had claimed full
coverage on the strength of a *hand* sweep. This guard makes the claim mechanical: it extracts every string literal
passed to a by-name reflection accessor, subtracts the catalog, subtracts an allowlist where **every entry states its
reason** (Unity/BCL names; a handful of *tolerant probes* that try several names and cope with all absent), and fails
on the rest. Pure source analysis, so it runs in the fast gate. Fault-injected on the day it was written: dropping
`BonesCount` from the catalog, and adding a new uncatalogued site, were each caught by name.

Together the two are the whole claim: **covers the code** (this) **and resolves against the game** (bindcheck).

**Its blind spots are its real failure mode, and it has had four (2026-08-22, 08-23, 08-23, 10-11).** This guard is a set of
regexes over source, so a call shape it does not match is not reported as unchecked — it is silently *not counted*, and
the pass line still says "all N catalogued" with a smaller N. Each time, the gate went green while the thing it exists
to catch sat in plain sight:

| found | shape it could not see | scale |
|---|---|---|
| 08-22 | `GetMember(GetMember(x, "Inner"), "Outer")` — pass 1 stopped at the first `)` | `TagAsAbilities`, read that way and only that way |
| 08-23 | the `CachedField` / `GFA` accessor family, newly added | 16 sites |
| 08-23 | `AccessTools.Field(x.GetType(), "name")` — pass 1's accessor list stopped at HAF's own helpers, and pass 2 gives up at the first `)` | **146 sites, 70 names** |
| 10-11 | a name that is not a literal at the call: `foreach (var fld in RenderMatFields) GetMember(ro, fld)` over a `static readonly string[]`, a `new[] { … }` loop, a local function forwarding its parameter — both literal passes see nothing and the count simply shrinks | 212 reads through 20 tables; `currentRenderMaterial` / `runTimeRenderMaterial` / `highResRunTimeRenderMaterial` / `mid`/`highResMaterialGuid` (the retexture recovery, the district albedo bind, the private-leaf clone), `Armies` / `Squadrons` (the era walk) and the middle pose slots held no catalog row |

The third was not found by the gate, by `bindcheck`, or by review. It was found by a **log line**: `allMeshNames` missed
36 times in one session, and `typeprobe --exact` then said no assembly in the game declares that field at all — a dead
probe whose fallback branch rebuilt an array by reflection and discarded it. The gate had been reporting "all 331
catalogued" while never looking at the site. Drilled by putting a bogus member name in that shape: the shipped gate said
`OK — all 331`, the widened one failed.

The fourth (2026-10-11, found by the general review's verification pass, not by the gate) was closed with a third
extraction pass, `tools/find-name-sites.pl`: every reader call whose name argument is an identifier is traced — a loop
variable to its `new[] { … }` or table, a table to its literals, a parameter to the function's callers — and a name the
pass cannot trace **fails the gate** by the function's name instead of going uncounted (`NAME_ARG_ALLOW` holds the two
genuinely computed ones, with reasons). `tools/drill-reader-gates.sh` plants all three table shapes plus one untraceable
parameter and requires each to be named.

The lesson generalises past this script: **a guard that filters before it counts cannot report its own blindness.** When
adding an accessor helper or a new call shape, add it to `extract()` in the same commit — and prefer a drill that injects
a bad name *in the new shape* over one that just re-runs the gate.

## Headless binding drift check (`Tools/check-bindings.sh` — for game updates)

A **different trigger** from the push gate: that guards HAF *code* changes; this guards *game* changes. After a Humankind
update, run:

> **How you learn a game update happened at all (2026-08-23).** Two signals, and the second closed a real blind spot.
> An update that **breaks** a binding was always loud — `HealthMissing > 0` puts a red banner at the top of the F8
> window naming exactly what broke. An update where every binding still **resolves** used to be *silent in-game*:
> `HealthSummary` was nulled, the banner is gated on `HealthMissing`, and the only trace was one log line and
> `haf_bindings_report.txt`. But resolution succeeding proves the *names* survived the update, not the *behaviour* —
> which is precisely the state where an update-caused oddity gets blamed on HAF. So an amber advisory now shows
> whenever `Application.version` differs from `GameBinding.VerifiedGameVersion`, naming both builds and pointing here.
> It is advisory by design (fail-soft) and silent on a verified build. The decision is a pure function
> (`VersionAdvisoryFor`) so it is unit-tested without a game, including the cases where it must say **nothing**: an
> unreadable version or an unpinned catalog are "no information", and a `?` in an advisory trains the reader to ignore
> the line. **`VerifiedGameVersion` is hand-updated** — bump it in the same commit as a re-verification, never before.

```
bash tools/check-bindings.sh [<…/Humankind_Data/Managed>]
```

The `bindcheck` tool (net8, `System.Reflection.MetadataLoadContext`) validates **every `GameBinding` catalog binding
against the build's assemblies without launching the game** — it reads `Patches/GameBinding.cs` directly (always in sync,
no manifest to stale) and inspects the game DLLs reflection-only (Unity's native deps don't matter). It prints
`bindcheck: N/N types | M member(s) missing` and exits non-zero on any drift, so a game patch's binding breakage is named
**headlessly** (CI-able on a version bump) instead of found by launching and reading `haf_bindings_report.txt`. It
evaluates the **derived** accessors too (`CachedDerived(... ElementType / FieldOrPropType / MethodParamType ...)`) along
the same chain the runtime walks — since 2026-08-21; before that it fell back to a bare-name lookup for them and
false-positived 7 of 12 on a clean build. Verified both ways: `91/91` clean on the pinned build, and it correctly flags
an injected fake binding — and, closing the catalog on 08-21, it caught five mis-attributions of mine before any launch
(`importAngles` on the wrong type, a member that exists on no assembly, three that live on runtime subclasses the
declared field type can't see). Its sibling **`tools/typeprobe`** (`dotnet typeprobe.dll <Managed> <Type>…`, or `--find <substring>` to list every
type/method/field/event whose name contains it — how the end-of-loading seam `LoadingScreen.VisibilityChanged` was
located for the load-tier smoke) dumps a game type's real field/property layout from the DLLs — it answered "why did `PawnFast` stay on reflection?"
(`HideFactor` is a packed property) and "where do a squadron's pawns live?" (`PresentationAirPatrolController`)
without a launch. It's the headless twin of
the in-game report — same catalog, no game needed.

## What it covers

| Function | Lives in | What's asserted |
|---|---|---|
| `ParseModels` | `UniversalInjectPatch.cs` | JSON→`ModelEntry` mapping via the generic `ToObject<ModelEntry>()`; omitted keys fall to the **shared `HafModelSchema` initializers** (`idleAltInterval` 25, `turretAxis` -1, `scale`/`brightness` 1); the **`position` Vector3** parses (Newtonsoft chokes on raw Vector3 — the strip-then-repin path is what's under test); signed GUID components; **per-object isolation** (an omitted field doesn't shift onto another model); **robustness** — garbage/empty input → empty *without throwing*; the regex fallback recovery when `JObject.Parse` rejects the document (keys entry count on `Min(pawnDescription, skel, atlas)`) |
| `ResolvePacks` | `UniversalInjectPatch.cs` | duplicate-modId reject (first file kept); `dependsOn`/`loadAfter` ordering; missing-dep skip + **transitive strand** (fixpoint); cycle → file-order + note; soft `loadAfter` to an absent modId; **stable seed order** (the invariant that keeps today's single-pack setup byte-identical) |
| `LongestMatch` | `UniversalInjectPatch.cs` | most-specific substring wins (not first-in-order); single-match fallback; no-match → null |
| `RegexStrArray` | `UniversalInjectPatch.cs` | wrapper string-array extraction; empty-item filtering; missing field → empty |
| `CoreDesc` | `UniversalInject.Combat.cs` | trailing `_NN` variant-suffix strip |
| `GuidToLong` | `UniversalInject.Combat.cs` | null / non-numeric → 0; numeric string parses |
| `EraFromName` | `UniversalInject.ScaleEra.cs` | extract `EraN` (case-insensitive, multi-digit); none/null → −1 |
| `EraAnchorFor` | `UniversalInject.ScaleEra.cs` | the Global Era Lab anchor rule — **a unit stays at 1.0 unless an authored grid cell says otherwise** (own-age-or-earlier → 1.0; later-but-unauthored → 1.0; non-positive eras clamp cleanly) |
| `GameBinding.Validate` / `Cached` | `Patches/GameBinding.cs` | the startup **reflection compatibility report** — resolves the catalog (~124 type + member bindings across the load-bearing injection path) incl. the simple-name (`Type.Name`) fallback scan, and writes a diffable `haf_bindings_report.txt` every launch; a game-update rename is *reported* (one `[MISSING]` line, headless-checkable), not silently absorbed. The report is self-validating: an added binding that isn't a real game member shows `[MISSING]` on the known-good build. |
| The four **live dials** | `Patches/DialConfig.cs` | `haf_rotortrim` / `haf_turnease` / `haf_hugterrain` / `haf_battleturn` — every known key, the shipped defaults (`lookahead` 3, `ease` 4, `cliff` 1 — not zero), the `air`→`hover` legacy alias, the **order-independent `hoverbank`→`bank` fallback**, the CSV name filters read *before* any numeric parse, CRLF, and one bad line never costing the rest of the file. Plus the reason the parse was extracted: every unrecognised line now yields a **named problem** (line number, the offending token, and the valid keys) instead of being silently dropped. See below. |
| The **per-frame pose decisions** | `Patches/PoseMath.cs` | which clip a pawn plays and where in it — the thing the player actually sees. The **proximity-weighted state vote** (`PickState`) and why it is not a headcount or a nearest-pick; the representative coming from the *winning* side; the attack window (first match, not nearest) and its unclamped `repeats` passes; the after-move / pre-move one-shots and the **never-quite-1.0 clamp** that stops a held frame wrapping to the folded pose; the nearest-fire match; the deploy ramp; the recoil sweep. And the invariant a tidy-up would break: **the three match radii differ** (state 4u, fire 4u, deploy 3u). |
| `MergeModels` | `UniversalInjectPatch.cs` | the pack **merge policy**: first-loaded keeps an undeclared clash (conflict), a declared override replaces in place, and `disabled` is honoured on every path — a disabled declared override leaves the owner in place with a named note |
| `PackTuning.Parse` | `Patches/UniversalInject.PackTuning.cs` | the three pack tuning tables (`unitScales` / `eraGrid` / `formationThresholds`) parsed from the **resolved** packs in mod order — a skipped pack contributes nothing, later-in-mod-order (not alphabetical) wins a row, and every cross-pack interaction is a named note |
| **Thread-discipline rule** | `Patches/ThreadDiscipline.cs` | **a structural test**: every mutable field on `ModelEntry` must declare `[MainThread]` / `[Locked]` / `[Concurrent]`, `[Concurrent]` is machine-checked against the field's real type (both directions), the four Architecture §2 locked fields are pinned against silent demotion, and the inherited `Haf.Schema` half must stay free of mutable collections so "config is immutable" holds by construction. Replaces the memorised four-name table; found 17 of 23 mutable collections declaring nothing |
| **Session-state rule** | `Patches/SessionState.cs` | **a structural test**: reflects over every static collection field in the plugin and fails unless each declares `[SessionScoped]` / `[SessionScoped(Manual=…)]` / `[ProcessLived(…)]`; plus the registry really clears only the registered fields of the asked scope (a fixture holder in the test assembly). This is the "every session-keyed static gets cleared on re-arm" invariant of Architecture.md §3 as code — the bug class behind the Oracle incident, the `_DRILL` pack-data bug and the tank-destroyer donor skin |
| `SmokeVerdict` | `Patches/UniversalInject.SmokeTest.cs` | the **in-game smoke harness's** PASS/FAIL rule (injection errors = a per-session ledger of named sites, once each — `500 frames of one throwing model = 1 error, named`). **Live-pawn truth** (2026-08-21): `GatherLivePawnFacts` is pure over `(descId, skeletonId)` slots + entries + the clock — a live pawn on a foreign skeleton (rendering the donor), an entry with live pawns the pose hook hasn't touched in 5 s, and a sub-pawn the scene scan sees but the walk misses are each a named FAIL; the runtime side only collects the slots — PASS iff every catalogued binding resolved, zero injection errors, the registry loaded ≥1 model, the deep per-entry checks are clean, and the live **seam write-back self-test** did not FAIL (the boxed-struct chain every runtime offset uses — the combatZ died-in-the-box class, machine-caught since 2026-08-19); each fail reason surfaced; `repointed`-zero still passes but is NOTED (vacuous coverage announces itself), uninjected entries are named with a diagnosis, and the verdict is written to `haf_smoke_report.txt` next to the load/bindings reports. **Districts (2026-08-21):** live tiles are counted from whichever ledger owns the district (isolate `DistrictModel.tiles`, scoped `ScopedState.refreshPlbcs` — the `, N scoped` suffix), and **texture health** is judged from a pure `DistrictTexState` with `texErrors` read FIRST, because both apply paths give up after 3 exceptions by latching `texApplied=true`: gave-up → FAIL (named), applied → `N/M textured`, pending → NOTE, no atlas or no live tile → not judged |

These map directly to the registry bugs this codebase has actually hit — the `ParseGuidCsv` sign bug, `LongestMatch`
ambiguity, "wrapper-parse drops overrides", the substring pawn-match — so the suite is a **regression net, not
coverage theatre**.

## Extracting logic so it *can* be tested

Most of the plugin cannot be unit-tested: it is reflection against a live game inside Unity. But the *decisions*
buried in that code usually can be, once they are lifted out of the method that does the I/O. `SmokeVerdict` was the
first extraction of this shape; **`DialConfig`** (2026-08-20) is the second, and the pattern is now the standard move:

> Find a method that mixes I/O, engine access and a **decision**. Move the decision to a pure static that takes
> plain data and returns plain data. Leave the I/O where it is. Test the pure half.

**The same move works on the editor half** — the side the 2026-09-07 review showed carries the coverage debt
(thirteen defects, nearly all in editor code; the tested plugin half came back almost clean). Editor windows can't
be referenced by the test project (they need `UnityEditor`), but a Unity-free source file can be **compiled into
the test assembly directly** (`<Compile Include>` in the Tests csproj): `editor/GlbDisconnectedParts.cs` was the
first, and **`editor/EditorRules.cs`** (2026-09-08) collects the extracted window/baker kernels — the
extraction-freshness predicate whose wrongness was review finding 2 (it silently failed for a month; nothing
crashed or logged), the Workshop's natural name ordering, and (2026-09-14) the Vehicle Lab's probe-row parser and
flat-share alias merge (`VehicleLabRules`); **`editor/QuadEstimate.cs`** (2026-09-14) holds the multi-mesh split's
quad estimator and BSP partition; **`editor/QuadPairing.cs`** (2026-12-24) holds "Pack mesh for the game": the port
of the SDK's quad pass (held to three real index lists and the SDK's own counts in `Tests/sdk_quad_counts.txt`), the
pairing order, the copy merge and its guard (which triangles are drawn, not how many), and a blossom matching checked
against a plain reference on 300 graphs. On the plugin side the same move produced `Patches/DescriptorRepoint.cs` (the
hand-prop / multi-mesh descriptor repoint — the "spike plague" arithmetic, previously inline at two sites and
reachable only with the game up) and `Patches/DistrictRules.cs` (the density auto-boost). The bar for what moves
there: logic whose wrongness is **invisible at use time**. Keep those files free of Unity types and file I/O — the
caller gathers facts, the kernel decides. And drill every kernel on arrival: each of the 09-14 ones was mutated
(an append one slot too far, tris/2, no pipe folding, a suffix strip…) and its tests went red before the PR.

The dials are the clearest case. Four `haf_*.txt` files each inlined their own `key=value` loop inside a `Poll*`
method, wedged between `File.ReadAllText`, `UnityEngine.Time` and live-pawn reflection — untestable, and all four
shared one failure: **any line the parser did not understand was `continue`d away in silence.** `radus=6`,
`hoverbanks=12`, a European `rate=1,5` — each produced a working plugin that quietly ignored the setting, with
nothing in the log. That is the "silently disarmed" class [the 07-31 audit](notes/Audit-2026-07-31.md) was written
about, sitting in the one part of HAF a user hand-edits mid-session.

The parse is now `Patches/DialConfig.cs`: text in, typed config + a list of problems out. The `Poll*` methods keep
the I/O and log whatever problems come back, so a typo now names its own line number.

### Guarding a refactor of shipped behaviour

Extracting live code risks changing it. Tests written *after* the extraction only pin what the code does now — they
would pass just as happily over a subtly wrong parser. So two extra things were done, and both are worth repeating on
the next extraction:

1. **A legacy parity oracle** (`Tests/DialLegacyParityTests.cs`). The original inline loops are kept verbatim as
   oracles and compared against the new parser over a 39-case corpus — valid input, half-typed input, CRLF, comma
   decimals, repeated keys, stray `@`. Values must match exactly; diagnostics are excluded, since emitting them is
   the point of the change. It found and documents the **one** deliberate divergence: a line like `@1=5` used to
   produce a trim with an empty bone name, and since `name.IndexOf("")` is `0` for every string, that silently
   rotated the **first bone in the skeleton**. It is now dropped with a message.
2. **A mutation drill.** Six mutations were planted in the parser and the suite re-run. Five behaviour-changing ones
   were each caught (dropping the `hoverbank` fallback → 5 failures; `only`/`skip` falling through to the numeric
   parse → 6; `lookahead` default 3→0 → 39; re-silencing unknown keys → 4; re-accepting an empty bone name → 4;
   dropping malformed-line reporting → 4). The sixth — resolving the `hoverbank` fallback inline rather than after
   the file — passed, correctly: it is a genuinely equivalent implementation, not a defect. A mutation that does not
   fail the suite is either a gap or an equivalence, and you have to tell which; assuming "gap" would have added a
   test asserting an implementation detail.

3. **An in-game drill**, because the two above are still only the suite grading itself. Six deliberately broken
   lines were planted across the live `haf_*.txt` dials — an unknown key, a comma decimal, a line with no `=`, a
   line with two, a transposed key, and a bone-less `@1=5` — each chosen to be provably **value-neutral**, so the
   dials had to keep working while every fault got named. The log showed all six warnings with correct line
   numbers, values byte-identical to the pre-change run, `reloaded 0 line(s)` for the `@1=5`, and — the negative
   control that matters — **zero warnings once the faults were removed**, proving they fire on faults rather than
   on every poll.

   **And the drill found a bug all 323 green tests had missed.** The `[Hug]`/`[TurnEase]` echo lines used plain
   string interpolation, so on a comma-decimal machine the log printed `lookahead=1,5` — the exact spelling the
   parser rejects, one line above the new warning saying *use '.' for the decimal point*. Copy a value out of the
   log back into the file and it silently dies. Fixed with `DialConfig.Inv()` and pinned by a round-trip property
   — *whatever the log prints must parse straight back* — asserted under `nl-NL`.

The rule this follows is the project's own: [review, then drill](notes/Audit-2026-07-31.md). A suite that has never
been shown to fail is not yet evidence of anything — and a suite that has never been checked against a real machine
is not yet evidence of much either. The unit tests could not have found the locale bug: they *are* the code's
opinion of itself, and both halves shared the same blind spot.

### The second extraction, and what it taught about the guard rails (`PoseMath`, 2026-08-20)

The per-frame pose decisions went the same way — `PickState`, the attack/after/pre-move windows, the nearest-fire
match, the deploy ramp and the recoil sweep, out of `StatePose`/`DeployPoseTime`/`FireOncePoseTime` and into the pure
`Patches/PoseMath.cs`. Two findings worth carrying forward:

**The oracle earns its keep on transcription, not on algorithms.** Reading the two nearest-fire call sites had
convinced me they were the same loop written twice. They are not: the recoil overlay seeded `best` with the radius
(strictly inside), fire-once seeded with `float.MaxValue` and range-checked afterwards (inclusive), so they disagree
for a fire at a distance of **exactly 4.0**. The corpus found it in seconds. Unified to strictly-inside — matching
what the other two matchers already do — and recorded as the one deliberate behaviour change, with a named test.

**A random corpus is the wrong instrument for an algorithm choice.** The mutation drill replaced `PickState`'s
proximity weight with a constant (turning the vote into a headcount) and the oracle sailed straight past thousands
of generated layouts. That is not a corpus-tuning problem: the two rules only disagree on small *unbalanced*
in-range splits, and as the sample count rises the two majorities converge, so a **bigger** corpus fires **less**
often. Widening the draw and enlarging the formations both failed to catch it; only an adversarial hand-written case
does (one sample at the pawn's feet against two at the radius edge). Two tools, two jobs — a generated corpus pins
that the code was *copied* faithfully, hand-written adversarial cases pin that it *decides* the right thing. Neither
substitutes for the other, and a mutation drill is how you find out which one you are missing.

## How it's wired

- **Framework:** xUnit, `net471` (matches the plugin), one test project `Tests/HumankindAssetFramework.Tests.csproj`.
- **Access:** the tested helpers are `internal`, exposed to the test assembly via `[InternalsVisibleTo]`
  (`Properties/AssemblyInfo.cs`). A few were bumped `private→internal` purely for this; none were made `public`.
- **`Plugin.Log`:** null outside the game, so each test class's ctor sets `Plugin.Log = new ManualLogSource("test")`
  (a listener-less source → every `LogXxx` is a safe no-op).
- **Dependencies:** needs the same gitignored `References\` DLLs as the plugin build; the test project mirrors them
  into its own bin so the plugin assembly's deps resolve at runtime. `Tests\**` is excluded from the plugin's compile
  globs so the xUnit files never leak into the plugin build.
- **The headless integration lane (opt-in):** `tools/editor_tests.ps1` runs the in-editor **BakeFeatureTest Tier 1**
  suite through Unity batch mode (`HeadlessBakeTests.Run` exits 0 on all-pass, 1 on any failure — deliberately
  binary, since exit codes wrap at 255; the log carries the per-check detail), against a modding project that
  resolves the HAF package (default `C:\Repo\ENCReload`, override with `-Project`/`HAF_UNITY_PROJECT`). It is
  deliberately NOT in the per-push gate: a Unity boot costs ~a minute and hosted CI has no licensed Unity. Run it
  before merging baker changes — the automated form of Factory-Manual §11's instruction. It refuses a project that
  is currently open in the Unity editor. Since 2026-10-02 it also runs the **Model Reader section**
  (`ModelReaderHeadlessTest`): every registry model and every GLB fixture (the script generates them with
  `fixtures.py` and passes `-hafFixtures`) read by `GlbReader`, built as Unity meshes by `ModelPreview` (the vertex
  and triangle counts must be the model's, and no Unity mesh may be left behind), written by `GlbWriter` to a temporary
  file and read back equal field by field (`HafModelDiff`) — in Unity's own runtime: the project's Json.Net 11, the editor's Mono, and the SYSTEM
  locale a batch run gets (first run: 42 files, 722 MB, read in 1.5 s, written in 1.5 s, culture nl-NL). The drills
  prove the same code outside the editor; this proves it inside.

## What is deliberately NOT unit-tested — and why

This boundary is intentional. Adding tests past it would be green ceremony that guards nothing real.

- **The runtime/integration seam** — inject, pose, muzzle, audio, districts, formations. These reflect into Amplitude
  types that only exist inside the running game process; they can't be loaded in a test host, and a fake object model
  under the reflection accessors was considered and declined (reflection is not funnelled — ~1,450 sites — and a fake
  encodes the very assumptions about the game that drills keep disproving; see Decisions.md). Their correctness comes
  from **fail-soft resilience** (per-entry try/catch, null-guards), the editor-side bake smoke/feature tests, and the
  **in-game smoke test**, which is the *right* instrument for this half because it reads the engine, not a model of it:
  - the **load tier** runs by itself once per session, on the first frame after the loading screen hides
    (`Amplitude.Mercury.LoadingScreen.VisibilityChanged`, `SmokeOnLoad = true`) — bindings, registry, clip roles,
    assets, sounds, files on disk, GPU budget, district tiles + textures, patched seams. A few ms, at a moment the
    player is already waiting; never per frame. Tagged `[load]`.
  - the **full tier** is the F8 button — load + the **live-pawn checks**: every live pawn slot carrying one of our
    descriptor ids sits on *our* skeleton (a unit rendering its donor is a named FAIL), the pose hook touched every
    entry with live pawns within 5 s, the sub-pawn walk re-audited against a full scene scan, the ObjectSpace
    write-back self-test. Needs pawns on the map and a few hook frames, hence not at load. Tagged `[full]`.
  - both write the log, the F8 panel and `haf_smoke_report.txt`; the **verdict and every classifier are pure and
    unit-tested** (`SmokeVerdict`, `GatherEntryFacts`, `GatherLivePawnFacts`, `UninjectedReason`, …) — only the
    gathering of live numbers via reflection runs in-game. Each check was earned by a shipped bug class, and each
    first in-game run has so far found a gate the check needed (retexture-only entries have no skeleton; the
    skeleton check once fired on one, and so did the live-pawn check on its first run).
  - the **rebuild → relaunch → read the log** drill is still the final word for *visual* truth (does the helicopter
    follow the terrain) — the smoke proves the engine state, not what it looks like.
- **`ParseGuidCsv`, `MakeGuid`, `EmitterName`** — build/consume Amplitude types via reflection, absent in the test host.
- **`FindEntryForUnitDefinition`** — delegates to the already-tested `LongestMatch` + `CoreDesc`; testing it would mean
  exposing the `entries` global as a test seam for ~zero new coverage.
- **Non-collection session statics** (`bool`/`int` latches like `registered`, `cachedEra`) — outside the
  `SessionStateTests` rule, which covers every static *collection*; they stay on the hand-list in
  `RearmModelRegistration`, and the registry cannot prove reset *order* either (Architecture.md §3).
- **Trivia** (`StrList`, `SanitizeFile`, one-line accessors) — too trivial to regress meaningfully.

## Adding a test

1. If the target is `private`, bump it to `internal` (never `public` just for tests) — `[InternalsVisibleTo]` handles
   the rest.
2. Only test **pure** logic (string/JSON/data in → data out). If it reflects into Amplitude/Unity, it belongs in the
   in-game smoke test, not here — and the pattern there is the same: extract the *decision* into a pure function that
   takes plain values (`GatherLivePawnFacts` takes `(descId, skeletonId)` slots, not pawns), test that, and keep the
   reflection side to a thin collector.
3. A new **smoke check** goes in the tier it can be true in: load tier if it needs only the loaded world, full tier if
   it needs pawns on the map. Gate it on what the entry *authored* (a retexture-only entry has no skeleton) and give
   it a unit test against `SmokeVerdict` before the first in-game run.
4. Set `Plugin.Log` in the fixture if the code under test logs.
5. Prefer tests that pin a **real invariant or a historic bug**, not line coverage.

See also: `docs/Building.md` (build/run), `docs/Code-Map.md` (where the tested functions live),
`docs/Framework-Review.md` (the dated changelog of what each test batch added).


### Vehicle Generate performance

`HAF_GENERATE_TEST_METHOD=RunPerformance bash tools/vehiclerig_unity_generate_drill.sh` measures the real
Generate entry point in an isolated Unity project, including a named Blender fallback when required. The default
models are Khelandion, Triconter, Saleg's Revenge and Espana, with three runs each. Override the comma-separated
recipe stems with `HAF_GENERATE_PERFORMANCE_MODELS` and the repetition count (1 to 10) with
`HAF_GENERATE_PERFORMANCE_RUNS`. Each result records elapsed milliseconds, the actual backend, fallback reason and
SHA-256 of the complete GLB; repeated runs must keep the same route and bytes. It excludes the interactive preview,
Unity startup and the final game bake. Run it without another gate or benchmark competing for CPU. Set
`HAF_KEEP_UNITY_GENERATE=1` to retain its logs and generated files.

The import's no-collapse path skips BMesh construction and decimation-only normals while retaining validation,
custom normals, vertex groups, UV merging and colour layers. Custom-normal fan walks reuse local buffers and flat
face adjacency without changing arithmetic or traversal order. Generate checks surviving, face-referenced
materials after import so known export limitations can select Blender before reduction and rigging. Ignored
unsupported materials do not force a fallback. Unit tests hold early fallback/output preservation and import
context ownership; the mesh, prep, deploy, rig and vehicle drills compare the shared optimizations with Blender.

October 18, 2026 local Unity 2021.3.1f1 / Blender 5.1.2 measurements against merged `a8fb6d6`, using the same
isolated project and benchmark (median of three runs; complete output hashes and actual backends unchanged):

| Recipe / actual backend | Before | After | Less elapsed time |
| --- | ---: | ---: | ---: |
| Khelandion (C#) | 7.25 s | 4.55 s | 37% |
| Triconter (C#) | 3.51 s | 2.44 s | 30% |
| Espana (Blender fallback) | 44.96 s | 31.70 s | 29% |

These are local measurements, including Blender on the fallback row. Startup, interactive preview and game baking
are outside this measure; machine load and Blender runtime can vary. A separate stage profile of Saleg's Revenge
went from 47.8 to 28.2 seconds, with identical GLB bytes. All 22 supported saved recipes retained their complete
GLB hashes through the native C# wrapper.


Parallel normal processing partitions vertices into disjoint ranges, with private scratch per range and shared
read-only face adjacency. Each vertex retains its original face/fan order and floating-point arithmetic; its output
corners belong to that vertex. Automatic workers run on the default task scheduler, capped at eight and the available CPUs.
Automatic processing keeps meshes below 16,384 vertices or 16,384 triangles serial to avoid scheduling overhead.
Scene mutation, naming, animation evaluation, file replacement and Unity APIs remain on the calling thread.

`ParallelNormalsTests` compares all encode/decode/fan/corner/BMesh paths against a one-worker reference, including
sharp edges, missing normals, tiny geometry, lone vertices, repeated runs and concurrent calls. Native `RunChecks`
and full `Run` repeat bit comparisons on Unity's actual worker threads for explicit 2/4/8 workers and automatic
selection, alongside Generate/preview/fallback regressions. The existing Blender parity drills also cover the shared
kernel. No editor preferences or global thread-pool settings change.

Local Unity measurements against merged `6f536b6` (PR #191), using the same isolated project and recipes, median of
three Generate runs. Every route remained C#, with identical complete GLB hashes; startup, preview and game baking
are excluded:

| Recipe (C#) | Serial | Parallel normals | Less elapsed time |
| --- | ---: | ---: | ---: |
| Khelandion | 4.76 s | 3.75 s | 21% |
| Triconter | 2.50 s | 2.44 s | 3% |
| Saleg's Revenge | 31.17 s | 19.33 s | 38% |

The gain depends on mesh size and how much time normals take. This parallelizes the pure normal kernel; it does
not parallelize Blender fallback, animation evaluation or a mesh's ordered decimation operations.

### Vehicle Generate source JPEG alpha

The production C# wrapper opts into `preserveJpegAlpha`: a JPEG's implicit glTF alpha is 1, so keeping the original
JPEG preserves material/vertex alpha without Blender's PNG re-encoding. The stage-model oracle remains strict by
default. Image names, ordering, UVs, samplers, colour factors and alpha modes/cutoffs are preserved. Shared opaque
and alpha-reading uses keep separate export image indices, matching Blender's layout.

`VehicleGenerateAcceptanceTest` decodes changed PNG/JPEG pairs in Unity and compares all RGBA pixels exactly.
`GlbDisconnectedParts.ImageEncodingDifference` then normalizes only those explicitly verified images and checks
all remaining JSON and non-image bytes, including float sign bits and padding. Native tests reject RGB changes,
lost alpha, renamed images and changed geometry; unit cases also reject missing verification and nonzero padding.
PNG-only and ordinary JPEG exports retain their byte-identical comparison. The governing format rule is in the
[glTF JPEG specification](https://registry.khronos.org/glTF/specs/2.0/glTF-2.0.html#images-jpeg).

The native animated rig wrapper opts into the same policy so the generated JPEG does not force Blender at the
next preparation step. Its `CacheRevision` changes with the policy. `BlenderRigAnimHeadlessTest` applies exact
pixel/non-image comparison when that wrapper retains an alpha-reading JPEG; its older albedo-save handling is
otherwise unchanged. Unit cases carry both MASK and BLEND models through Generate and native rig preparation.

Native atlas mesh persistence: the GLB rig is a writable prefab asset, so transient atlas-remapped mesh references
must become assets before SaveAssets/Refresh. `UniversalBaker.PersistNativeRigMeshes` stores every such SMR mesh
under the existing owned `anim/` cache, including no-UV meshes that do not appear in the preview-remap list, then
saves the prefab. Existing persistent meshes are retained. The native harness saves/reimports a two-renderer
prefab and checks both references, UV data, no-UV data and idempotence. The isolated Espana SDK smoke test enables
wave rock only in its throwaway variant and requests 20,000 triangles to stay within the fragment budget.

The JPEG-retention guard keeps the glTF 8-bit grayscale/YCbCr SOF0/SOF1/SOF2 subset; CMYK, high-precision,
arithmetic-coded and undeclared-dimension headers retain the named Blender fallback. Image acceptance checks the
actual PNG/JPEG byte signatures as well as MIME labels; a same-pixel PNG falsely labelled JPEG is a native negative case.

**Review of #185-#193, the fixes (2026-10-19).** Four reviewer agents read the nine merged PRs against the script, Blender's
sources and probes in Blender 5.1 (no P1; the findings are in docs/Review-Backlog.md). Addressed: (1) the two Lab goldens stale
by input - Espana's edited recipe, the Dragon's re-fused source - re-blessed through the isolated Unity run,
`HAF_GENERATE_TEST_METHOD=RunSaved HAF_GENERATE_ONLY=a,b HAF_GENERATE_REBLESS=a,b bash tools/vehiclerig_unity_generate_drill.sh`:
the named goldens are deleted from the drill's COPY of the project, captured from Blender, verified by a second generation on both
backends (`saved verified PASS`) and left in `$TMPD/rebless` with their SHA-256 for the user to install - the drill never writes into
the project (docs/Vehicle-Generate-Acceptance.md has the hashes); (2) the acceptance row FAILS on a Blender fallback it does not
expect - `BlenderVehicleRigInProcess.ExpectedFallback`: a source the C# does not read, nothing else - and ends with the tally of C#
passes against expected fallbacks, so lost coverage can no longer pass as a skip; (3) the vehicle drill accepts a stage 5 decline
only from the named deferral texts (`StageDrill.NamedStage5Deferral`: the two fixed ones, the shared exporter's own limits - an
image it would encode again, an extension not measured, a mode not modelled, a sampler that would run for hours -, an export shape
named not modelled; a refusal of the model's own consistency FAILS) and requires every exported GLB byte-identical (`EXPORTS ...
bytesEqual` equal to its jobs); (4) the script's Recoil `_tc` rebinding recorded as a source defect and a d6 requirement; (5) the
JPEG guard refuses an RGB JPEG (an Adobe APP14 transform 0, or 'R','G','B' component IDs without one) - decoders need not agree on
it, and production has no second decoder; (6) the Lab's five-minute deadline and a write the file system refuses end as a reported
failure (`Outcome.Error`, the old output kept), not a Blender run with a fresh five minutes; stage 2 polls the checkpoint between
the parts of a tier; (7) the quick Lab row pins route "blender" and fails on any other; (8) one normals worker's fault stops the
others at their next vertex and is rethrown as itself (eight faulting at once arrived as an AggregateException); (9) the preview
prefab COPIES a mesh that is an asset already (the GLB route's rig meshes under anim/, wiped by the next bake), and
PersistNativeRigMeshes deletes the `_rigmeshN` assets the atlas clones replaced. Also: the DONE line's gun count follows the
script's lists (Distinct printed 1 for "Tube;Tube"), the two dead `FindBlender()` emptiness checks use `BlenderAvailable()`, the
stage 4 header names the oar period. Forty-nine unit cases (the deferral texts both ways, fourteen JPEG headers, the locked output,
the expected-fallback rule, the parallel fault as itself): 2,091 tests. Not re-run here: the full vehicle drill (the gate runs it
on the push) and anything inside the user's Unity.

The critical review of PR #194 added regressions for cleanup of a native prefab containing both skinned and rigid
geometry, unused numbered meshes after a gap, source names containing deferral keywords, unrelated errors on FBX
sources, and APP14 colour metadata after SOF. The original PR failed 13 focused unit cases and three native Unity
checks. Cleanup now follows both SkinnedMeshRenderer and MeshFilter references and enumerates only owned numbered
mesh assets; acceptance requires the exact source-import fallback reason; stage 5 deferrals match complete known
diagnostic templates. JPEG classification reads through the header to the first scan and the rig-cache revision
changes with that policy. All 2,107 unit tests and isolated native Unity RunChecks pass. RunChecks also exercises
the real preview writer, verifies independent copies of every mesh, deletes the source rig meshes and reimports
the preview to verify its references survive. No user project assets or goldens are changed by these checks.

**The probe on all cores (2026-10-19).** Measured first (`VEHICLEPROBE_DEBUG_TIME=1` prints the phases on stderr, as the rig's
switch does): on the Salegs (121 MB, 3.6M triangles) the C# probe took 4.1 s - the part meshes 1.5 s wall for 5.4 s CPU (the
custom-normal walk alone ran in parallel), the visibility 1.5 s of which the BVH build 1.46 s and the rays 5 ms, the inside-out
verdict 0.7 s, all on one core; and the `big` fixture (a 72k-vertex grid, one island) took 2.5 s, 2.1 s of it in the island
walk's edge set: `HashSet<long>` with long's own hash, which XORs the halves of a packed (lo, hi) key - a grid's keys collide
into a few chains (the lesson of BlenderMesh.EdgeKeyComparer, 2026-10-16, in a file that predates it). Changed, every bit the
same: the BVH builds its subtrees on two cores per split (`Parallel.Invoke`), each subtree owning exactly 2n - 2 slots so the
numbering is the data's, with the centroid and leaf-order loops per triangle in ranges (the shape - every node's bounds, split
axis and median - depends on its triangles alone, and AnyHit asks for ANY hit); the inside-out verdict runs the parts on all
cores and a large part's faces in ranges, the island average still SUMMED in face order, the islands found by bucketing each
corner's edge under its lower vertex (a counting sort) instead of sorting every packed key; the part meshes build per part on a
worker with its own thread-static Used() cache, the per-face loops (face normals, the sharp-face test) and the per-vertex
transform in ranges past 16,384 elements, the lists sized up front and the duplicate-face test an open-addressing table of
packed 63-bit keys (a part under 2^21 vertices; the tuple set otherwise); the island walk's edge set takes PairKeyComparer.
Measured after: the 84 drill inputs (25 recipe sources, the reader and naming fixtures) 16.25 s -> 4.66 s, every one of the
12,967 probe rows byte-identical; the Salegs 4.08 -> 1.55 s (BVH 0.24 s, inside-out 0.17 s, part meshes 0.73 s - its 1.15M-vertex
hull's gather and normals are the critical path now), the Bremen 1.17 -> 0.30 s, the Espana 1.12 -> 0.39 s, the Khelandion
0.83 -> 0.24 s, the `big` fixture 2.49 -> 0.22 s. Three unit cases (the packed face set against the tuple set on a grid with
twins, the parallel BVH's rays against the plate, two box islands through the bucketed edges): 2,110 tests; the probe drill's
Blender comparison runs in the gate.

**A recipe across a fuse (2026-10-20).** `tools/recipe_migrate.py` rewrites a Vehicle Lab recipe for a fused source from
the Fuser's report: a part outside every group keeps its entry by name, a group becomes one entry carrying its members'
majority role (a mixed group, or members placed differently, is flagged and exits 3), the dials and clip settings pass
through, srcFile/outGlb point at the fused file. Six unittest cases (`Tests/test_recipe_migrate.py`, in the gate): the
kept entries and dials, a mixed group's majority and flag, differing placements, groups outside the recipe and members
new to it, a non-report input, the command's file and exit code.

**The Workshop advisor's corpus (2026-11-09, Phase 0 of [Workshop-Advisor-Plan.md](Workshop-Advisor-Plan.md)).**
`tools/advisor/corpus.py` reads every decision-bearing GLB under `D:\3DModels` with a standard-library glTF reader
and writes one row per mesh node per stage file: the probe-like features (referenced vertices, triangles, exact-weld
islands, world bounds), the marks (S/T/X), the fuse letter and group name, what the fuse report fused the part into,
and the recipe's role, visibility, flip and placement, joined by node index and unique name as the Workshop resolves a
sidecar. `evaluate.py` scores proposers on held-out models. `Tests/test_advisor_corpus.py` (in the gate) builds a model
folder from scratch - a raw GLB with duplicate names, a split GLB whose children share one POSITION accessor, a fused
GLB, every sidecar, the fuse report and a recipe on the fused file - and checks every join against a known answer, the
Cutter's `_2` renaming and the Blender probe's `.001` naming side by side, a refused sidecar line, the second model's
`B_` parts, the metrics on populations small enough to do by hand, and that a proposer module loads by path. An
independent review added the shapes the real corpus had and the fixture lacked: a LINES mesh (blocked as the Workshop
blocks it, no islands, the tool's own `auto_mark`), a three-triangle part whose X is the user's, a node cycle and a
three-value matrix (one report line each, not a dead run), sidecar lines the Workshop skips (BOM, spaces, a letter
outside A-Z, a v2 line without an index), a part in two fuse groups, a recipe without parts. The PR #271 review adds
held-out label/dial isolation, fold mutation isolation, ASCII Int32 index boundaries (including long tokens), refusal
of ambiguous legacy numeric name suffixes, and cache invalidation for equal-size edits within a second: 35 cases.
Held-out proposer inputs use explicit feature allowlists; saved answers stay available only for training and scoring.
Phase 1's Split proposer (`tools/advisor/proposers/split.py`) adds the port of the probe's 1 % distance merge and its
tests - two islands within one percent of the diagonal merge and far ones do not, two elongated islands chain only
when colinear and a blob merges on a vertex within reach while one hovering over a dash's middle does not, a single
island skips the merge, the principal-axis aspect of a dash against a square - and the proposer's: the rule learned
on labelled rows and applied to rows without truth, a blocked part never proposed, nothing proposed for other tasks,
the feature/label partition of every corpus column (the allowlist had silently stripped the new columns once), a loud
failure on rows without the features, F1 and F0.5 by hand. PR #273 review adds abstention when no grid rule finds a
training split (including empty training data), and CLI reruns that clear stale proposals for small or blocked parts,
refresh an old positive file after the rule stops firing, and leave live marks untouched: 45 cases.
The visibility step (`tools/advisor/probe_vis.sh` + `ProbeVis.cs`: the Lab's probe over every corpus file, joined by
`corpus.py --probe`) adds a second folder fixture with a probe table written against the fixture's own file identity:
the table read with its FILE/PART/FAIL lines, a node's loose parts folding to one verdict (external when any escapes,
flips summed, the bone carried), a stale file (size or write time changed) falling back and reported, the recipe's
verdict checking the join without overwriting the probe's (agree / differ / the Lab's -1 counted), a deletion at the
split file carried back to the same-named same-sized part at the raw file as `mark_later` (not to a part the raw file
splits, not to a later part of another size, not to the later file itself), the delete population counting it, the
`--list` of files, the CSV round trip of the new columns. The deletion proposer's: the two thresholds learned from
interior fittings and exterior rivets against kept fittings and a kept interior deck and applied without truth, the
size relative to each file, ties to the stricter rule and abstention, a loud failure on rows without the features or
without a verdict (a corpus exported without `--probe`), and the one proposals file two proposers share by letter: 58 cases.
The review of the PR (rounds of independent reviewers verifying by execution, then planting each fix's defect against
the tests) added 15: the carry-back rules on a third fixture of six files in two folders (only stage tokens extend a
stem, `HMS` to `hms_cut_split` but not to `hms_v2_split` nor to another folder's chain; a file of the same stage is not a
later file; an unnamed `node N` is never the same part; a part absent later is not inferred deleted; a part marked here
is not touched; a part marked X at one later stage file and listed unmarked at another of the same or a higher stage
carries the X and is reported as a conflict; a file judged only at a later stage is in the delete population), a
relative `--models` root listing and joining the same absolute paths, a repeated FILE line and a probe node the file
lacks reported, an empty table still writing the summary; and on the proposer: ties scored as exact fractions (two rules
at 5/12 each, the stricter one wins; the float formula put the looser one a last bit ahead), a zero threshold switching
its clause off (a zero-extent part is not "under 0"), a held-out model without a verdict (or only the Lab's -1)
abstaining with its reason instead of aborting every fold - and the evaluator naming that fold with its positives - a
fold with some blank verdicts still running, the abstention when a training deletion exists but no grid rule reaches
it, the write-time half of the staleness check, the CLI leaving the user's S, T and fuse-group parts alone, saying which
proposals the user already deleted, under `--write` refusing a models root without the model's folder and leaving the
proposals files alone when it could not look, and the proposals file keeping hand-added `#name|` lines and refusing one
saved in another code page: 73 cases. Round 3 (the workflow run end to end on a scratch tree) added the one case its
defect needed: a proposer's abstention note on one task is not printed under another task's table (the delete
proposer serves no split task; its last-rule note from the delete fold leaked there), and a blind read of the diff two
more: a blocked mesh's box is empty cells (it was nan and -inf under a translated node), and a part whose size is not
known - empty, nan or an infinity - is never a deletion candidate nor its file's extent: 76 cases.
The 2026-11-10 review adds three cases (79 total): each individual dimension must be finite and nonnegative;
conflicting letters for the same canonical node index are refused in either proposer order with the old file
unchanged; and an encoding failure during a write preserves all previous proposals and leaves no temporary file.
The Split proposer's second route (2026-11-14) adds three (82 total): `island_shapes` counts different things, not
islands (four identical windows are one shape; a copy turned a quarter or 2 % larger is the same thing, one 10 % larger
or with another triangle count is not; a blocked mesh has none) and every row carries its file's mesh-node count; the
route is learned when it beats the first rule on the training rows and only then (a bag of different shapes in a small
file is proposed; identical windows, the same bag in a file of thousands, a part of one merged island, a blocked part
and a part whose file's node count is not known are not), and a later call's note carries no route from an earlier
one; ties go to the stricter pair and a node limit of 0 means any file. Seven planted defects (the shape clause
dropped, a tie taking the route, ties to the looser pair, an unknown node count passing, unsorted extents, the
triangle count ignored, a wrong node count) each fail a case. The review of PR #282 adds two (84 total), both
reproduced first: fourteen flat windows, half of them stood up with a 1e-7 wobble in the thin axis, are one shape (two
before: a thickness of exactly 0 against the rotation's rounding fails a purely relative tolerance; an extent near
zero is now compared against 5 % of the island's size); and the shape count comes from a logarithmic grid of 27
lookups per island that must equal the plain all-pairs greedy count on 60 random populations sitting on cell edges,
on the flat floor and at zero, with 20,000 different islands counted inside a time bound (0.08 s measured; scanning
every group took 5.12 s on the reviewer's 4,000-triangle file). Planted: the flat floor dropped, the neighbouring
cells not searched, flat extents not clamped into the floor's cell - each fails; cells a quarter as wide change the
count on 53 of the 60 populations.

The critical review of PR #195 added a high-valence cone, tiny loose parts and non-polygon primitives. Matching every
pair of edges in one lower-vertex bucket made a 32,000-face fan take 3.90 s against 9 ms before the parallelization.
Buckets of up to 16 edges keep the small fast path; larger buckets sort their higher endpoints and join adjacent
matches, preserving the minimum-face island roots and face-order sums. The same fan now takes about 5 ms. The
64,000-face cone test checks both winding verdicts within a generous five-second regression budget (the original
pairwise implementation took about 30 s for both; the fixed test takes about 28 ms).

Loose parts no longer reserve triangle/material/hash buffers for the entire source primitive: the initial estimate
is bounded by the selected vertex count, with lists and the packed face set growing as needed. A one-face part from
a million-face primitive allocates 12.00 MB instead of 44.78 MB; the existing full-vertex rank lookup remains. Points
and lines reserve no face buffers. Per-thread allocation guards cover both cases, and a dense selected mesh with
560 unique faces over 16 vertices checks packed-set growth, first-twin retention and tuple-set parity. Six of the
seven new unit cases fail on the original PR; all 2,117 tests pass after the fixes. The normal probe drill continues
to compare the rows against Blender under the full pre-push gate.


### Vehicle Probe allocation performance

Probe gathers positions and file normals directly into flat float buffers in Blender's frame. It blends a skinned
vertex's matrix once for both position and normal, with scratch owned by the part worker; the shared joint tables
remain read-only. Posed bounds and rig reports reuse matrix/vector scratch, and meshes without file normals use
flat face adjacency instead of a list per vertex. The float/double arithmetic and face/fan order stay unchanged.
The shared skinning caller in Generate uses the same allocation-free vertex path.

`VehicleProbeAllocationTests` guards allocation budgets, both influence sets, zero-weight recovery, mixed skinned
and unskinned primitives, private scratch across concurrent workers, and generated/lone-vertex normals. The existing
Blender mesh tests still compare float bits. An x64 .NET Framework allocation check of 20,000 posed vertices drops
from 4,640,232 to 480,360 bytes (the latter includes the required output buffer); generated normals for 30,000 vertices
without file normals drop from 3,120,256 to 840,320 bytes. These are isolated kernel measurements, not whole-probe
allocation totals.

For repeatable timings, run `bash tools/vehicle_probe_performance.sh <file.glb> [...]`. Set `HAF_PROBE_PERF_UNITY=1`
to run in an isolated Unity editor project, and optionally `HAF_PROBE_PERF_OUT=<new directory>` to choose where the
compiled harness, results and editor log are retained. The default host is x64 .NET Framework. Each file receives
one warm-up and five measured reads/probes, with a full collection before each run. The benchmark reports separate
probe and read-plus-probe medians, collection counts, and hashes covering all rows, bounds and preview mesh buffers.
Hashing, forced collection, Unity startup and interactive preview are outside timing. Run without a competing gate
or benchmark; the harness fails if output changes between repetitions, and compare hashes between builds as well.

October 20, 2026, Unity 2021.3.1f1, against `21014c1` (merged PRs #195–197), same four source files and harness,
median of five measured runs after one warm-up:

| Source | Probe before | Probe after | Read + probe before | Read + probe after | Less total time |
| --- | ---: | ---: | ---: | ---: | ---: |
| Saleg's Revenge | 3.264 s | 2.927 s | 3.784 s | 3.433 s | 9% |
| Khelandion | 0.777 s | 0.723 s | 0.888 s | 0.831 s | 6% |
| Triconter | 0.400 s | 0.369 s | 0.451 s | 0.421 s | 7% |
| Dragon | 0.484 s | 0.434 s | 0.574 s | 0.522 s | 9% |

All four output hashes match between the builds and across all repetitions, including every mesh's positions,
normal rays, preview normals, local positions, UVs, triangles and material indices. These timings use Unity's actual
64-bit Mono runtime; the earlier PR #195 standalone drill timings use a different host and are not directly comparable.
The standalone x64 .NET Framework check also retained all four hashes and reduced probe medians by about 5–10%.


The rig-animation drill's GLB SHA corruption check uses a separate image-free export and an intact control for that
same job. Registry order can otherwise select a re-encoded albedo whose complete file bytes are intentionally not
compared, making a valid-but-changed SHA an ineffective negative test. Other stage and export mutations retain the
albedo-bearing control; the hash check remains mandatory.

The re-encoded image's bytes stand in (2026-11-07): the whole-file skip above is gone. `GlbRowsCompare` takes the bytes of an
image whose encoding is Blender's (a JPEG albedo's PNG re-encode, `bytes == null` in the export's image rows) out of Blender's
own file - the rig drill hands every shard's work directory through `RIGANIM_GLB_DIR` (the dump writes `<key>/<key>.glb` there,
and the directories are part of the oracle's record, so replay has them) - builds the port's file with those bytes in place
and compares it whole: the JSON, every other buffer view, the lengths and the SHA-256. Without the file at hand the skip stands,
counted by name; a file whose image count differs or whose image has no bytes is a problem, never a skip; the stand-in is undone
after the comparison so the export's own rows say what the port knew. The shell requires every exported file compared whole
(140 of 140; 9 of them with an image Blender re-encoded, its bytes from Blender's file), and the sha tamper has a second control and copy on an image-bearing export
(`S5_XGLB_sha_image`, `jobs_sha_img.txt` / `intact_sha_img.txt`), beside the image-free one. Unit cases: Blender's bytes stand in
and a flipped byte outside the image is a difference; an image count that differs is a problem; no file at hand is the counted
skip. 2,579 tests. The plant (the old skip back) FAILS the drill: 131 of 140 exported files compared whole. The vehicle rig drill hands no file and had
no such leave (110 of 110 exports byte-equal); the deploy export drill hands its file and takes the same path.

PR #262 review (2026-11-08) closes two remaining gaps. An unknown image's IMG hash was copied from its own row even with
Blender's file available, so changing that hash alone still passed. It must now match SHA-256 of the actual borrowed image.
The temporary image list is restored in finally: a second missing image previously returned with the first image still
substituted. Both regression cases failed before the fix; all 2,581 tests pass afterwards. The image-bearing controls now
select fx_f_review_jpeg explicitly and require nonzero borrowing coverage, ensuring they exercise re-encoding. In addition
to S5_XGLB_sha_image, S5_XIMG_sha_reencoded changes only the JPEG fixture's exported IMG hash; both must fail while their
intact control passes. The live drill now checks 102 kinds of damaged evidence.


### Native kernels

The probe's three heaviest kernels run as C++ since 2026-10-21: the custom-normal encode and decode (the fan walk of
`VehicleProbe.CustomNormals.cs`), the visibility BVH's constructor and BuildPartMesh's world transform
(`VehicleProbe.Visibility.cs`). The sources are `native/hafkernels.cpp` and `native/hafnormals.cpp`, built by
`bash tools/build_native_kernels.sh` (WinLibs g++, `-O2 -ffp-contract=off`, cosf/sinf resolved from ucrtbase.dll at
load as BlenderTrig does) into `editor/Plugins/x86_64/hafkernels.dll`, an Editor-only x86_64 native plugin of the
package; `editor/HafNativeKernels.cs` loads it, checks its version and validates every input the C++ will index (a
malformed input throws the managed twin's IndexOutOfRangeException instead of reading past a buffer). Each kernel keeps
its managed twin, which is the specification, the oracle and the fallback: no DLL, a 32-bit host, a wrong version or
`HAF_NATIVE_KERNELS=0` keep the C#. `HafNativeKernels.Status` says which path runs NOW (since 2026-10-28 it reports
"managed (switched off by the caller; loaded: ...)" while a caller holds `Available` off with the DLL loaded, so a log line
written during the Bake Tests' C# pass cannot claim the native path; `LoadStatus` is what the loader found); the probe benchmark and the native
kernels drill print it as a KERNELS line. The decode with a sharp-edge set (the weld tiers, BlenderVehicleRig.Stage2) is
not ported and stays managed. The build is deterministic (no timestamps, fixed image base and random seed, stripped;
`native/deterministic.py` zeroes the export directory's stamp and the checksum), so a committed DLL can be held to the
sources byte for byte. A native DLL loaded by the Unity editor is never unloaded: a rebuilt DLL takes effect after an
editor restart.

**The Bake Tests' Kernels dropdown** (2026-10-28, user: "it should now also test with c++", "make it configurable with a
combobox"). The window ran whatever `HafNativeKernels.Available` held, and the report never said which: the 2026-10-28
run that went green on 252 rows had run native (the Generate lines in the actions log said so), but a stale DLL or a
missing plugin would have made the same rows a managed run that still passed. `editor/BakeTestKernelPlan.cs` (pure, held by
`Tests/BakeTestKernelPlanTests.cs`) turns the dropdown into passes per row: *C++ kernels (native)* runs the rows as before
and, when the DLL did not load, runs them managed with `[C# only: the C++ kernels did not load]` in their titles; *C# only
(managed)* switches the kernels off for the rows that can reach one (`[C# only]`); *Both - kernel rows twice* runs each of
those rows with the kernels (`[C++ kernels]`) and then with the twins (`[C# only]`), two sections in the report, each against
the same oracle, retaining that row's structural, summary, tolerance or byte comparisons. The rows that
can reach a kernel: both smoke rows and the Blender + animation options (UniversalBaker's in-process prep), the Model
Workshop (fuse), the raw-rig control and registry conversion rows, the in-process prep, deploy conversion and rig slim
(normal encoding and decimation), the GLB rig route, the probe preview, the Vehicle Generate
acceptance. The two Vehicle Lab golden rows pin Blender and run once with plain titles. Use the Vehicle Generate
backend acceptance row to exercise C# Generate. The switch is set between rows on the main thread (no row's workers are alive then)
and restored after the run. The first row, *Do the C++ kernels load?*, reads `HafNativeKernels.LoadStatus`: PASS for native,
FAIL with the reason and the remedy otherwise, SKIP only for `HAF_NATIVE_KERNELS=0`; the report header carries
`Kernels: <mode>; loaded in this editor process: <status>`. Not covered: a direct native-versus-managed byte comparison
inside the window. Each pass retains its row's existing oracle: smoke tests validate assets, Workshop goldens hold
summary lines, preview comparisons use tolerances, and Generate backend acceptance compares GLB bytes (or its documented
pixel comparison). A written GLB that requires an extension the reader does not implement (an .fbx's texture placement written as
`KHR_texture_transform`) is read for its structure with its `extensionsRequired` set aside and compared by its bytes; identical files
pass, different or damaged ones fail, one left on one side only fails (2026-12-09: BARBAROS_FBX's two outputs - Blender's on both
sides, the C# run falls back for any texture placement - threw in the reader and failed the row). Two green passes establish those checks; summary or tolerance matches do not establish byte equality.
The kernel mode retains each row's Blender/C# backend choice; dedicated in-process and Generate acceptance rows provide
explicit C# coverage. Some rows validate cached assets or report named fallbacks, as their bodies describe.

Review of PR #218: `tools/bake_tests_kernel_unity_drill.sh` executes the actual runner in a separate temporary Unity
project, with synthetic rows isolating mode control from the heavy bakes. It loads the packaged native DLL in one editor
process and uses `HAF_NATIVE_KERNELS=0` in another. The initial harness failed five assertions with the DLL loaded and one
with it disabled: Blender-only Lab rows were mislabeled/repeated, and a caller-disabled switch was mistaken for a failed
load. Planning now uses the immutable loader status and restores the incoming switch; non-kernel rows retain that incoming
state. The drill checks mode ordering, live backend status, distinct persisted reports, a non-kernel row after managed
passes, row exceptions and cancellation. A second registration counterexample found three omitted native-capable rows:
the raw-rig control/registry bakes can encode normals through `BlenderReduce`, and the in-process deploy row through
`BlenderDeploy.ImportedMesh`. They now participate in kernel mode selection, with all three registrations checked by the
Unity drill. Both process configurations now report zero failures, and all 2,240 unit tests
pass. The deliberate-disable warning also agrees with the loader row's SKIP verdict.

Why: the same C# runs 2.5-3.4x slower on Unity's Mono than on the .NET Framework's JIT, and the fan walk was 90% of the
part-mesh CPU. Measured 2026-10-21 with `tools/vehicle_probe_performance.sh` in Unity 2021.3.1f1 (`HAF_PROBE_PERF_UNITY=1`),
median of five, every output hash equal between the managed twins and the DLL on every run:

| Source | Probe, managed | Probe, native | Read + probe, managed | Read + probe, native |
| --- | ---: | ---: | ---: | ---: |
| Saleg's Revenge (3.59M tris) | 2.864 s | 0.865 s | 3.335 s | 1.339 s |
| Khelandion (622k tris) | 0.749 s | 0.236 s | 0.856 s | 0.340 s |

Per kernel on the Saleg's in Unity (CPU, summed over the part workers): encode + decode 5,404 ms to 586 ms, the BVH
build 572 ms to 146 ms, the world transform 150 ms to 19 ms. On the x64 .NET Framework host the whole probe gains 1.8x
(1.157 s to 0.643 s).

**The collapse** (the prep's `BlenderDecimate.Collapse` over a BMesh, `native/hafdecimate.cpp` through
`HafNativeKernels.Collapse.cs`, 2026-10-21): the double quadrics, BLI_heap with its insertion-order ties, the degenerate
checks, bm_edge_collapse's disk and radial edits and the custom-data walk (UVs, byte colours, vertex groups) ported step
for step. The BMesh arrays are pinned and edited in place (the collapse creates no element), the alive flags cross as
bytes, the layers as pinned pointers, the vertex groups as CSR in and through a handle out. Link validation rejects
missing required links and references to dead elements before entering C++; optional empty disk/radial heads remain
valid. DLL version 3 also returns each element pool's death order to the managed BMesh, preserving slot reuse if the
mesh is edited again, including after cancellation. The checkpoint (the Bake Tests' cancel, PrepInProcess's deadline) is polled
from inside the native loop through a callback at every collapse, as the twin polls it (measured: 2.6 million reverse
P/Invokes on the Saleg's cost nothing visible, 11.70 s against 11.74 s at every 16th), with the BMesh's counts current
when it runs, and every 1,024 faces and edges during quadric construction; what it throws stops the collapse there and
is rethrown after the arrays and free lists are copied back, so
`BlenderPrepTests`' cancel and timeout cases hold for the native path too (a first cut polling every 16th collapse
overshot their small grid and failed them). Measured before the PR #201 review fixes on the Saleg's to 24,000 triangles,
the written GLB byte-equal on
every run:

| Host | Prep, managed | Prep, native | Collapse alone, managed | Collapse alone, native |
| --- | ---: | ---: | ---: | ---: |
| Unity 2021.3 Mono | 21.2 s | 13.8 s | 14.2 s | 9.2 s |
| .NET Framework x64 | 13.7 s | 11.4 s | 10.0 s | 8.4 s |

The native figures carry the per-collapse checkpoint callback (2.6 million reverse P/Invokes; 13.4 s without it in Unity).
After the review fixes (DLL version 3), one Unity 2021.3 smoke run per route on the same Saleg's input to 24,000 triangles
took 23.319 s managed and 13.653 s native. Both made exactly 2,640,592 checkpoint calls and wrote the same GLB
(SHA-256 `9a2cd7aa3e6b95abe7a15e7f1fbbe6917b63122fabfd4e9f24b6dc8aa46a7cdf`). This is a single-run regression check.
The collapse is bound by memory latency (a 5-million-node heap and random walks over the link arrays), not by code
generation: the native loop runs at the .NET JIT's speed, 1.6x Mono's. The rest of the prep (the layout, the exporter's
mesh layout, the GLB assembly) is managed and now the larger half of the Unity prep time.

Guards. `Tests/NativeCollapseTests.cs` (24 cases) reduces a textured two-material grid with holes and a skinned one
with two joints through BlenderReduce both ways at two ratios, jittered and as a regular lattice (identical quads:
equal costs, so the heap's insertion-order tie-break decides), and compares the whole result (positions, faces, edges,
materials, sharpness, UV and colour layers, vertex groups) bit for bit. Imported colours are included only when
BlenderColor.TableKnown; a separate direct BMesh test compares point/corner byte-colour interpolation on every CPU,
so an unmeasured CPU neither skips the collapse comparisons nor loses colour coverage. Further cases reject corrupt
and missing required links before C++, compare checkpoint schedules across multiple construction batches, and edit a
reduced or cancelled mesh again to check vertex/edge/face/loop slot reuse. All 2,156 unit tests also pass with an
unrecognized PROCESSOR_IDENTIFIER. Planted against the original seven cases in the C++: the boundary weight halved
fails four cases, the flip check loosened fails two, the heap's
tie-break turned the other way fails the two lattice cases and none of the jittered ones (which is why the lattice is
there); OptimizeEps off by 100x fails none - the grids give no optimum with a determinant in that band - and the
byte-equal Saleg's and the drill's 46 sources are what hold that constant. The native kernels drill's PREP
line (HAF_PROBE_PERF_PREP=1 in the benchmark harness: the in-process prep to a third of the triangles, the written GLB
hashed) is compared the same way as the probe hashes, on .NET for every file and in Unity's Mono for its sample.
`Tests/NativeKernelsTests.cs` (twelve cases) runs both twins in one host on meshes built to reach every branch the
C++ ports - file normals and none, the clamp and the true-normal fallback, sharp faces, cyclic and open fans, lone
vertices, partially NaN file normals (preserving the managed geometry-normal fallback), a mirrored sheared matrix, and
sizes above both sides' parallel thresholds - and compares the shorts, normals, the BVH's slots and verdicts and the
transformed buffers bit for bit; the DLL is copied beside the test host and a host that cannot load it FAILS the first
case, never skips. Planted against the original ten-case suite: `HAF_NATIVE_KERNELS=0` failed that case
(1 of 10); a DLL built with LNOR_TRIGO off by 1e-3 failed six of ten. The push gate's native kernels drill
(`tools/native_kernels_drill.sh`) probes every reader fixture and every recipe source twice - the managed twins and the
DLL - through the benchmark harness and compares every row, bound and preview buffer hash (46 files on 2026-10-21, probe
sum 3,090 ms managed against 1,910 ms native on the .NET host), requires each run to SAY which path it took, and
runs the same harness in UNITY'S MONO (an isolated batch project with the DLL under Assets/Plugins/x86_64 and the
package's .meta, every fixture and the three smallest recipe sources, natively) and holds those hashes to the managed
ones, and rebuilds the DLL from `native/` to compare it with the committed one (a SKIP without g++, after the hashes
compared). The Unity leg exists because the first push of this change passed every .NET-side guard with wrong editor
output: a `bool[]` parameter marked `MarshalAs(LPArray, I1)` crosses one byte per flag on the .NET Framework and four
on Unity's Mono, which ignores the sub-type, so the C++ read every fourth sharp-face flag and the Khelandion's and
Triconter's hashes differed in the editor only. The flags cross as a `byte[]` now; the drill's Unity leg fails on the
old shape. The Blender-parity drills (vehicle probe, prep, decimate, deploy, rig_anim, vehicle_rig) copy the DLL beside
their exe and so hold the native path to Blender; the managed twins stay drilled by the native kernels drill and the unit
tests.

**The fuse's column and twin census** (`native/hafcolumn.cpp` and `native/haftwin.cpp`, through
`HafNativeKernels.Column.cs` and `HafNativeKernels.Twin.cs`, DLL version 4, 2026-10-25). Measured first: on the Saleg's
Revenge in Unity, a fuse of 600,000 triangles spent 6.2 s in "sheets" (reading every other node of the file as an
occluder, registering 3.4 million triangles into the column grids, and the vertical exposure rays) and 4.8 s in "twin
stats" (every face's nearest facing-back twin). Two pieces run natively now. The column grid and its query: the C++
registers the occluder corners and the group's faces exactly as BuildOccluders does (the finest rung a triangle fits,
the sliver drop on rung 0, the candidates of a cell in registration order through a stable sort) and walks the same
rungs, candidates, rejections and Moeller-Trumbore arithmetic; the managed dictionaries are not built then. The twin
census: the same grid (the median-size cell, the 40-cell cap, candidates in face order), the same float prefilter and
double tests, the 27 cells in the same order, the first of equal distances kept. The fuse still chooses the cell, the
reach and the pad and reads the three result arrays as before. Not ported: reading the occluders from the file, and the
side view (`ExposedFromSide` and its grid), which stay managed. The column index pins the occluder and face corners (a
quarter of a gigabyte on the Saleg's) and owns the C++ ladder: PlanFuse releases it when the plan ends, on every exit,
and the finalizer is only a backstop; the twin census runs on the caller's thread below 16,384 faces (both from the
review of PR #202). The test counts owner releases against builds: a live-instance count passed a planted leak, because
the finalizer had already run.

Saleg's Revenge, the Bake Tests' selection rule, the written GLB byte-equal managed and native on both hosts:

| Host | Fuse selection | Managed | Native | Twin stats, managed | Twin stats, native |
| --- | --- | ---: | ---: | ---: | ---: |
| Unity 2021.3 Mono | 150,000 triangles | 6.18 s | 5.01 s | 1.26 s | 0.36 s |
| Unity 2021.3 Mono | 600,000 triangles | 14.32 s | 9.30 s | 4.75 s | 1.38 s |
| .NET Framework x64 | 600,000 triangles | 7.96 s | 6.72 s | 2.24 s | 1.29 s |

Guards. `GlbFuseTests` (88 cases) runs on the native path wherever the DLL loads, and a new case fuses a deck under a
frame of other nodes, doubled and open boxes, inward and outward boxes, both ways, compares the written bytes, and
asserts the native column was asked and the native census ran. Planted in the C++: other nodes never occluding fails
8 fuse cases, a tenth of the twin reach fails 5. Three tolerance plants pass the fixtures (a barycentric slack of 0.2,
a twin that must lie within 8 degrees of the normal, a facing test of -0.80); their geometry is too clean to tell the
tolerances apart, and the 21 recipe sources of the Workshop golden drill are their check: the wide slack changes 6
rows, the stricter twin direction 10, the looser facing test 6 (beside the two stale rows below). The Workshop
golden drill compiles the wrappers, copies the DLL beside its exe and prints which path ran; on 2026-10-25 its 20 rows
with current goldens equal them both ways, and the Espana's and the Dragon's rows are stale by input on master as well
(both sources re-fused on 10-18 and 10-19, after their goldens of 10-12).

**The occluders read once per fuse** (`GlbDisconnectedParts.Occluders.cs`, 2026-10-26). Measured first on the Saleg's
Revenge fused whole (22 groups, 707 parts, 3.9 million triangles in the file): 1,888 s of stage time in the editor, 836 s
of it "sheets", and the SMALL groups the slowest there - a six-part group spent a minute on the exposure stage, a
152-part group ten seconds - because each group read every other node of the file as its occluders, and FuseGroups
plans its groups at once: 84 million triangles read in 22 parallel copies of 700 MB. The file's nodes are read once
now, lazily, under a lock, one array of world-space corners per node; a group sees the nodes that are not its own as
segments in node order, so triangle t of its occluder set is the t-th across those segments and the registration and
candidate order every verdict reads is exactly what the per-group read produced; the managed walk indexes the
segments through a prefix table and the native ladder (`native/hafcolumn.cpp`) takes the segment pointers, nothing
copied per group. A group's bounds are those of the nodes it sees (the per-node bounds merged), never its own pre-weld
corners, because the skin and the cell size follow the bounds. Unity 2021.3, the same 22-group job through the
benchmark harness, hash unchanged: wall 148.7 s to 117.9 s, the sheets stage summed over the groups 769 s to 517 s;
the x64 .NET host 86.7 s to 71.3 s, the galley's 15-group fuse 21.3 s to 18.4 s. What bounds the wall now is the
largest group's own chain (gather 65 s and weld 38 s on its 9.7 million vertices), and the side grid is still built
per group. Guards: `GlbFuseTests` checks the view directly (segments in node order, the corner numbering, the bounds
from the other nodes alone, one read shared) and fuses two groups through one read against each group fused alone;
the 15- and 22-group jobs above hash as before on both paths; the Workshop golden drill's rows are unchanged.
Review fixes: the segmented column entry changes the native ABI and requires DLL version 5. An already-loaded version 4
selects the managed fallback until Unity restarts; version 4 code likewise declines the new DLL. A cache serving one
group skips that group's source nodes entirely, avoiding an unused copy of their corners; this applies to both
`FuseNodes` and a one-job `FuseGroups`. An allocation regression uses 120,000 excluded triangles and permits the file
parse and fixed scratch, while rejecting an expansion of the excluded geometry. Shared-group parity runs on both backends.

**The groups' schedule** (`FuseGroups`, 2026-10-26). Every group of a fuse used to start at once. Measured in Unity on the
Saleg's Revenge fused whole (22 groups, 705 parts): its largest group took 52 s fused alone and 112 s beside the other 21
(its gather 6 s alone, 65 s there), because the groups starve each other of the editor's stop-the-world garbage collector,
not only of cores. A parallel gather inside a group was tried first and measured: the gather of the largest groups fell
25-30 % and their weld, untouched, grew by the same amount, the wall 3 % - the waiting moved, it did not go away. A few
workers now take the groups largest first (by part count, ties by group order) from one queue, a quarter of the logical
processors and at least two (`FuseGroupWorkers`, 4 on a 16-thread machine). The same job at each limit, Unity 2021.3,
written bytes identical at every setting:

| Groups at once | 22 | 8 | 4 | 2 | 1 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Saleg's Revenge, 22 groups | 123.9 s | 93.0 s | 88.1 s | 131.3 s | 225.2 s |

The galley's 15 groups: 24.6 s all at once, 24.8 s four at a time. Each group's plan is its own (the occluders it reads
are shared and read-only), so the order cannot change a result; the mirrored-verdict re-plans use the same schedule and
read the first plans' names and nodes. A failure is kept per group and the first in GROUP order is thrown, as before.
Guards: `GlbFuseTests` writes one eight-group fuse with one, four and eight workers and compares the bytes, and makes the
largest group fail first in time while an earlier, smaller group also fails - the earlier group's error must surface
(planted: reporting failures in run order fails it).

**The gather's and the weld's flat tables** (`GlbDisconnectedParts.Weld.cs`, 2026-10-27). Measured first with an allocation
census (`AppDomain.MonitoringTotalAllocatedMemorySize` per stage, one group at a time, x64 .NET): the 22-group Saleg's fuse
allocated 48 GB, 13.0 GB of it in the gather and 4.3 GB in the weld (14.9 GB in "sheets", 7.8 GB in the per-group JSON parse,
both left for later). The largest group's gather alone allocated 3.7 GB for 9.7 million vertices: a `double[]` per normal, per
UV and per extra attribute of every vertex, an empty `double[][]` per vertex even without extras, and every list doubling
itself on the way. The weld bucketed its vertices through a `Dictionary` of cell -> `List<int>` and the twin pass its faces
through a `Dictionary` of class triple -> `List<int>`: a List object and a growing array per cell and per face. Now the gather
counts the accessors first and sizes every list once, reads each element into one reused buffer, keeps UVs as two doubles per
vertex and each extra attribute as one flat list plus a carried flag (an attribute first seen on a later part is padded back
over the earlier vertices); the weld's grid is one packed long per vertex (the cell coordinates relative to the lowest cell,
at most 21 bits per axis since the cell is at least a millionth of the longest side; a model whose cells do not fit 63 bits
keeps the three coordinates and compares them, `Wide`) over a counting sort by bucket, each bucket's members ascending; the
twin pass is a chained index over the sorted triples, each chain ascending. Ascending is the order the Lists held, so every
union and every pairing happens as before: both jobs hash exactly as on master in both hosts. A first grid with a linked chain
per bucket and three long compares per member was faster on .NET and 30 % SLOWER in Unity's Mono (the galley's two weld passes
9.9 s and 9.4 s -> 13.1 s and 11.2 s: Mono inlines none of the small calls and lifts no bounds check), which is why the shipped
grid is read by the weld loop as two arrays and one range per cell. Unity 2021.3, the benchmark harness, four group workers:

| | master | flat tables |
| --- | ---: | ---: |
| Saleg's Revenge, 22 groups, wall | 92.5 s | 65.2 s |
| its gather, summed over the groups | 47.3 s | 14.4 s |
| its weld, summed | 134.7 s | 90.8 s |
| its "sheets", summed (untouched: less waiting for the collector) | 116.7 s | 101.5 s |
| its largest group: gather / weld | 12.9 s / 31.7 s | 3.2 s / 21.2 s |
| the galley, 15 groups, wall | 23.8 s | 19.6 s |

x64 .NET: the Saleg's 74.6 s -> 58.0 s (3,760 gen-0 and 1,096 gen-1 collections -> 2,896 and 814), the galley 18.2 s -> 12.4 s
(306 and 117 -> 161 and 61). Guards: `GlbFuseTests` walks every cell of a jittered
grid with duplicates against a Dictionary built the old way, packed and wide (planted: filling the buckets in descending order
fails both rows and the triple test, while every fixture fuse of the suite still passed - the small fixtures are insensitive
to the union order, the unit tests are not); the triple index against a Dictionary of sorted triples, leaders ascending; and a
colour attribute first seen on the second part pads the first part's vertices white and keeps the seam's vertices apart.

**The weld and the side view as kernels** (`native/hafweld.cpp`, `native/hafcolumn.cpp`, DLL version 6, 2026-10-27). Measured
first with the stages split further (a scratch copy of the fuse with extra marks, the Saleg's 22 groups in Unity, four
workers, summed over the groups): the two weld passes 49.1 s and 47.8 s - the 27-cell walk itself, no longer its allocations;
inside "sheets" the managed side view 60.7 s, the native column queries 16.1 s, the sheet walk 0.5 s; and 30.4 s between the
"stitched" mark and the partner table (the three `fEdgeFaces` lookups per face and `ModelBelly`, not a kernel's work - left).
The weld walk is now `haf_weld_classes`: the same cells, the vertices ascending, the 27 cells in dx, dy, dz order, only j > i,
the squared distance as (dx*dx + dy*dy) + dz*dz, the same union with path halving - the order decides a class's
representative and the written bytes follow it. The positions cross once per group as one flat array for both passes (they
do not move between them). The side view is the column ladder generalised: the C++ ladder takes its two grid components and
whether the sliver rule applies, so `haf_side_build` registers the same (length, height) rungs ExposedFromSide built in
dictionaries, and `haf_side_query` answers "anything there past the skin" along the width axis, the face itself excluded,
on the first hit as the managed walk returned. The side index is built on first use under the same lock as the column's,
over the same pinned segments and face corners, and released with the plan.

| Unity 2021.3, four workers, bytes identical | before | kernels |
| --- | ---: | ---: |
| Saleg's Revenge, 22 groups, wall | 65.2 s | 47.5 s |
| its weld, summed over the groups | 90.8 s | 42.1 s |
| its "sheets", summed | 101.5 s | 76.7 s |
| its largest group's weld | 21.2 s | 7.2 s |
| the galley, 15 groups, wall | 19.6 s | 9.6 s |
| its weld, summed | 17.6 s | 7.4 s |

x64 .NET: the Saleg's 58.0 s -> 36.9 s, the galley 12.4 s -> 9.5 s. Guards: `NativeKernelsTests` holds the kernel to the
fuse's original walk written out as the reference (a Dictionary of cells, the unions in the same order) on chains of points a
little under the weld distance apart with duplicates, shuffled, at the weld distance and at a millionth of it (planted: visiting
the vertices in descending order fails all three seeds while the fixture fuses still pass); `GlbFuseTests`' native-against-managed
fuse now also requires the weld kernel to have run and the side index to have been built, asked and released; the Workshop golden
drill's 19 rows are unchanged. The twin census (6.7 s on the largest group) and the partner stage are the next candidates.

**The file read once per fuse: its parse, its frame** (`GlbDisconnectedParts.Occluders.cs`, 2026-10-27). The split of the
remaining stages (the Saleg's 22 groups, Unity, four workers, summed): of the 30 s between the "stitched" mark and the partner
table, 40.0 s (the first split's 30 s plus the belly's own mark now) was `ModelBelly` - every group sampling every mesh node of
the whole file for the model's frame (length and width axes, belly and floor heights) - and 0.7 s the partner loop; the per-group
JSON parse 3.7 s plus 1.0 s copying the BIN prefix, 356 MB of garbage a group; the native twin census 17.0 s, 7.4 s on the
largest group, on 16 threads each given one fixed slice of the faces. Now the `OccluderCache` every fuse already shares parses
the file ONCE under its lock (the JSON and the BIN prefix, read-only; each group keeps its own `Accessors`, whose layout cache
is not shared; the groups' meshes are applied to the caller's own document afterwards, as before) and reads the model's frame
once from the file (a file that yields no samples is measured per group on the group's own vertices, as before); a lone group's
cache does the same and no longer parses twice. The twin census takes its faces in chunks of 2,048 from one counter instead of
a fixed slice per worker (a worker whose slice held the superstructure answered thousands of candidates a face while the others
sat finished); each face's answer is its own, so the chunking changes no result.

| Unity 2021.3, four workers, bytes identical | before | this change |
| --- | ---: | ---: |
| Saleg's Revenge, 22 groups, wall | 47.5 s | 37.0 s |
| its "sheets", summed over the groups (the frame was charged there) | 76.7 s | 39.1 s |
| its "parse", summed | 4.7 s | 0.4 s |
| its largest group's twin census | 7.4 s | 6.1 s |
| the galley, 15 groups, wall | 9.6 s | 9.7 s |

**The Workshop's probe** (`Analyze`, `AnalyzeMesh`, 2026-10-27; user: "the probe still takes quite some time to load the
Saleg model in the fusor"). Measured in Unity batch through the harness: of the Fuser's Probe on the Saleg's Revenge, reading
the file, the node names and the unique renaming take 0.2 s and the per-mesh analysis 12.1 s - 1,868 meshes, 5.2 million
triangles, the largest mesh 1.4 % of them, on one thread: gather 4.9 s, the weld grid 3.1 s, the distance merge 2.8 s, the
component build 0.9 s. Analysing the meshes on every core FIRST gained 15 % (12.1 -> 9.6-11.2 s): collector-bound, as the
fuse's gather was, with an object per vertex and per triangle, a hashed lookup per corner and a Dictionary of a List per
weld cell. Now `Vertex` and `Triangle` are structs, the corner-to-vertex map is one array per POSITION accessor, the
`indices` accessor is looked up once per primitive, and the weld cells go through the fuse's `CellGrid` (keyed on the
positions scaled into cell units, so the cells are the very `floor((p - min) * inv)` the Dictionary used, the distance test
reading the original positions): 12.1 s -> 8.7 s on one worker, and with the meshes analysed on every core (`AnalyzeWorkers`,
0 = every logical processor; the plans gathered by mesh index, the node loop reading them in node order so every row,
blocked message and exception lands where the serial loop put it) **4.5 s**. Guards: the Workshop golden drill's 19 rows
unchanged and the three stale rows' candidates byte-identical to the previous run (every part's triangle and island count on
22 sources); `GlbFuseTests` holds the rows equal on one and eight workers on a file with a mesh named twice and a blocked
lines mesh; 2,186 tests. The split after, one worker: gather 2.4 s, weld 2.2 s, merge 2.7 s, components 1.0 s. Left in the
probe: the distance merge's dictionaries (now the largest piece) and the component build's per-corner lists.

PR #211 review guards: a dense POSITION-to-ID map is bounded by the primitive's corner count, with the POSITION and index
ranges checked before allocation. Sparse or invalid ranges use a dictionary of referenced IDs, preserving the existing
lazy data errors. Two meshes sharing a million-position accessor but referencing only three vertices each must fit within
the parse/BIN-copy allocation plus 1 MiB; oversized declared counts must report the data error instead of attempting a giant
array. Checked cell-coordinate conversion preserves the probe's blocked rows and the splitter's warnings for NaN/infinity.
Malformed node extensions are deferred by the parallel pre-pass so an earlier node's error still wins. The eight new cases
bring the suite to 2,194. A separate 48-fixture comparison holds probe rows at one/eight workers and split bytes at zero/1%
merge equal to both the serial base and the original PR, on .NET and Unity. The 1,868-mesh ship's complete probe rows also
match the original PR in Unity at one/eight workers; single-run timings remain about 8.7 s and 2.9 s respectively.

**The groups' schedule, re-measured** (2026-10-27, after the kernels and the shared file). The four-at-a-time limit was chosen
when the groups starved each other of the collector; with the weld, side view and gather making no garbage, the same 22-group
job in Unity, bytes identical at every setting: 4 at once 37.0 / 36.1 / 36.1 s, 8 at once 34.2 / 35.5 / 35.0 s, 16 at once
35.7 s, all 22 at once 36.0 s. The largest group's native weld grows from 7.5 s to 11 s as more groups run beside it - memory
bandwidth now, not the collector - and the wall is that group's chain. The default is half the logical processors
(`GlbDisconnectedParts.DefaultFuseGroupWorkers`, 8 on 16 threads), and the Model Fuser's **groups at once** setting
(EditorPrefs `HAF.ModelFuser.GroupsAtOnce`, 0 = the default) overrides it per machine (user: "8 sounds right for an 8-core
CPU, make this configurable"). `GlbFuseTests` holds the default to at least two and to half the processors.

PR #209 review: loading that preference in a field initializer threw Unity's "GetInt is not allowed to be called from a
ScriptableObject constructor" and left both Workshop windows partly initialized. The read now runs in `OnEnable`.
The real-Unity drill `tools/workshop-highlight-drill/HighlightDrill.cs` includes `HighlightDrill.RunLifecycle`, runnable
with `-batchmode -nographics -executeMethod HighlightDrill.RunLifecycle` in a scratch project with the authoring package
and drill installed. It creates both windows with no preference (auto) and a saved value, serializes and restores them
after changing the preference, and verifies the restored value. It restores the original preference and removes its
temporary file. The full graphics drill runs the same lifecycle check before testing selection rendering.

x64 .NET, back to back: the Saleg's 43.6 s -> 36.9 s, the galley 10.7 s -> 10.1 s. Guards: `GlbFuseTests`' shared-read test now
also counts: a two-group fuse parses its source twice whatever the group count (the groups' shared read and the apply's own;
the written file's validation parses the output) and reads the frame once. The counts are kept per source ARRAY
(`GlbDisconnectedParts.CountsOf`, every `Parse` counted, not only the cache's): a first version counted process-wide and failed
in the push gate, where the other test classes parse their own files in parallel. The fused bytes of the groups together still
equal each group fused alone, both backends; the Workshop golden drill's 19 rows are unchanged.
PR #205 review guards: the sizing pass checks the first and last position/index elements before using declared counts as list capacities,
and adds totals with checked arithmetic. Invalid ranges or totals fall back to the normal gather so its data error is
preserved. Tests cover impossible and negative counts (including two oversized parts), negative starts concealed by a
valid final element, and negative index-accessor references, which must remain errors rather than being treated as an
absent indices property. All eight cases fail on
the original PR #205: allocation exceptions or a negative capacity replace the bounds error, or the invalid reference is accepted.

PR #206 review guards: the weld wrapper validates `n <= pos.Length / 3` before allocating, so a wrapped component product
cannot approve a short buffer. Two overflowing counts failed with allocation errors on the original PR and now raise the
buffer error first. The side query uses scalar references with the existing pointer ABI, timestamp values and diagnostics
created only on invalid input. Each 10,000-query test allocated 2,720,000 bytes before the change and at most 1,024 after,
while checking both blocked and open rays on width axes X and Z. An isolated Unity run measured zero bytes on both axes
and identical managed/native fuse bytes; an independent 1,200-case weld comparison also matched the original managed walk.
The editor compile check collects filenames with Bash suffix expansion instead of a subprocess per file. A planted
`basename` failure reproduced the empty `editor/` source argument; the same control now compiles all 128 sources.

PR #207 review guards: a cached empty frame goes directly to the group's fallback vertices instead of sampling the whole
file again. A 500-node zero-area fixture checks distinct axes and heights for two groups and bounds the second fallback's
allocation to 32 KiB (988,296 bytes on the original PR). The native twin test uses 17,003 faces, pairs across chunk boundaries,
flipped normals and an unpaired final face; distances, projections and twin IDs match serial results at 2, 4 and 16 workers.
An isolated Unity 2021.3 run also produces identical managed/native fuse bytes.

**The Vehicle Lab reduce stage's kernels** (`native/hafbmesh.cpp` through `HafNativeKernels.BMesh.cs`, DLL version 7,
2026-10-28; the user: "finally add a C++ Generate feature"). Measured first in Unity's Mono with the stage's own
`VEHICLERIG_DEBUG_TIME` marks, summed over the parts (the Generate drill's `RunPerformance`, which until this change ran the
C# route MANAGED - its project had no copy of the DLL, every earlier run said "kernels managed (DllNotFoundException)";
it copies the plugin now): the Espana's 6.7 s reduce was the limited dissolve of its 170,923-vertex shroud 2.8 s, the
collapse with its mesh build 1.8 s, the weld 1.0 s (the kd-tree search 0.35 s, the welding 0.6 s), the BMesh builds
0.5 s; the Saleg's (the saved September recipe: one 1.15-million-vertex part) 10.4 s was the collapse 5.1 s, the weld
2.7 s, the builds 1.7 s. Three steps run natively now, each exact: **the BMesh build** of a stage mesh (`haf_bmesh_build`:
the vertices, the edges in the mesh's order appended to the same disk cycles - a pair listed twice resolves to the last,
as the managed dictionary did - the triangles' corners on their edges, normal_tri_v3 when asked; the managed BMesh adopts
the exact-size arrays, so the next creation takes the slot it would have taken) and the weld grouping's per-vertex
material (`haf_bmesh_vert_material`); **the double search** (`haf_find_doubles`: BLI_kdtree's balance by quick-select,
the range walk with the left side pushed first, the cluster's target by the lower index of two or the one nearest the
float32 centroid starting from the search's origin); **the limited dissolve** (`haf_dissolve_limit`: the whole of
`BlenderDissolve` - the edge heap, the face joins with their n-gon winding and corner-data copies, the wire cleanup in
reverse slot order, the vertex heap with the degenerate checks in the face's plane, the NORMALS_CALC finish - over the
chunk jobs in one call, the Python wrapper's "has been removed" check before each job). The dissolve creates faces and
corners, so it runs on a copy with growable pools and the same last-freed-first free lists, and the mesh adopts the
result, free lists included. The vertex welding itself (`WeldVerts`), the sharp marking, the triangulation and the collapse's
custom-normal decode with a sharp-edge set stay managed.

| Unity 2021.3, bytes identical | managed | kernels |
| --- | ---: | ---: |
| Espana, Generate (C#, in-process) | 8.9 s | 6.3 s |
| its reduce stage | 6.7 s | 4.4 s |
| its limited dissolve, summed | 2.76 s | 1.23 s |
| its BMesh builds (stage 2), summed | 0.54 s | 0.18 s |
| its weld (search and welding), summed | 0.98 s | 0.78 s |
| Saleg's (September recipe), Generate | 20.0 s | 15.3 s |
| its reduce stage | 10.4 s | 6.7 s |
| its collapse with its BMesh build | 5.09 s | 3.71 s |
| its BMesh builds (stage 2), summed | 1.69 s | 0.32 s |
| its weld, summed | 2.72 s | 1.97 s |

x64 .NET: the Espana's reduce 4.0 s -> 3.0 s, the Saleg's 6.5 s -> 4.7 s; both GLBs byte-equal managed and native, and
equal to the Unity runs' (`sha256 BE9C5EB3...` and `E29C6DB5...`). Guards: `NativeBMeshTests` holds each kernel to its twin on
grids (flat, waved, ridged; holes; two materials; sharp edges and faces; a repeated edge pair; UV, colour and custom-normal
layers) - every pool array bit for bit up to the counts, the free lists, and a face created on both meshes afterwards in
the same slot and corners; the chunked job path with an empty job; the "has been removed" death on a second job naming
an element the first removed; the missing-edge exception's text. Planted: the wire cleanup walked forwards fails all four
dissolve cases; the target tie-break flipped fails the double search only on its tie-prone fixture (four vertices on the
corners of an exact square in empty space, every member the same float32 distance from the centroid) - the jittered
clusters never tie. The vehicle_rig drill holds the DLL to Blender's stage dumps on every saved recipe (it copies the
plugin beside its exe), the native kernels drill rebuilds the DLL and compares it with the committed one. The Saleg's
September recipe is stale against its re-fused source (one part named differently, 1.2 million vertices exported
unreduced): the numbers above are that job's, not the user's current Generate; the user's Lab holds the right part names
until the recipe is saved again.

**The PNG codec's kernels** (`native/hafpng.cpp` through `HafNativeKernels.Png.cs`, DLL version 8, 2026-11-02; the user:
"why aren't you adding C++ support?" after the FBX reader's timing). Measured first (a harness over `HafModelLoader`'s two
stages on the real files, three runs each, in x64 .NET and in Unity's 64-bit Mono through the deploy drill's MonoHost):
the native FBX reader's cost was its textures, not its geometry and not Mono - the Bradley (32 meshes, 18,837 vertices,
eight 4096x4096 PNGs, 150 MB) took 8.9 s on .NET and 10.3 s in Mono where the same content as a GLB reads in 0.04 s; the
robo1A mech (32k vertices, three actions, no textures) 0.11 and 0.14 s. A 4096x4096 PNG decoded in 0.8-1.1 s and
re-encoded in 1.2-2.3 s, the same on both runtimes, so the codec's algorithm and zlib were the cost and a C++ port of the
same C# would have gained nothing: inside a decode the zlib inflate (DeflateStream: native zlib in both hosts) was 0.13 s
of 0.8 s in Mono and the managed unfilter plus RGBA expansion the rest; inside an encode Mono's DeflateStream takes
1.0-2.0 s whatever level the caller asks (measured: `Fastest` gives `Optimal`'s bytes in the same time; on .NET it is a
different level); the managed Adler-32 over a 48 MB buffer 0.17 s, twice per texture; the import decodes every PNG once to
validate it as Blender does (`FbxMaterials.Describe`) and the compositions decode their inputs again; and Mono's managed
SHA-256 (the exported images' content key, `FbxMaterials.ImageIndex`) runs at ~140 MB/s over ~190 MB per Bradley import.
Native now: **the rows** (`haf_png_rows`: the five filters and the expansion of every colour type, bit depth, palette and tRNS
rule, in place over the inflated buffer), **the packing** (`haf_png_pack`), **the checksums** (`haf_adler32`, `haf_crc32`:
libdeflate's), **the compression** (`haf_zlib_compress`: libdeflate at level 6, `PngCodec.NativeZlibLevel` - measured on
the Bradley's rows in Mono: DeflateStream 0.96/2.0 s against libdeflate 0.42/0.28 s for the same size class, level 1
0.23/0.14 s at 5-27% larger, level 12 slower than zlib), **the composition fills and the byte rounding**
(`haf_png_fill`, `haf_unit_to_uchar`: float32 step for step as the C# casts, `-ffp-contract=off`), and **SHA-256 through
Windows CNG's one-shot `BCryptHash`** (`haf_sha256`, resolved at first use; absent, the managed hash). The inflate stays
DeflateStream (its bounded read and trailing-byte rule are the managed code's). The managed code is each kernel's twin
and fallback; `PngCodec.Decode`/`Encode` and the composition ask `HafNativeKernels.Available` once per call. A PNG's
BYTES were never held to anything (two compressors; Blender's own differ again), its PIXELS are: the FBX model drill
compares composed images pixel for pixel against Blender's export with the DLL beside its exe, as the other Blender drills
do. Guards: `Tests/NativePngTests.cs` holds the rows to the managed twin on every colour type, depth (1/2/4/8), filter, a
short palette and a short tRNS, through the kernel entry and through the public decoder on both paths, a bad filter byte's
name, the checksums across block boundaries and offsets with a continued state, the native encoder's stream read back by
both decoders to the same pixels (and its Adler-32 trailer), the fills and the rounding on every byte value and the
rounding's edges, SHA-256 against the managed digest around the block sizes, and the entry checks. Result, three runs each:

| HafModelLoader.Read | .NET x64 before | after | Unity Mono before | after |
| --- | ---: | ---: | ---: | ---: |
| Bredley_Low.fbx (8 PNG textures, 2 compositions) | 8.9 s | 4.2 s | 10.3 s | 3.2 s |
| SKM_Ehrhardt_E_V_Games.FBX (one 27 MB PNG) | 5.4 s | 2.6 s | 5.8 s | 2.1 s |
| robo1A.fbx (no textures) | 0.11 s | 0.10 s | 0.14 s | 0.14 s |
| a 4096x4096 PNG, decode / encode (Mono) | | | 0.8 / 1.25 s | 0.3 / 0.45 s |

What remains in Mono on the Bradley: eight inflates (0.13 s each), the compositions' four decodes, two encodes.

Review of PR #242 adds overflow-safe validation before allocating PNG scanlines or entering a native row/packing
kernel. The positive dimensions 1501975312 x 1768226769 previously wrapped an encoder allocation to 17 bytes and the
Int64 capacity checks to negative values; an isolated no-op native probe confirmed all three unsafe entry paths.
The encoder now validates dimensions, RGBA capacity and scanline capacity consistently on both backends. Three added
unit cases cover these bounds and invalid inputs; all 2,486 unit cases pass.

SHA-256 initialization also published a tried flag before resolving BCryptHash. In the fresh-process regression,
30 of 32 callers returned unavailable while the provider was present. C++ local-static initialization now waits for
resolution before publishing the pointer. The native gate checks SHA-256 and dissolve together in 64 fresh processes
with 32 workers each; all passed after rebuilding the DLL. The DLL ABI remains version 8. All 33 vendored dependency
files match the pinned libdeflate commit (after line-ending normalization).


Review of PR #215 (2026-10-28): the DLL's dissolve initialization published its "tried" flag before resolving both
trig functions. Parallel first calls could return status 3 while the first worker was still loading them (six of 64 fresh
32-worker processes reproduced this with the original DLL). C++ local-static initialization now waits for completion;
all 64 fixed runs passed. `tools/native-kernels-drill/FirstUseDrill.cs` runs that fresh-process test in the native gate.
The build's edge lookup also scanned an entire vertex bucket for every face, making triangle fans quadratic. Sorted
buckets and binary search preserve original edge order and last-repeated-pair selection. Exact pool/free-list parity
holds on 8,192- and 65,536-spoke fans; the larger native build measured 905 ms before and 13 ms after in a local run.
This measurement covers fan construction. The managed test oracle now uses the production edge-key comparer as well.
All 2,221 unit cases pass with the rebuilt DLL.
Two native and two managed Unity Generate runs per model retained identical GLBs for Espana and the saved September
Saleg's recipe, with the actual kernel mode checked in each Unity log. Native Generate took 5.9–6.4 s and 13.5–14.4 s,
respectively, versus 9.5–9.6 s and 19.0 s managed in this control run. The saved-recipe limitation above still applies.

### Hidden twins

The Model Fuser, at weld 0, leaves out a face that lies exactly on a face of the same fuse group wound the other way
when no camera above the horizon can see its front and the other side of its plane is seen
(`editor/GlbDisconnectedParts.Covered.cs`, 2026-11-25). The report was the RSS Centurion's upper deck, drawn in game
with grey patches; the cause, what was ruled out and the versions of the rule that were refused are in the root
CHANGELOG under the same date. The reporter fused the ship again with the first cut of the rule, baked it and rebuilt
the mod on 2026-11-25: the deck is clean in game. The tables below are of the build before the last two changes ("the tables' build"); what those changes do to
them is measured in the next paragraphs.

**A follow-up review by another model (2026-11-25)** made two changes and added GLB fixtures for them. (1) A face
of a BLEND or MASK material is never left out and stops no ray, in the group or in another node. (2) A face is
turned back to its authored winding only when its actual corners and edge midpoints, not points 0.95 of the way
to them, lie on the face under it: the closed-crate fixture now also covers a panel inset by 0.05 on a ten-unit
wall. Coverage and visibility still use discrete samples.

As pushed, (1) also took such faces out of the coincidence test altogether, so an opaque face lying back to back
on a pane of glass was no candidate any more. Measured on the reported ship, the grey faces lying on its window
panes came back: from the screenshot's angle 115 pixels with a hidden face of another material under the visible
one, against 2 in the tables' build and 43,265 before the rule (and 2 in the fused file whose bake was seen right in
game, `drill/final5/twins_userfile.txt`). **The last head** keeps what that review protects and lets a glass or
masked face still be what an opaque face lies on: the opaque face's front is asked of the cameras as any other's
is, through the glass, and when none sees it and the pane's side is seen it is left out. A glass face is never
left out, never turned back, and is no cover for a turn-back (the other review's fixture: a glass deck on a roof
the passes had turned up must not replace the roof). From the screenshot's angle: 2 pixels.

The eight models, fused from this morning's backup copies of their sources and groups (the live folders were being
re-fused meanwhile), by frozen builds of the three versions:

| Model | left out, tables' build | left out, the other review's head | left out, last head | pixels lost against the old fuse, 112 views |
|---|---|---|---|---|
| RSS Centurion | 64,361 | 63,275 | 63,492 | 7 of 9,682,180 |
| SMS Wespe | 76,138 | 76,114 | 76,114 | 12 of 10,743,433 |
| F-100D Super Sabre | 66 | 66 | 66 | 1 of 8,116,852 |
| SS Romanic | 271 | 271 | 271 | 3 of 8,808,415 |
| HMS Svea | 65,633 | 65,633 | 65,633 | 35 of 10,317,268 |
| Project 50 U-boat | 48,066 | 48,066 | 48,066 | 0 of 5,353,229 |
| HMS Roberts | 534,953 | 534,729 | 534,729 | 24 of 10,544,496 |
| España | 230,000 | 225,859 | 225,881 | 3 of 9,380,404 |

The last column is the same for all three versions (85 pixels in all), and no pixel of the 112 views differs
between any two of them, in either direction, on any of the eight (`round5.sh`, `drill/final6/summary.txt`). What
differs is under the surface: the tables' build also left out glass faces nothing sees (the Centurion's 869, the
España's 4,120), and turned back a few more faces whose rim reached past the face under them. None of the 28
split models in `D:/3DModels` has a MASK material; six have BLEND faces, at most 5.3 % of their triangles
(`alphamodes.py`). The frozen build of the last head fused all eight a second time to the same bytes.

**What the measurement is.** Each model's split source (the file the Model Fuser opens) is fused twice, by the
commit before the rule and by the rule, with the groups of its own `.fuse.txt` sidecar, weld 0, *Check mirrored
parts* on, the parts marked X removed afterwards, outside Unity. The new build is a frozen copy of the test DLL
(sha256 `c5e7fd34ed0e2389`) whose own 60 tests were run from the copy before the first fuse; no build ran while it was in use.
One comment in the source was corrected after that build; a frozen copy of the build with it (sha256
`b8ad44bee295ab43`) fused all eight again with nothing else running, to the same bytes, and the time columns are
that run's.
Both outputs are then drawn back-face-culled, orthographic, 800 pixels across, nearest front-facing triangle per
pixel. A pixel counts as changed when the new output shows nothing, or something farther away than the old one, or
another material at the same depth.

| Model | groups | triangles in | triangles out | left out | fuse before | fuse after |
|---|---|---|---|---|---|---|
| RSS Centurion | 22 | 468,161 | 403,800 | 64,361 (13.7 %) | 5.0 s | 7.1 s |
| SMS Wespe | 21 | 298,248 | 222,110 | 76,138 (25.5 %) | 9.6 s | 6.1 s |
| F-100D Super Sabre | 11 | 114,339 | 114,273 | 66 (0.1 %) | 0.8 s | 0.8 s |
| SS Romanic | 21 | 425,632 | 425,361 | 271 (0.1 %) | 4.3 s | 4.7 s |
| HMS Svea | 19 | 407,530 | 341,897 | 65,633 (16.1 %) | 2.2 s | 2.6 s |
| Project 50 U-boat | 15 | 185,190 | 137,124 | 48,066 (26.0 %) | 1.2 s | 1.8 s |
| HMS Roberts | 20 | 1,597,921 | 1,062,968 | 534,953 (33.5 %) | 42.6 s | 45.7 s |
| España | 24 | 907,432 | 677,432 | 230,000 (25.3 %) | 9.7 s | 12.0 s |

Two sets of views. The first is the author's: nine directions above the horizon (straight down, four at 45 degrees,
four at 35) and eight level with it. The second is a reviewer's, made to find what the first missed: 112 directions
at 15 to 75 degrees and 64 at 0 to 12 degrees, sixteen ways round, turned 11.25 degrees so that none coincides with
a direction the rule itself asks. "Faces behind those pixels" is how many of the faces the new output lacks are seen
in any of the 112: the faces left out, and the faces it writes the other way round because they were turned back to
their authored winding (7,236 over the eight models: RSS Centurion 88, SMS Wespe 147, F-100D Super Sabre 2, SS Romanic 1, HMS Svea 13, Project 50 U-boat 85, HMS Roberts 6,856, España 44).

| Model | 9 views from above | 8 level views | 112 views, 15 to 75 degrees | faces behind those pixels | 64 views, 0 to 12 degrees |
|---|---|---|---|---|---|
| RSS Centurion | 0 / 826,178 | 70 / 736,340 | 7 / 9,682,180 | 6 of 64,449 | 182 / 6,006,742 |
| SMS Wespe | 0 / 922,891 | 53 / 682,182 | 12 / 10,743,433 | 8 of 76,285 | 10 / 5,849,146 |
| F-100D Super Sabre | 0 / 772,220 | 0 / 331,848 | 1 / 8,116,852 | 1 of 68 | 0 / 2,688,920 |
| SS Romanic | 0 / 729,398 | 0 / 720,531 | 3 / 8,808,415 | 3 of 272 | 2 / 6,392,629 |
| HMS Svea | 0 / 883,727 | 0 / 755,174 | 35 / 10,317,268 | 2 of 65,646 | 132 / 6,242,932 |
| Project 50 U-boat | 0 / 418,411 | 16 / 499,825 | 0 / 5,353,229 | 0 of 48,151 | 0 / 3,738,890 |
| HMS Roberts | 0 / 910,923 | 2 / 638,588 | 24 / 10,544,496 | 5 of 541,809 | 34 / 5,466,893 |
| España | 1 / 791,631 | 6 / 723,316 | 3 / 9,380,404 | 3 of 230,044 | 18 / 5,798,483 |

Over the eight models the 112 views change in 85 of 72,946,277 pixels. In the first set no pixel gained a surface or changed
material in place. The second set was also run the other way round, for the faces only the new output has (those
turned back): 0 pixels over the eight models show one of them. The level views and the 0 to 12 degree ones are below the lowest camera the rule asks (15
degrees): a face seen only from there is expected to go, and on the Centurion it is the deckhouse's glass panes.

**What the review changed in these numbers.** On the first cut the same 112 views lost 136 pixels on the Wespe, 225
on the Svea, 94 on Roberts and 5 on the Centurion. The Svea's were one face 388 units long and 5 wide inside the
mast tube, seen through a slit; the Wespe's were the end faces of a base plate seen through gaps. Asking the corners
of a face as well as its middle, stopping rays on fronts only and asking larger faces from more directions brought
them to 10, 35, 0 and 6 (the second review's change, below, moved three of those again). With a weld of 1 permille on HNoMS Troll and 2 permille on the Surcouf, about a tenth of
the faces the first cut left out were seen from above (596 of 5,525 and 84 of 1,185); with fronts only it was still
323 of 4,906 and 114 of 1,311, and the pass is not run at a non-zero weld.

**What the second review changed.** A reviewer of those fixes found three things. (1) The fixture for the ship's own
case had the deck and the ceiling cut along the same diagonal while its comment said otherwise; cut the other way,
the pair is not "wound both ways on the same corners" to the fuse, its direction pass turned the ceiling up, and the
fused shell had two surfaces of two materials facing the sky in one plane. A face the winding passes turned, which
then lies on a face they did not turn and wound the same way, now gets its authored winding back first (the report's
`twins:` line counts them) and is judged like any other twin. (2) "Large" was measured against the fuse group, so
a group of small parts had every face asked from 161 directions; it is measured against the model. That is what
took the Centurion's fuse from 9.6 s to 7.1 s and HMS Roberts' from 47.0 s to 45.7 s (the build before this round,
timed alone on the machine like the table's), and it has a price in these views, because a face small against the
model is asked from fewer directions: pixels lost over the 112 go RSS Centurion 6 to 7, SMS Wespe 10 to 12, HMS Roberts 0 to 24 (on HMS Roberts five faces, each one
side of a doubled pair, 1 to 11 pixels each; none of the faces behind these pixels is one that was turned back,
`restorewho.py`). (3) Whether
fronts-only rays were the right trade had not been measured against the alternative. It was, with frozen builds
that differ in that one line, at weld 0, over the same 112 views:

| Model | pixels lost, rays stop on fronts only | pixels lost, rays stop on either side |
|---|---|---|
| RSS Centurion | 6 | 1 |
| HMS Svea | 35 | 225 |
| SMS Wespe | 10 | 10 |
| Project 50 U-boat | 0 | 0 |

Fronts only stays. On the Centurion it leaves more same-material pairs under the visible surface from the
screenshot's angle (480 pixels against 202); pairs of two materials are 2 either way. Both builds of that comparison
are from before (1) and (2); the tables above are of the build with them.

**What the third review changed.** A reviewer of the second round found no fault in its mechanics (threads, order,
degenerate faces, a group planned twice, the same bytes over 48 runs) and one in its rule. A face was turned back when
five of its seven inner sample points lay on the other face, as a candidate is found. But a candidate is only left
out when no camera sees its front; the turn-back took away the outward front the passes had given the face without
asking anyone. Their fixture: a closed crate stored inside out, a panel on one wall that covers it from 0.9 of 10
up. The wall was turned back, then left out as hidden, and the crate stood open over the strip. A face is now turned
back only when all thirteen of its sample points, the rim's included, lie on faces the passes did not turn. A face
partly covered stays as the passes left it, facing the same way as the face it lies on: what the fuse did before
this change, and where the two are of different materials a defect this rule does not touch.

Measured on three models outside the eight where the Workshop row's `rewound` count had moved: every mesh node in
one group, the build before the second round against the second round's and against this one, the same 112 views
both ways (what the old output showed and the new does not, and the reverse).

| Model | turned back, five of seven | pixels lost | pixels gained | turned back, all thirteen | pixels lost | pixels gained |
|---|---|---|---|---|---|---|
| Bell H-13 | 170 | 0 of 3,135,840 | 0 | 23 | 0 | 0 |
| HNoMS Troll | 378 | 17 of 7,233,065 | 0 | 378 | 17 | 0 |
| MiG-21 | 17 | 0 of 7,689,457 | 0 | 13 | 0 | 0 |

On these three the stricter rule shows in the counts and in no surveyed pixel. The Troll's 17 pixels are the same
under both rules and are not an opening (`trollwhy.py`): at each of the eight faces behind them a face wound the
same way still covers the old face out to 0.999 of every corner, 0.0007 units behind it (a quarter of a millionth
of the model's length), and the survey counts a pixel lost where the view is oblique enough for that to pass its
depth tolerance. At six of the eight the face that remains is of another material (`Color_M02` where the turned
face was `Color_M06`): from that side the surface now shows the material it was authored with. An earlier draft of
this section called the 17 pixels the rim of a face reaching past the one under it; the measurement says
otherwise.

The same review planted 16 defects on the second round's own lines; the tests let 12 through, none of them a fault
in the code. Seven fixtures of theirs and one for the crate are in the tests now, and the island rows of the report
count their parts over the faces written.

**The Centurion from the screenshot's angle** (the view the report came from, 1,200 pixels across): pixels whose
visible surface has a face lying on it, wound the other way.

| | all such pixels | of them, the hidden face is of another material |
|---|---|---|
| fused before the rule | 54,474 | 43,265 |
| fused by the rule | 427 | 2 |

**Time.** The fuse columns are one run each, wall clock, the groups planned in parallel (the default, eight at once
on this machine); the rule's own share is in every group's `hidden twins:` line. Two things were measured on the
way and changed: seven points of every face cost 36 s of rays summed over the Centurion's groups, and a uniform grid
took HMS Roberts 159 s where the fuse before the rule had taken 43 s in the same run (one group of 961,668 faces,
nearly all doubled: 31 s finding the coincident faces and 82 s of rays). Those figures were printed by their runs and
the files overwritten since. The rule now walks a tree of boxes, one per group and one for the whole file shared
by all groups; Roberts is in the table. On Unity's Mono a reviewer timed a synthetic group of a million doubled
faces beside three million other triangles at about twice the .NET Framework's time for the pass (27 s against
13 s, on a 32-bit mono.exe, the first cut); it has not been timed inside the editor. A group that the
mirrored-parts verdict re-plans runs the pass twice and throws the first result away (15 of the Centurion's 22
groups); that cost is in the table and has not been removed.

**The Workshop row's goldens.** `tools/workshop_golden_drill.sh` with the rule: 8 of 27 goldens pass unchanged,
19 move in their FUSE line only (fewer triangles and vertices out, and a lower `rewound` where a face that had been
turned is among those left out or was turned back to its authored winding), 8 sources
have no golden. The same drill on the commit before the rule passes all
27. Moved: `1861_us_convederate_navy_ship_split_fused` 149,912→149,790, `Ribauldequin_textured` rewound 642→640, `bell_h-13_animation-ready` 126,098→125,742, `french_submarine_cruiser_surcouf_split_fused` 72,716→55,794, `gymnote_1888_split_fused` 9,487→9,295, `hms_roberts_1940_split_fused` 149,858→105,062, `hms_svea_cut_split_fused` 149,952→94,026, `jagdpanzer_iv_late_prod2` 24,039→23,905, `m114_gun_only` 11,244→11,237, `project_50_u-boat_split_fused` 149,921→108,519, `rah66` 11,906→11,885, `rms_teutonic_cut2_split` 150,000→149,862, `salegs_revenge_split_fused` 149,838→134,414, `sms_wespe_split_fused` 149,976→112,236, `sns_dragon_split_fused` 149,999→131,573, `spanish_battleship_espana_split_fused` 149,616→98,513, `ss._great_eastern_transport_fever_2_mod` 148,908→148,856, `ss_romanic_split_fused` 149,907→149,850, `triconter_split` 149,996→149,609. They are re-blessed by the Unity row, not by hand.

**Unit tests and plants.** `Tests/GlbFuseHiddenTwinTests.cs`, 60 cases, each fixture with one thing to prove and,
where it could pass for the wrong reason, a second half that shows the opposite outcome on a changed fixture.
61 defects were planted one at a time in the source, built, run against every `GlbFuse` test class and restored
(`plants2.py` in scratch; 17 of them added in the third round on the second round's own lines, most of them the reviewer's). 61 are caught:
never leaves a face out; cameras all round, not in front; glass faces of the group stop rays; the other side need not be seen; copies wound the same way are twins; opposition loosened to -0.5; a face the passes turned is not turned back; turned back on the centroid alone; turned back without asking the rim; turned back on five of the seven inner points; turned back: normal negated, corners not rewound; turned back: corners rewound, normal not negated; a face the passes did not turn is turned back too; turned back onto a face wound either way; the restored count is the face count; the second twins line replaces the first; the fuse hands the kernel no model size; the model size ignores every other node; the model size leaves the own box out; a small face is a 2.56th of the model; a small face is a 25600th of the model; island row: a turned face left out stays in rewound; island row: the parts count faces left out; turned back although the face under it was turned too; a face turned back stays turned in the fuse; face sizes by the group although the model is given; island rows count faces left out; no plane tolerance in the kernel; the fuse hands the kernel 1000 times its rounding; the rest of the file is not asked; outline not checked; a left-out face is still emitted; a left-out face still shapes normals; glass primitives are in the file tree; mirrored nodes are read as stored; a group is in its own way in the shared tree; segments are never left out of a ray; triangles of the group are never left out of a ray; a ray never visits the right child; a point never visits the right child; boxes are not widened by the rounding; a triangle seen from behind stops rays; the lone face of a large cover is not asked; only the zenith camera; a large face is asked from the eight directions only; the pass runs at a non-zero weld; rays start in the face plane (lift 0); a camera must be 30 degrees off edge-on (facing 0.5); the lowest ring replaced by a second 65; lowest camera 39 degrees; lowest camera 1 degree; the middle ring not turned; every sample at the centroid; no rim points for a large face; a twin needs all seven points; a twin needs one point; the report counts faces left out as written; the per-part line counts faces left out; judged on the authored winding; rewound counts faces left out; the centroid need not be covered. None is let through. Three that earlier rounds' fixtures let through are caught by fixtures added since: a face turned back and
KEPT is written as authored (an open crate stored inside out against a panel), a group asks its own faces as fused
and not the file's copy of them as stored (a flag beside a trough stored inside out), and a face both turned by
the passes and left out is in no `rewound` count (a closed box stored inside out, standing on a slab).

**What this does not show.** The game has drawn one model fused by the first cut, not the last version. The culled
comparison is against the directions listed, not every camera, and against a renderer that culls back faces, which
is not what the game was seen to do. Moving parts and tilted units were not measured. A hidden face in a part that
is in NO fuse group stays: on HMS Svea, from one angle, 4,488 pixels still have a face of another material lying
under the visible one, and in every such pair looked at the hidden face is in an ungrouped part. The harness is in
scratch
(`C:/tmp/haf-build/zfight`: `fuse_drill.ps1`, `cullview.py`, `cullcompare.py`, `othership3.sh`, `reviewB/rmview.py`,
`twinmats_nodes.py`, `absurvey.sh`, `restorecheck4.sh`, `round3.sh`), not in `tools/`. One earlier run of it was thrown away: it
loaded the live test DLL while the
plants were rebuilding it and reported a preservation failure that was a plant's.

### A deck wound down

The Model Fuser turns a level sheet that faces down when its faces have nothing over them and something beneath them
on at least a quarter of its down-facing surface (`editor/GlbDisconnectedParts.cs`, in the last resort of the
direction pass, 2026-12-01). The report was the brig fused for the Bomb Ketch
(`brigg-_joachim-_allwordt_sail_open`): "the deck has become transparent".

**Two grids.** Figures marked (A) are from the first diagnosis: a Blender ray cast straight down on a grid of 0.25,
a cell see-through when the first surface it meets faces away. Every other figure is from the corpus census: rays a
160th of the model's length apart (0.2533 on the brig), a cell see-through when no face at the topmost hit faces
up, counted over the cells that hit anything. The same deck is 991 cells on (A) and 953 on the corpus grid.

**The cause, measured.** All 30 materials of the download are double-sided and none of its 40 mesh nodes is mirrored.
The deck part `Object_10` shows its back on 991 cells (A) in the split file and on the same 991 after master's fuse.
Its sheet line in the fuse report: `500 faces (30% boundary, open, volume agreement +0.96 thickness +0.0082,
inside-out score +0.90, level -1.00 at y 4.51: kept`, under `belly height 7.45`. In the code's order: the volume
is not confident (0.0082 is under the 0.01 gate; had it been, +0.96 would have kept the deck as well), there is no
twin, the rule for a deck already facing up does not apply to a sheet facing down, and the score is positive because
the deck lies below the belly line. The weld was 0 and the marks hold no X. Master's fuse run outside Unity on a
copy of the split file and its sidecars is byte-identical to the file the Fuser wrote. Why the belly line is that
high was not probed (no fuse with the sails taken off was run); the masts and open sails are most of the model's
height.

**Every ship with a fuse sidecar, before and after.** 34 sidecars under `D:\3DModels` (every `<model>.glb.fuse.txt`
that is not a fused output's), each model copied first and fused with a frozen copy of master's build and of this
branch's, the groups of the sidecar, weld 0. 32 come out byte-identical. A first count of 27 had read only the
`_split.glb` sidecars and missed six, the Teutonic's two among them.

| ship | faces written the other way round | see-through cells from above | opened against master's fuse |
|---|---|---|---|
| the brig | 548 (the deck's 500 and 48 in five small sheets of `Object_4`) | 1,246 -> 175 of 3,770 | 0 |
| HMS Roberts | 5 of `Material2_17_Part_005` (a strip 5 wide and 471 long in a ship 4,390 long) | 6 -> 6 of 4,946 | 0 |

- The grid does not see the Roberts' strip, nor does one of 5 units (218 -> 218 of 147,906). Asked at the five faces'
  own centroids: three had a ray from above go through them to the hull's bottom and now stop it; two lie under
  other surfaces.
- On the brig the deck group goes from 953 cells to 0 and the hatch-cover group from 129 to 11.
- One fuse of each, timed once: HMS Roberts 42.1 s and 42.4 s, the Saleg's Revenge 62.6 s and 63.8 s. The same
  baseline took 42.1 to 48.6 s and 62.6 to 75.6 s over that evening's runs, so no difference is shown.
- The reporter fused the brig again with the first push in their editor and ran Generate: "the deck is solid now".
  The Lab's output, same census: 1,282 see-through cells of 3,733 before, 155 after. They had moved three parts (`Object_14`, `Object_15`, `Object_17`) to
  other groups before fusing, so their fused file (164 cells) is not the corpus's (175). That Generate ran with the Lab's
  inside-out fix off (its log has no `VEHICLE inside-out fix:` line) and runs no winding pass on the body parts; with
  the fix on, the Lab judges each role mesh against its own axis, and that was not measured.

**What "none opened" does not say.** It is against master's fuse. Against the download (the split file, same grid:
2,757 see-through cells of 3,770), master's fuse closes 1,675 cells and opens 164, and those 164 are all but 11 of
the 175 that remain after this change: 120 on the hull group, 25 on the sails, 13 in group Y and 6 in group L. The
hull is one skin, authored inside out (its sheet reads `volume agreement -1.00 ... reversed whole, 31139 rewound`;
from the side, a Blender cast on a grid of 0.25 meets the back of the split file's hull parts on 2,233 cells and of
the fused hull on none), so its faces that showed the sky a front in the download no longer do. The Vehicle Lab's
Two-sided role is the tool for that and was not tried here. The sails are doubled by their role in the Lab. Groups Y
and L were not looked into.

**What the straight-down census cannot see.** The brig's sails are open, and a face with a sail anywhere over its
centroid is "covered": it does not vote. The deck was turned on the 222 of its 499 down-facing faces that have
nothing over them (38 % of its surface). Three sheets of the hatch covers have a sail over the centroid of every face and the deck
0.7 beneath (the audit's measurement): nothing voted, they are kept, and 17 faces, 9.0 of that group's 17.9 of surface, still face down. The
census counts 11 cells of them for the same reason it is blind: it looks along the same line. The game's camera
looks from 28 to 80 degrees below the horizon and can see under a sail. No oblique census was made.

**Four cuts.** The corpus refused two before the first push, and a review refused the first push.

1. The down copies of faces doubled by duplication voted. On HMS Roberts 33 sheet lines named the rule, 32 of them
   sheets with nothing written: 18 of nothing but such copies, 14 of the next kind.
2. A 40-face sheet of the Steam Frigate, the underside of a slab with the slab's top a hair behind 12 of its faces,
   was turned whole on one face past the edge. A twin behind a face is a vote to keep since.
3. The first push (01b10592). It passed the corpus. A reviewer built 16 fixtures and ran each with the rule on and
   off; six showed a defect, four of them in the written mesh:
   - A down-facing plate lying in the plane of an up-facing deck reads as open to the sky, because the column does
     not see what is nearer than its skin (the 14 sheets of the Roberts). The hidden-twin pass undid the turn where
     the plate lay wholly on a deck of its own group at weld 0. With the plate 0.01 past the deck's edge, the deck
     in another fuse group, or a weld of 0.001, both came out facing the sky in one plane; with the rule off, one
     surface.
   - Covered faces do not vote, so with nothing voting to keep, one open face of 101 (1.5 % of the surface) turned
     the sheet: the underside of a slab whose top lies beyond the twin reach (0.5 % of the GROUP's longest extent) or
     in another group. A top chamfered by 0.1 gave 138 open faces of 2,000, and all 2,000 turned.
   - The same slab with its edge band in the underside's sheet, cut finely (thickness 0.0092, under the gate): the
     band came out facing inward, 400 faces of it. With the rule off the band faces outward.
   - The veto "seen from above it shows more fronts than backs" counts faces. It took back the turn of a sheet
     whose few up-facing faces outnumbered its down-facing ones, and the sheet stood in the `decks wound down:` count
     all the same.
4. The final cut. A face that lies on one showing the sky its front does not vote and is not turned with its sheet
   (`LiesOnAFront`: a ray up from a hair beneath the centroid, through the group's own faces as the direction pass
   found them and through every other node of the file as stored). The open surface must be a quarter of the sheet's
   down-facing surface. That veto is not asked of this rule's turn, and the count is of the sheets marked where the
   verdict is final. The separate rule for doubled copies and the count after the hidden-twin pass went out again:
   the planted defects showed nothing could reach them any more.
   The final cut gives the brig and HMS Roberts the first push's bytes.

**The quarter.** The measured shares: the brig's deck 38 %, its five small sheets 50 to 100 %, the Roberts' strip
50 %, the reviewer's slabs 1.5 to 7 %, the Steam Frigate's sheet one face of 40. A deck with more of its surface
under sails or awnings than the brig's stays as it is.

**Tests.** Twenty cases in `GlbFuseTests` (the fuse tests go from 202 to 221, one of them the rewritten fixture
below; the whole suite from 3,471 to 3,490): the deck below the belly line; a sheet with a deck over it; bottom
plating at the floor over a keel plank; a wall with a down-facing lip; the vote by area in four rows; a rim; the down
copy of a doubled deck; a plate in the plane of a deck in three rows (inside it, 0.01 past its edge, at a non-zero
weld); the same pair in two fuse groups; a deck of which one plate lies on a patch; the underside of a slab; the
quarter in two rows; a deck with a finely cut ledge; an underside that reaches past its ceiling. One assertion was
added to the sheet the score already turns. Nine more cases came with the follow-up review below (230 fuse tests,
3,499 in the suite). 41 defects planted in the rule as it stands after that review, one at a time, the fuse tests
run on each: 38 are caught. The three let through: dropping `openOver > 0` from the verdict (the quarter already
asks for it unless a sheet has no down-facing face at all; it guards the share's division); winding the group's own
ray tree as authored instead of as the direction pass found it (no fixture has a face on a front that the parity
pass had turned); and turning a face on a front where it also has a twin behind it (a twin behind lies off the
face's plane and a front lies within a hair of it, so the two meet only in a band of two millionths of the model's
height).

**What the tests do not pin.** The exact levelness (-0.8: any value between about -0.86 and -0.06 passes them),
the rim cut at -0.5, and the size of the floor margin.

**Follow-up review of PR #330.** Seven additional cases read the written mesh. Two put an opaque coplanar patch
under a ceiling, in the same fuse group or outside it. The covered back faces did not vote, so they were not
recorded as lying on a front; when the rest of the sheet voted to turn, both surfaces came out facing up. A
confirmed deck turn now checks every down-facing face for a coplanar front before changing its winding. The ray
has a finite range, a hair on either side of the face's plane, so a distant ceiling does not count as that front.
Only a confirmed turn pays for these extra queries. A third case covers a sloping rim whose downward normal is
too shallow to vote: it still keeps its winding where it lies back-to-back on a front.

Four cases put a BLEND or MASK patch in the deck's plane, inside or outside its group. The two outside-group cases
already passed; the two inside-group cases kept the deck facing down because the group's ray tree included
transparent faces while the file's ray tree excluded them. Both trees now exclude those faces. The seven cases
in `GlbFuseTests` comprise five regressions and two passing controls.

Checked afterwards (2026-12-02): the suite's 3,497 at that commit reproduced; the 34 ships fused again, 32 byte for
byte as master's and the brig and HMS Roberts byte for byte as the push before it. Ten defects planted on the
follow-up's own lines: nine caught. The one let through was the ray's end in the tree of the group's own faces: in
the two cases with a ceiling, the ceiling is never in the fuse group, and it covers only the plate that lies on the
patch. `A_ceiling_far_over_a_covered_face_is_not_the_front_it_lies_on` (two rows: the ceiling in the group and
outside it) reaches over a plate that lies on nothing, and that plate must turn with its sheet.

**What this changes on purpose, against an earlier decision.**
`A_level_plate_authored_facing_down_is_left_to_the_evidence` (2026-09-20, after the frigate's "flat blanket": two
plates authored facing down over the boat deck, to be seen from below) asserted that this very fixture stays facing
down, on the reading that there was no evidence either way. Its geometry is the brig's: a level sheet below the
belly line, the sky over it, the bottom beneath it. The fixture now asserts the turn. On the brig the rule turns five
small plates of `Object_4` that lie 0.64 to 0.75 over the deck; by their place they are hatch covers, and turned up
they close the hatches. No ship of the 34 has a plate that is plainly meant to be seen from below and changed. One
that has will show it; the Model Cutter's X mark removes the plate and the Vehicle Lab's Flip role turns a part back.

**What the rule does not reach.**
- A sheet under cover, a sail included (above).
- A deck whose volume is confident: `volumeConfident && volume >= 0` keeps it before the last resort is asked.
- A deck that carries its rim in its sheet, where the rim takes the levelness short of -0.8.
- A face is asked at its centroid only. A reviewer's fixture: the fixture deck (two faces) with a 1 x 1 thing over
  each centroid is kept; one large face under a roof with a 1 x 1 hole over its centroid is turned.
- A deck with some plates authored facing up: 3 of 12 read a levelness of -0.50 and the rule is not asked.
- A face partly on an up-facing face, with its centroid off it, is turned with its sheet: the overlap then carries
  two surfaces facing the same way.

**The Workshop row.** `tools/workshop_golden_drill.sh` over the 45 recipe sources, with master's
editor sources and with this branch's: of the 43 rows that wrote a candidate from the same source on both sides, 42
are identical. The Steam Frigate's row (the five largest nodes of its fused file into one shell, another grouping
than the corpus's) reads `rewound=8829` for 8828: one sliver triangle at 3.17, facing down 0.02 above an up-facing
surface, now faces up. One recipe changed its source between the two runs (the reporter's, to the brig). The HMS
Roberts row fails a split invariant on both sides and writes no candidate, so that row does not judge the one
ship the rule changes beside the brig. 18 rows are red against their goldens before this change and after it
(only the frigate's cause was looked at: the 122 triangles the hidden-twin pass leaves out); 19 sources have no
golden.

**Also not shown.** Nothing was drawn in game. The harness is in scratch
(`C:/tmp/haf-build/brigg/tools`: `fuse_report.ps1`, `corpus2.sh`, `census_top.py`, `diff_tris.py`, `facing.py`,
`plants3.py`, `row_fuse.ps1`, `drill_holes.py`, `drill_holes_src.py`, `render_obl.py`), not in `tools/`; the
reviewer's fixtures are in the worktree `C:/Repo/haf-wt/deckdown-review`, uncommitted.

### A shared buffer, held once

The Model Fuser gathers a part by the vertices its triangles name and keeps every other vertex of the buffers the
part points into once, with a weight (`editor/GlbDisconnectedParts.cs`, the gather of `PlanFuseCore`, 2026-12-02).
Before, it copied a primitive's whole POSITION accessor. The Model Cutter's Split writes each child as an index
accessor of its own over its parent's vertex accessors, so every child was gathered as the whole mesh it was cut from.
The report was the Barbaros: a fuse that left Unity at 24.56 GB on a 32 GB machine, with Windows paging.

Memory below is the process's peak private memory in MiB, written MB.

**The cause, measured.** The split file (`BARBAROS_FBX_fbx_split.glb`, 14.3 MB) has 2,035 mesh nodes and 2,056
primitives over 6 POSITION accessors: 138,456 vertices used by 983 primitives, 86,867 by 565, 15,752 by 492, 870 by
14, and two used once. It holds 242,683 vertices and 191,185 triangles. The fuse report of the run that was reported
reads `Fused 1 part(s) -> 'Fused_Q_Barbaros_Part_1295': 86867 -> 751 verts`, and over its 20 groups:

| | vertices |
|---|---|
| in the file | 242,683 |
| gathered by the 20 groups, summed (several groups are planned at once, not all 20) | 178,013,580 |
| named by their triangles | 238,658 |
| written | 227,531 |
| the largest group (R, 496 parts): gathered, written | 68,674,176 and 43,601 |

**Leaving the unnamed vertices out changes the ships.** That was the first cut. Fused outside Unity from a copy of
the day's inputs it wrote the Barbaros with 564 MB at the peak (2.6 s; 1.6 s when the review ran it again), and its
file differed from the one the Fuser had written in four bytes: the x of one welded class of group H, -1.5184089 for
-1.5184088, one float step. Group H fused alone by master's build gives the Fuser's value, so the step is the cut's
and not the runtime's. A counterfactual build - master's gather of every vertex, with the weld's centroids taken over
the vertices a triangle names - gives the first cut's bytes on that group, and the same report line that the cut had
added (`hidden twins: none left out; kept: ... 1 buried on both sides; of 1 coincident face(s)`). So on that group
the difference is the weight of the unnamed copies in a centroid. Over every ship with a fuse sidecar (34, as in "A
deck wound down"), master's build against the first cut, at weld 0:

| the first cut against master's fuse | ships |
|---|---|
| byte-identical | 18 |
| vertices or normals moved, the same faces written | 6 (largest position step: Espana 0.00195, Project 50 0.00126, Skarv 0.00003; on the Espana one normal is turned over) |
| the written structure differs (faces or vertex counts) | 10 (faces: HMS Roberts 256 fewer, Saleg's Revenge 16 more, SMS Wespe 14 fewer; three with the same faces and other vertex counts) |

A vertex no triangle of the group names is never written. In the weld it joined classes and weighed in their
centroids, it could chain two parts of the group through a part that is not in the group, and it stretched `longest`,
which the weld distance, the coincidence radius, the twin reach and the lap distance are shares of. The first of
these is shown on a ship (the counterfactual above); the other two are shown by fixtures, not traced on any of the 16.

**What the change does.** Those vertices keep their part in the weld and lose their copies. Each primitive's indices
are read first. The vertices they name are gathered as the part's own, ascending by index. For every accessor that
some primitive reads in part, under every matrix it is read with, each vertex that one of those primitives does not
name is kept once after the named vertices, with a weight: the primitives on that accessor and matrix, less those
that name it. The weld classes are taken over all of them. A class's centroid is the old sum: a class whose copies
all stand in one place adds that place once per copy, and a class of several places adds its copies in the order
the old lists held them. `longest` is measured over all of them, as it was. Where the file's frame cannot be read
(below), the group's own frame weighs and counts each kept vertex by its copies.

**"Once" is once per group, per accessor and per matrix.** The review's census (`review/drill-work/tools/census.py`;
its count equals `Result.GhostVertices` on the four files compared):

| file | vertices in the file | named by the groups | kept beside them | peak with the change |
|---|---|---|---|---|
| Barbaros, the report's 20 groups | 242,683 | 238,658 | 2,762,859 | 785 to 1,078 MB (nine runs) |
| 183 P | 30,778 | 30,216 | 337,579 | 450 to 490 MB |
| Sultanhisar | 233,430 | 233,430 | 2,305,955 | 1,500 MB |
| SMS Wespe | 373,810 | 320,871 | 2,540,084 | 1,203 MB |
| HMS Roberts | 1,245,391 | 1,164,704 | 6,417,217 | 2,842 to 3,711 MB |
| Saleg's Revenge | 4,333,660 | 2,975,631 | 11,110,255 | 9,039 to 11,989 MB (six runs) |

- Every one of the 83 real files censused (the 34 ships, the report's Barbaros, 10 other Split files, 30 fused
  files, 8 recipe sources) has one matrix per accessor. A file whose children each stand under a matrix of their own
  keeps the buffer once per matrix and saves nothing: generated, 40 children of two triangles over a 149,769-vertex
  buffer, 1,203 MB to 164 MB under one matrix and 2,102 MB to 2,072 MB under 40. The written bytes are the same.
- A group of one part keeps what it held: its buffer, once (the report's group Q alone: 404 MB before, 448 MB after).
- Keeping these vertices costs memory against the first cut: the Sultanhisar 671 MB then, 1,500 MB now; the Barbaros
  (12 groups) 443 MB then, 758 to 984 MB now. That is the price of the same bytes.
- The report now says it. The first line counts the named vertices, and a group that points into more than it names
  ends with `shared buffers: 751 vertices named by this group's triangles; 86116 more were kept for the weld and are
  not written (1 buffer(s), each once per matrix it is read with)` - 287 groups on 25 of the 34 ships.

**Every ship with a fuse sidecar, before and after.** The same 34 sidecars, each model copied first and fused with a
frozen copy of master's build and of this branch's, the groups of the sidecar, weld 0, on the .NET Framework with
`hafkernels.dll` beside the build: the native kernels, as in Unity (`fuse_measure.ps1` printed `native_kernels=n/a`
for these runs because it asked for a property where `HafNativeKernels.Available` is a field; the same launch prints
`True` since that was corrected, and the Workshop drill's logs say `kernels: native`). All 34 files are
byte-identical. No report line differs except the gathered count and the lap test's lines (and, since the review, the
`shared buffers:` line). 25 ships gathered more than their triangles name. One run each:

| ship | gathered: before | after (named) | time: before | after | peak: before | after |
|---|---|---|---|---|---|---|
| Barbaros (the 12 groups of the sidecar of 2026-12-01; the file is the report's) | 36,924,981 | 44,128 | 26.4 s | 1.6 s | 5,395 MB | 787 MB |
| Sultanhisar | 26,683,055 | 233,430 | 13.9 s | 1.8 s | 4,192 MB | 1,500 MB |
| 183 P | 14,619,550 | 30,216 | 9.3 s | 0.5 s | 2,302 MB | 450 MB |
| Surcouf | 4,975,917 | 82,284 | 9.5 s | 1.0 s | 1,045 MB | 266 MB |
| SMS Geier | 21,405,616 | 712,277 | 14.5 s | 6.7 s | 4,305 MB | 1,942 MB |
| SMS Wespe | 12,793,051 | 320,871 | 7.6 s | 2.8 s | 2,470 MB | 1,203 MB |
| Saleg's Revenge | 52,942,143 | 2,975,631 | 77.2 s | 58.1 s | 10,612 MB | 9,039 MB |
| HMS Roberts | 22,000,527 | 1,164,704 | 45.4 s | 40.5 s | 4,757 MB | 3,711 MB |
| RSS Centurion (nothing shared) | 500,028 | 500,028 | 10.6 s | 9.9 s | 1,217 MB | 1,125 MB |
| RMS Teutonic (nothing shared) | 237,976 | 237,976 | 3.1 s | 3.4 s | 732 MB | 746 MB |
| all 34 | | | 313.9 s | 210.7 s | | |

- **The spread between runs.** Master's build over the 34 ships took 313.9 s and 293.5 s on two runs; this branch's
  210.7 s on its first run and 184.6 to 186.8 s on four later ones (three of them with the review's changes). The nine ships with nothing shared moved between -6.6 %
  and +10.2 % on the first pair of runs.
- **The Saleg's Revenge's peak did not move.** 10,612, 11,046 and 12,592 MB on master's build over three runs; 9,039
  to 11,989 MB on this branch's over six. Its largest group fused alone, sampled every 200 ms by the review: 1,004 MB
  after the gather, 1,382 MB after the weld, 5,444 MB at the end (master's build 1,061, 1,466 and 5,851). The gather
  is under 2 % of that group's peak; the memory is in the stages after the weld and in the write.
- The Barbaros of the report (20 groups, the inputs of 2026-12-02 14:23): the branch's build writes the file the
  Fuser wrote in Unity, byte for byte, in 1.8 to 2.2 s with 785 to 1,078 MB at the peak, with the native weld and with
  the managed one. Master's build was not run on those 20 groups outside Unity (it needs the memory the report is
  about); on group H alone it took 35.9 s and 3,325 MB (24.6 s and 3,327 MB when the review ran it again), where the
  first cut took 2.0 s and 456 MB.
- The Saleg's and the Roberts keep most of their time: their cost is in the stages after the weld.

**Other welds, other groups, other files: the review's runs** (`review/drill-work/out/table3.md`, the rows in
`out/*.tsv`). 117 more comparisons of master's build with this branch's, all byte-identical, no report line moved
but the count and the lap test's:
- weld 0.2 permille, 5 permille and 2 % on ships that share buffers (master's build slows far more there: the
  Barbaros' 12 groups at 0.2 permille 141.6 s and 6,286 MB, 1.6 s and 1,143 MB with the change; the Surcouf at
  5 permille with the managed weld 284.6 s, then 2.2 s);
- Check mirrored off; the X marks not applied; single groups and pairs of the sidecar (`-Only`); every part a group
  of its own; every group cut in two; the parts dealt round over other groups;
- a second fuse: the fused output fused again, and the file Unity wrote fused again;
- 19 runs on Split files of other kinds (aircraft, vehicles, a helicopter), with groups of the reviewer's making;
- 14 of them with the managed weld (`HAF_NATIVE_KERNELS=0`).
Three pairs are not compared, because master's build was stopped unfinished: the Barbaros' 12 groups at 2 permille
(after 8.5 minutes and 6.4 GB) and at 5 permille, and the 183 P at 5 permille with the managed weld. The third reviewer's four ships at 2 permille (183 P, Skarv, Project
50, Troll) are identical, in 40.1 s, 2.9 s, 10.1 s and 70.7 s before and 0.6 s, 1.1 s, 2.6 s and 59.7 s after.

**The report's changes.** The summary line's first number is the named vertices (`5919 -> 5794 verts` for
`1303005 -> 5794`), and the `shared buffers:` line says what was kept beside them. The lap test (`stitched parts:`
and the lap/trim warning) counts a part's own vertices, and its gate "a part with a quarter of the group's vertices
is the plate, not the strip" takes the quarter of the named vertices. With the buffer's copies counted as each part's
own, every listed part of the Barbaros, the Sultanhisar and the 183 P read `100% verts shared` (on the Barbaros of
the report 1,823 of 1,824), and between half and five sixths of the listed parts on the Wespe, the Saleg's, the
Svea, the Troll and the Surcouf. On 10 of the 34 ships the warning names other parts, seven of them fewer and three more:
the Barbaros 171 -> 152 (and 426 -> 379 on the report's 20 groups), SMS Wespe 24 -> 17, the Saleg's 9 -> 5, HNoMS
Troll 3 -> 1, HMS Svea 34 -> 35, the Svea cut 15 -> 16, the Dragon 14 -> 15. Against the same parts written into
buffers of their own and fused by master's build, the new lap lines agree on 1,340 of 1,342 generated groups where
master's own lines on the shared file agree on 1,155.

**The review's findings** (three reviewers, 2026-12-02: a blind reread with 9,800 generated files fused by both
builds, thirty planted defects with an audit of this text, and the workflow on real files).
- **The group's own frame.** A file with a mesh the reader refuses (a sparse accessor, a second buffer) gives no
  frame, and each group is then measured on its own gathered vertices, every entry weighing one. A kept vertex stood
  for several copies there and weighed one: 274 of 2,000 generated files with such a node fused differently from
  master's build, and so did a copy of the Project 50 with one such node added (123,679 written vertices for
  123,661). The frame now weighs and counts a kept vertex by its copies: those 2,000 files, 5,500 more and the four
  ships with the node added are byte-identical to master's build. None of the 293 GLBs under the model library
  takes that path.
- **A count below zero.** A POSITION accessor declaring -3 elements under an index accessor of none was fused by
  master's build and threw `OverflowException` here. Fused again.
- **The tests were thin.** The sixteen planted defects of the first round were all caught, and of the third
  reviewer's thirty new ones seventeen were not, twelve of them changing the written file - most only at a weld
  above 0, which the 34 ships at weld 0 do not see either (the order a class's places are summed in shows only in a
  class of several places). See the fixtures below.
- **Said wrongly here before the review:** that the runs used the managed weld; the Espana's 1.98 as a vertex's step
  (it is a normal turned over); "the spread between runs was not measured"; the Saleg's peak as a gain; "every part
  of a Split file"; "names fewer parts".

**Fixtures** (`Tests/GlbFuseTests.cs`, "parts that share their vertex buffers" and "the old gather as the oracle";
160 fuse tests before, 179 after).
- `BuildSharedGlb` writes the same parts over one POSITION accessor. The hand-made cases assert: the count of
  gathered vertices (20 for five quads, where the accessor counts gave 100) and the same written mesh and report as
  from buffers of the parts' own; the size the lists are reserved at; the length (a third part 100 away in the buffer
  still closes a 0.3 gap at 5 permille); the weld through a part outside the group, with its centroid (1.0875) and
  with unequal weights (1.07143); the written order for a part naming a quarter of its buffer and one naming four of
  1,608; the refusal of a NORMAL, a TEXCOORD_0 and a TEXCOORD_1 whose last element leaves the file where no triangle
  names it; an unindexed part; one kept vertex for a mesh with one loose vertex, and 32 for two parts under two
  matrices; the `shared buffers:` line; the group's own frame by copies, at both of its gates of eight, and the
  file's frame by samples; the count below zero; the same bytes from the managed weld and the native one.
- **The old gather is kept as the oracle.** `GlbDisconnectedParts.GatherWholeAccessors` (thread-static, set by
  nothing in the editor) makes a plan gather every primitive's whole accessor, as the fuse did.
  `The_gather_writes_the_file_that_the_gather_of_whole_accessors_wrote` fuses 600 seeded files both ways and
  compares the bytes: one to three buffers, two to seven parts under shared, shifted and mirrored matrices, vertices
  on a grid and a small step off it, parts naming a few triangles, every vertex or none (no indices), welds from 0
  to 7 %. 554 of them keep vertices beside the named ones and 321 weld; each axis of a vertex steps off the grid by itself, so that two places of a class may differ in one coordinate only. The scale on every node makes a world
  coordinate a full double, so the order of a sum shows in its last bit.
- **Planted defects.** All 55 planted defects (the first 16, 9 in the review's own new lines, the third reviewer's 30) were run against the finished tests, one build each: 50 fail at least one test, and the five that pass change no output in any run made (a comparison of -0.0, a choice between two orderings that agree, a division by a count of one, an array's size, a mark that another line also sets).

**The Workshop row.** `tools/workshop_golden_drill.sh` over the 45 recipe sources, with master's editor sources and
with this branch's (the base checkout stood at 1dd3de50; the files the drill compiles are identical there to
master's f5a8321d). 44 rows wrote a candidate on both sides and 39 are identical. The other five differ in one
number, the first of `verts=`: 183 P 152602 -> 30006, the Ilya Muromets 689611 -> 61858, the Triconter
113379 -> 90997, Ship U 94264 -> 88534, the Gatling gun 11201 -> 8747. Two of the five had a passing golden that
holds the original source accessor count, `sikorsky_ilya_muromets_split` and
`jurassic_the_hunted_gatling_gun_vehiclelab_roundwheels`. The review kept that input metric in the golden row.
The Workshop list and fuse report show referenced vertices, and the golden still checks the emitted vertex count.
The five differences above are therefore those of the commit before that review; with the row printing
`SourceAccessorVertices` the drill on the reviewed head (33820d97, 46 sources by then) gives 8 pass, 18 fail and 20
without a golden, as master does, with both goldens green; in all 15 failing rows that reach the FUSE line the first
number is the golden's. `VerticesBefore` is under no golden since; the unit tests hold it.

**The Workshop's list.** `Analyze` gives a row the vertices its primitives reference (`MeshPlan.ReferencedVertices`);
a blocked part keeps the accessors' counts and a mesh without triangles shows 0. On copies of four Split files of the
model library every row was compared with a count made outside the editor's code (per primitive the distinct values
of its index accessor), and one-part fuses were sampled for the report's number:

| File | Rows | Rows equal to the outside count | One-part fuses sampled, `VerticesBefore` equal | Sum of the list before | after |
|---|---|---|---|---|---|
| `BARBAROS_FBX_fbx_split` | 2,035 | 2,035 | 62 of 62 | 192,945,005 | 249,866 |
| `sikorsky_ilya_muromets_split` | 165 | 165 | 83 of 83 | 689,611 | 61,858 |
| `khelandion_2_split` | 149 | 149 | 75 of 75 | 5,202,111 | 393,646 |
| `jurassic_the_hunted_gatling_gun_vehiclelab_roundwheels` | 8 | 8 | 8 of 8 | 11,201 | 8,747 |

Not in those files: a blocked part, an unindexed primitive, a mesh whose primitives share one POSITION accessor (the
Barbaros has 19 rows of several primitives, each on a buffer of its own).
`The_Workshop_filter_counts_referenced_vertices_per_primitive` holds the shared, the blocked and the empty case,
`The_Workshop_filter_counts_an_unindexed_part_by_its_buffer` the unindexed one. Not looked at in Unity: the list itself and its slider.

**What reads the count.** The status line and the report file print `VerticesBefore`.
The Vehicle Lab's role carry (`VehicleLabRules.FuseReportGroups`), `tools/recipe_migrate.py`
and the advisor's export read part names only (the review ran each on an old and a reworded report: identical).

**Not decided here.**
- Whether a vertex of a part that is not in the group should weld the group. It does, as before, and
  `Vertices_no_triangle_of_the_group_names_still_take_part_in_the_weld_as_they_always_did` locks it. The first cut's
  table above is what the other answer does to the ships.
- For a Split child `longest` is the length of the mesh it was cut from, not of its group, though the dial said
  "each group's length". Kept, and now said in the tooltip, in the report's header and in Editor-Tools.

**Found and not changed.**
- In the fallback the report still says the frame is `(the model's, fused or not)`; there it is the group's.
- A coordinate that is not a number, with the managed weld: master's build allocated 13 GB and threw
  `OutOfMemoryException` on 6 of 500 generated files; this branch's run was stopped at 7.8 GB. With the native
  kernels both refuse 489 of the 500 in the same words.

**Also not shown.** Nothing was run in Unity and nothing was drawn in game: Unity's memory and time with the change
are not measured, and neither is Mono (every run here is the .NET Framework). In Unity the Barbaros' weld took 709 s
and its gather 58 s summed over the groups, while paging (its own report's `timing:` lines). The Workshop's Split
still writes shared buffers. The Vehicle Lab's probe and Blender's importer were not examined for the same cost. The
editor's steps after `FuseGroups` (the unseen-faces pass, the sidecars) were not run. The harness is in scratch
(`C:/tmp/haf-build/fusegather`: `tools/` and the reviewers' `review/*-work/`), not in `tools/`.

### A model mirrored as a whole

"Check mirrored parts" asks each mirrored part's own normals when the file has no plain part to compare it with, and
turns the mirrored parts no fuse group names the same way (`editor/GlbDisconnectedParts.cs`: 3b of `PlanFuseCore`,
`UnmirrorLooseParts`, `EveryMeshNodeMirrored`; 2026-12-07). The report was a T-28 from Sketchfab
(`t-28_early_with_kt-27.glb`, 72 mesh nodes, 38,074 triangles with an area) that came out of the Fuser and the Vehicle Lab with
its turret, wheels and half its tracks see-through, the box ticked.

**The count.** Rays from ten directions (above, below, the four sides, four obliques from above) on a 0.09 grid, read
from the GLB itself; a cell is see-through when no face at the first hit faces the ray, so a surface doubled by
duplication is solid. A mirrored node's triangles are read reversed, as glTF asks, unless the row says "as stored".
73,052 cells hit in all. Scripts: `C:/tmp/haf-build/t28` (`census_dir.py`, `census_sum.py`); every fuse outside Unity
with a frozen copy of the test DLL (`fuse_report2.ps1`), from a snapshot of the user's files taken before the first
measurement.

| file | see-through cells of 73,052 |
|---|---|
| the download, read as glTF asks | 69,342 |
| the download, as stored | 2,812 |
| fused by master, the box ticked (the user's file: the same ten numbers) | 12,974 |
| the Vehicle Lab's Spin output of the user's file | 12,974 |
| fused by this change, the box ticked | 186 |
| fused by this change, the box off | 12,974 (the bytes of master's) |

By fused part, master against this change, the box ticked:

| part | cells | master | this change |
|---|---|---|---|
| turret (T, 1 part) | 8,131 | 6,586 | 0 |
| hull (H, 23 parts) | 46,751 | 1,614 | 162 |
| tracks (C and D) | 9,958 | 767 | 24 |
| secondary turrets (S, 7 parts) | 3,458 | 3 | 0 |
| gun (G, 2 parts) | 713 | 0 | 0 |
| the 37 parts in no group (36 wheels) | 4,041 | 4,004 | 0 |

**The cause.** Every one of the 72 mesh nodes has a negative world determinant: one ancestor mirrors the whole
model. Both materials are double-sided, so the file's own viewer shows no winding. The check judged
`0 of 35 mirrored part(s)`: it needs a mirrored part welded to a plain one. With every part left reversed, the
direction passes turned 19,902 of the 27,398 grouped faces back and left the turret's largest island as it stood
(`1275 faces ... volume agreement -0.12 thickness -0.0062, inside-out score -0.19 ...: kept`).

**The parts' own normals, checked against the count.** Per part: do the stored normals agree with the stored winding
in the mesh's own space? Under a mirrored node, normals that OPPOSE it point the way the stored faces do in the world
(`normals_vs_winding.py`; every part of the file is at 0 % or 100 %, within 6 faces). Against that, per part, the
cells in which a camera's first hit shows the stored front or the stored back (`census_part.py`, ten directions, a
grid of the longest side / 160, cells where both facings lie at the hit left out):

| model | mirrored parts, normals oppose | stored front / back | mirrored parts, normals agree | stored front / back | plain parts |
|---|---|---|---|---|---|
| T-28 | 64 | 67,019 / 6 | 8 | 0 / 2,729 | 0 |
| SS Romanic (split) | 856 | 11,114 / 51 | 0 | | 940 |
| Confederate frigate | 268 | 5,173 / 6 | 0 | | 693 |
| RSS Centurion | 912 | 1,360 / 0 | 0 | | 1,249 |
| España | 1,855 | 1,070 / 3 | 0 | | 2,348 |
| SNS Dragon (81 more without normals) | 931 | 233 / 0 | 0 | | 1,847 |
| Schnellboot S100 | 0 | | 16 | 24 / 6,876 | 126 |
| RMS Teutonic | 687 | 3,301 / 6,317 | 2 | 4 / 0 | 746 |

Seven of the eight agree with the rule; the Teutonic does not (its plain parts show the stored back in 3,228 cells of
9,903 as well). The Romanic and the Teutonic each have a second file with a sidecar that was not counted; the other 29
files with a fuse sidecar have no mirrored part (`corpus_normals.py`).

**The first trigger was refused by the corpus.** First cut: ask the normals whenever the seams of the whole fuse
judge fewer than three mirrored parts. Each of the 39 files with a fuse sidecar under `D:/3DModels` was fused from a
snapshot by master's build and by the cut, the box on and off (`corpus.sh`, `out/corpus-t1`). Box on: 37 written to
the same bytes, the T-28 and the España different. The España's fuse judges 1 of its 930 grouped mirrored parts, so
the cut un-reversed all 930 and rewrote the 925 loose ones; the count is 28 of 26,185 cells before and after at a
grid of 34.8, and 281 of 318,244 before and after at a grid of 10. Box off: all 39 the same bytes, and six España
groups gained a warning about faces that do not show. The trigger is now a property of the file: no plain mesh part.

**The narrowed build** (frozen copy, sha256 `460d4f6a4ebc711c`): the same 39 files, box on and off (`out/corpus-t2`).
Box on: 38 written to the same bytes, the T-28 different. Box off: all 39 the same bytes. Report lines, timings
aside: none differs on the 38 in either mode; the T-28's box-off report gains five groups' warnings and counts. The
T-28 of that run carries the groups the user saved after the first snapshot was taken (four parts moved from the
hull's group to the turret's, one more in the hull's): master 12,957 see-through cells of 73,052, this change 186.
The tables above are the earlier groups.

**The Vehicle Lab, walked to its end outside Unity.** A scratch program against a frozen copy of the test DLL
(`C:/tmp/haf-build/t28/consumer`: `LabDump.cs`, `lab_census.py`, `compare_facing.py`) ran the Lab's reader and rig on
the old and the new fused file, with no roles marked (no recipe of this tank is saved):

| stage | old fused file | new fused file |
|---|---|---|
| `BlenderVehicleRig.RunStage1` (import, flatten, transform_apply) | 12,974 | 186 |
| `BlenderVehicleRigInProcess.Run`, the written Spin GLB | 12,974 | 186 |
| the probe's part meshes (`VehicleProbe.Run`), as the preview drew them before this change | 8,970 | 4,190 |
| the same meshes in the order the preview emits now | 12,974 | 186 |

The rig reverses the triangles of all 37 mirrored parts (10,676 of 10,676) and leaves the 6 fused ones as stored; the
probe kept all 43 as stored, so the preview before Generate showed a mirrored part's other side. `PartMesh.Mirrored`
is true for exactly those 37, and with it applied 38,074 of 38,074 triangles face as the rig's stage-1 triangles do,
in both files. The preview gate test (`VehicleProbePreviewGateTest.Parts`) summed each part's facing from the stored
order under the node's transform on both sides; the Blender preview FBX keeps mirrored nodes as negative scales
(`rms_teutonic_probe.fbx`: 689 of 1,436 nodes), so the two agreed while Unity drew them differently. It now takes
the drawn side.

**The review, before the first push.** A reviewer with a worktree of its own wrote 48 fixtures against the commit,
each expectation taken from the input and the contract; 15 failed. Fixed: a child index written as `1.0` or `"1"`
was a child to the fuse's matrix reader and not to the new parity, so a plain part (mirrored twice) was taken for a
mirrored one and written inside out - both now read the token the same way, and a loose part is turned only when the
world determinant agrees; a loose part with a mode or an extension written as text, or accessors that declare two
thousand million vertices, failed a fuse master completes (three cases, the box on) - whatever a loose part holds, it
is left alone and the fuse goes on, and a declared count sizes nothing; a node with a scale of `"1e999"` failed the
fuse with the box off too; a plain skinned node, or a plain node whose mesh is lines only, switched the normals off
though the fuse can never take either into a group - a part is now a node with a triangle mesh and no skin; two nodes
that share a mesh under different mirrors got the first one's answer - each answers for itself, the copy is shared;
with the box off nothing named the loose parts - the last group's warnings do. Left open, in the
[Review Backlog](Review-Backlog.md#model-workshop--check-mirrored-parts-by-the-parts-own-normals-left-open-2026-12-07):
a second fuse of the output can turn a repaired loose part back; the box-off warning counts faces still reversed, not
faces the box would change. 44 of the fixtures are kept (`Tests/GlbFuseTests.Review.cs`); held among them: indices of
every width and more than 65,535 vertices, morph targets, a mesh shared with a grouped part, a rotated and unevenly
scaled mirror at the nine-in-ten bar, the same bytes on a second run and with 1 or 8 workers, the compaction line
last. **The reviewed build** (frozen copy, sha256 `f8de1dbcb4969126`) writes the T-28 to the bytes of the narrowed
build with the box on and to master's with it off, and the corpus again: box on 38 of the 39 files to master's bytes
(the T-28 different), box off all 39, no report line of the 38 different in either mode (`out/corpus-t4`; one comment
was added to the source after that build).

**Tests.** `PartMesh.Mirrored` is asserted in `NativeKernelsTests` (a mirroring matrix, a plain one, a mirroring
bake of the second model, where the flip is in the triangles and the flag stays off). Four in `GlbFuseTests` and the
reviewer's 44, 339 in the three fuse classes (291 before); the four: a file whose every part is mirrored
(three groups and four loose parts: stored outward, standard, without normals, eight quads in ten), box on and off; a
group fused alone and the nine-in-ten bar; a file with a plain part (a ship, and one plain quad far from everything)
written to the same bytes with the box on and off; loose parts under one mirrored root (a mesh two nodes share, a
primitive without indices). Twenty-one defects planted one at a time in the rule (`plants.py`): nineteen caught, by one to eighteen of those
tests each. The two not caught are the two tests of "does this loose node mirror" (the parity up the parent chain, the
world determinant): each holds every fixture without the other; planted away together, four tests fail.

**Seen in Unity, once.** The user fused the tank with the change in the Model Fuser (17:07 and 17:20, the same
bytes; counted: 186) and probed it in the Vehicle Lab. It looked as see-through as before: both materials are
`alphaMode: BLEND` and the previews drew BLEND without depth, whatever the facing (`face_alpha.py`: the body's faces
sample a mean alpha of 254.7, the tracks' 199 to 204). With `PreviewRules.BlendDrawsSolid` in the editor the user's
screenshots show the tank solid in the Fuser and in the Lab, its 36 mirrored wheels included.

**Not shown.** In Unity: Generate on the new file, the unseen-faces pass and the sidecars beyond that one fuse, the
preview gate test and the headless preview test (Unity only: compiled by `tools/editor_compile_check.sh` and
reasoned, not run), and the unit in game. The Generate above
had no roles marked, no inside-out fix and no Double-sided. The count samples ten directions; a face seen only from
another one is not in it.

### Rigid links at the wheels' pace, and a roller under the belt's line

Two changes to the tread rig, in `editor/Tools~/vehicle_rig.py` and its C# port together
(`editor/BlenderVehicleRig.Tread.cs`: `TreadLinkCells`; 2026-12-07), from a T-28 (`t-28_early_with_kt-27_fused.glb`,
36 wheels, two tracks of 171 molded links) generated with Rigid links, Spin -360 in 15 frames, Tread speed 8.

**The harness.** The Lab's Generate outside Unity (`C:/tmp/haf-build/t28/tread`: `build.sh` compiles the drill's file
list with `inproc.cs`, `make_recipe.py` writes a recipe from the Lab's own names files, `VehicleRigJobs.exe` turns it
into the job). Before any change it wrote the user's `_Spin.glb` byte for byte. Blender runs the script on the same job
(`run_bl.py`); `bones.py` lists the link bones' rest places; `render_tread.py` renders chosen frames.

| | loop | links per track | spin cycles | frames | advance per cycle |
|---|---|---|---|---|---|
| as reported (Tread speed 8) | 34.60 | 43 | 86 | 1,290 | 0.402 |
| roller rule, Tread speed 8 | 31.11 | 43 | 77 | 1,155 | 0.404 |
| roller rule, `treadpace=wheels` | 31.11 | 43 | 6 | 90 | 5.185 (rim 5.201) |

**The pace.** From the reported run's log: physical link 0.202 (the dial's unit; the log's "link pitch" is 0.166), drive wheel d=1.66, road wheels rolling at -60 degrees a
cycle (the belt's pace), sprocket, idler and the eight return rollers at the dialed -360. With the tag the road wheels
roll at -840.

**The roller.** In the reported file the link bones double back twice per side (rest places, links 4-6 round x 5.7
and 18-20 round x -3.4); the log of the new run names those two rollers per track, and no step between neighbouring
links is shorter than 0.6 of a link. Renders (the wheel-paced file at frames 7, 40 and 67, the dial-paced one at 100): the top run lies over all four rollers.

**Blender against C#, bytes of the exported GLB:** the T-28 at both paces, and the new drill fixtures `fx_links_pace`,
`fx_links_roller` and `fx_r_tracks_hybrid_roller` (the conveyor): equal. Against the build before the change the three
fixtures differ, as they should.

**The saved recipes with tracks, old build against new (C#):** Bredley_Low, GB86_Mark_I_Male,
GB86_Mark_I_Male_split_fused, mark_i_male, mk_i_heavy_tank byte-identical. jagdpanzer_iv_late_prod3 differs: a top
roller at x 1.52 on each track was looped the same way (one link doubling back there in the old file); loop 13.37 ->
12.29, 27 -> 25 links.

**Tests.** `VehicleRigTreadTests`: the pace at three Spin angles (cycles = the nearest whole number to loop / rim
travel, every link back at its place on the last frame, and a link on a straight run travelling exactly the advance in
one cycle), the tag inert on the conveyor and on static tracks, the floor at the dial's first step, the whole circuits
under a longer wave rock with the ground wheel rolling against them, the pace read from the tread's own carriers, a
roller under the line (the belt's length equals the model's without the roller), one proud of it (no log line, no
loop) and a road wheel short of the band. `VehicleRigArgsTests`: the tag only beside `treadmode=links` on tracks that run;
the recipe key. Planted once: the roller rule switched off fails the roller test.

**The review (2026-12-08).** Two reviewers in their own worktrees. One wrote 61 fixtures of odd shapes
(`C:/tmp/haf-build/review353a`: `mk.py`, `run.py`, `glb_anim.py`, `steps.py`): Blender and C# wrote the same bytes on
all 60 that run to an export, before and after the fixes. Measured from the exported clips before the fixes: under a
wave rock of 120 frames the belt travelled 9.37 while the sprocket's rim travelled 25.13 (`pv_rock_road`); with two
tracks rounding to 2 and 3 cycles the road wheels turned 1.5 times the belt (`pv_round_boundary`); a roof part marked
Rotor set the pace at d=2.40 beside sprockets of 1.00 (`pv_rotor`); a road wheel short of the band left two links 0.037
apart against a median of 0.164 (`rv_road_reflex`). After: `pv_rock_road` runs the loop 3 times in 120 frames, 3.544 per
cycle against a rim of 3.142, the road wheels at -812.2 degrees (3.544 of rim); `pv_round_boundary` 3.150 and 3.204 per
cycle with the wheels at 3.204 (the rim asks 3.787: the fit to whole cycles is 17 % off at two and a half cycles);
`pv_rotor` reads d=1.00; `rv_road_reflex` has no short step. The T-28 (the user's last setup, 144 frames) and the six
saved recipes are byte-identical before and after the review's fixes. Two drill fixtures were added
(`fx_links_pace_rock`, `fx_links_road_short`), equal between Blender and C#.

The follow-up review checks road-wheel rotation with different advances on the two sides and checks the closest
wheel-paced advance at adjacent circuit lengths. In live parity, 57 saved recipes and 215 fixtures produced
259 matching jobs and 208 byte-identical GLBs, including `fx_links_pace_asymmetric`. Unity batch Generate also
produced identical T-28 GLBs on the C# and Blender backends. At 24 frames per spin cycle the 144-frame clip
advanced 5.185 and 5.183 units per cycle, against a 5.201-unit rim target.

**Seen and not seen.** The user generated the T-28 in the Lab with the change ("tread speed is now directly linked to
wheel speed", "the wheels look fine now, no more pile up") and switched the Bradley to Rigid links ("it looks
significantly better"); the Factory baked InfantryTanks and AntiTankIFV from the shorter clips without a new warning
(`Editor-prev.log`, `Editor.log` of 2026-12-08). Not seen: the game. At -360 in 15 frames the T-28's belt moves 0.35 per
frame, half a merged link, which a display can show as a shimmer. The Jagdpanzer's new file was compared by its bones
and one render with its skirts on; its top run is not visible in that render.

### Keep the texture in place

`reducetexture=bodies,deck` (recipe key `keepTexture`, one box per reduce dial, 2027-01-01): the tiers of stage 2 it names cut with
`editor/TextureReduce.cs` in place of `BlenderDecimate`; a rope tier's textured parts are welded instead of dissolved first.
(`reduceKeepTexture`, the first day's one box for the whole vehicle, is still read: every group but the ropes. **All** ticks the same groups.) Blender has no such collapse, so **no parity drill covers it**; the
parity run, the Vehicle Lab golden and the Generate acceptance test switch it off and compare the rest of the recipe
(`VehicleRigJobs`, `GenerateHeadless(blendersCut: true)`). A recipe without the keys sends the arguments it always sent.

`Tests/TextureReduceTests.cs` runs plates of 768 triangles through stage 2 itself. The texture, shading and seam-line checks are also run on
Blender's cut of the same plate and must fail there, so none of those can pass by being blind: the picture on both sides
of a seam, a picture that bends without a seam, source vertices only, the line between two flat colours, a 30-degree hard edge,
a dome's round shading. The others hold one rule each: a seam (UVs or corner colours) that ends inside the plate, no face
mirrored in the texture, a collapse refused from one end and made from the other, two faces back to back, the face count of a
steep dial, the cancel, a flat colour written with rounding noise, coordinates that are no number, the
normals of a mesh of more than 65,536 corners, the time a hub of 2,000 separate pieces takes, and for each group that only the group named is cut this way. The window's fields and the three
comparisons that leave the box out are checked as source text only.

The rope tiers have tests of their own: a welded ladder at a dial of 90 keeps its gaps open (the same ladder in a group without the rule
grows to ten times its surface, and that is asserted too), a rope without a texture or a tick is cut as before, and so is one of
double sheets, a ticked rope dial below zero does nothing, a net that loses most of its surface is reported, and a group of four
different parts decides and reports for each by its own name.

Thirty-one plants (a rule removed, the tests run): each caught by a test that passes without the plant. The first round of tests caught only some of the first ones: with the slide's
cost switched off they all still passed, because on a plate with a straight picture the seam's line alone holds it. Two more rules
removed in that round changed nothing that could be measured on five models, and were taken out of the code.

Measured once (2027-01-01, this machine, a tool outside the repository; saved recipes at their own dials, the reduced surface
sampled evenly, each sample held against the nearest source surface of the same material and direction). Slid = the share
of the surface whose picture sits more than 0.1 % of the model's size off; moved = the mean distance to the source surface,
in % of that size:

| recipe | slid, Blender's | slid, kept | moved, Blender's | moved, kept |
|---|---|---|---|---|
| USS Iowa | 15.7 % | 0.9 % | 0.0020 | 0.0048 |
| HMS Roberts | 23.7 % | 0.1 % | 0.0015 | 0.0021 |
| HMS Sirius | 7.0 % | 0.5 % | 0.0016 | 0.0043 |
| Sd.Kfz. 251 | 11.6 % | 1.0 % | 0.0077 | 0.0088 |
| Sd.Kfz. 7/2 | 4.3 % | 3.3 % | 0.0282 | 0.0335 |
| T-28 | 18.1 % | 1.8 % | 0.0275 | 0.0288 |
| Renault FT | 8.6 % | 2.4 % | 0.0201 | 0.0179 |
| Portuguese carrack | 5.6 % | 1.3 % | 0.0039 | 0.0096 |
| Cog | 0.7 % | 0.0 % | 0.0001 | 0.0002 |
| SNS Dragon | 0.2 % | 0.1 % | 0.0003 | 0.0008 |
| España | 2.8 % | 0.2 % | 0.0009 | 0.0006 |
| SS Romanic | 1.7 % | 0.2 % | 0.0061 | 0.0084 |
| HNoMS Skarv (one part of 400 triangles) | 45.6 % | 50.7 % | 0.0004 | 0.0008 |

**The rope tiers**, measured the same day on the 17 rope parts of eleven recipes at their saved dials, and in the other direction as well:
missing = the share of the SOURCE surface with nothing left within 0.1 % of the model's size. The first direction alone cannot see a
rope that is gone. It did show the Midway's two sheets (a ladder's gap filled in: 24 % of the surface off), which led to the growth rule.

| textured rope part | missing, before | missing, kept | slid, before | slid, kept |
|---|---|---|---|---|
| USS Midway, railing | 22.8 % | 2.5 % | 0.0 % | 0.1 % |
| SMS Wespe, shroud | 0 % | 0 % | 42.0 % | 0.3 % |
| SMS Geier, railing (before it was left out, below) | 0.3 % | 0 % | 0.2 % | 28.2 % |
| HMS Roberts, rigging | 1.2 % | 0 % | 0.0 % | 13.0 % |
| RQ-4, shroud | 2.9 % | 0 % | 0.0 % | 0.0 % |
| Khelandion, shroud (334 triangles) | 33.0 % | 95.3 % | 0.7 % | 0.0 % |
| Khelandion, rigging; carrack, railing; cog, railing | 0 % | 0 % | up to 0.4 % | 0.0 % |

Here slid counts from 0.25 model units, not from 0.1 % of the size. Eight more parts carry no texture coordinates and are cut as before;
before that rule the box took 62 % of the lines of the España's shroud and 26 % of a Roberts railing, where the usual cut loses none.
The Geier's railing is cut as before too: 81,333 of its 212,202 triangles lie on another one, back to back, and the weld dropped one of
each pair without a word (found in review; the distances above cannot see a back that is gone while its front is there). None of the
other textured parts has such a pair.
Two rules were tried against such losses and left out: a charge for the change in area (no effect) and a refusal to shrink (the lines
stay, but the dial no longer cuts: 42,800 triangles on the España against 14,800). Without the growth rule any closed ladder can fill in at
a dial near 90, with Blender's collapse too (three to four times its surface on the test's ladder).

Stage 2 of the Iowa, .NET: 1.5 s with Blender's collapse in C#, 2.7 s with this one; not timed inside Unity. Renders of the
Iowa's GLB (source, before, after) were compared by eye from the side, the deck and the game's angle.

### The Caterpillar reduce dial

A reduce dial for the tread parts (`caterpillarreduce=<percent>`, recipe key `caterpillarReducePct`; 2026-12-24, user:
"could you make the catapilar a reducable group"), in `editor/Tools~/vehicle_rig.py` and its C# port together
(`BlenderVehicleRig.Stage2.cs`: the `CATERPILLAR` tier and `ReduceLink`; `BlenderVehicleRig.Tread.cs`:
`TreadInstanceLinks`). The band cannot join the reduce tiers as it is: the link pitch and the belt's path are measured
from its vertex pattern, and a weld of the finished track would join neighbouring links. So the dial has three cases.
Static tracks are a weld tier, after `WHEEL`. Rigid links cut their one template link - laid flat, triangulated,
welded within each material, the edges over 40 degrees sharp, collapsed to `max(8, int(welded * (1 - dial / 100)))`
vertices - and every link of the loop is a copy of the cut link. The conveyor, and a track under Rigid links without
a measurable link pitch, are left as they are, and the log says so.

**Two things the work found.** The script evaluates the link's DECIMATE modifier in a scene of its own
(`scene.view_layers[0].update()` and that view layer's depsgraph). `evaluated_depsgraph_get()` on the working scene
would evaluate every object there in the middle of the skinning; measured in Blender 5.1 with a probe, a working-scene
object's stale `dimensions` stay stale across the link's evaluation. And the collapse can place a merged vertex a
little past the end of the link's cell: on a ribbed strip, without the clamp, a copy spanned 1.99903 .. 3.00057 of a
cell of 2 .. 3 at a dial of 95 and reached 3.00017 at 50. Every copy is therefore held to its cell's two ends, in both
implementations. The second was found by a planted defect that no test caught, not by reading the code.

**Fixtures** (`tools/vehiclerig-drill/vehiclerig_fixtures.py`; each must come out equal to Blender through the
export, the C# must have taken the branch itself and Blender's side must show the script's line - `vehiclerig_drill.sh`
fails otherwise):

| fixture | what it holds | the link, welded -> cut |
|---|---|---|
| `fx_links_cat` | a molded belt (cleats, a ridge), dial 60 | 64 -> 24 |
| `fx_links_cat_seams` | that belt as a file with seams and its own normals: the weld merges 96 raw vertices to 64 | 64 -> 24 |
| `fx_links_cat_textured` | that belt with UVs, vertex colours and two materials (two primitives): the weld within each material, the collapse's blend of both layers, every copy's corners | 86 -> 40 |
| `fx_links_cat_cells` | 30 links of two cells: each cell's link is cut on its own | 72 -> 28 and 72 -> 27 |
| `fx_links_cat_flat` | the plain belt of `fx_links`, links merged by the bone wall, dial 50 | 24 -> 12 |
| `fx_links_cat_ribbon` | a ribbon of one sheet, dial 90: a link of 8 vertices, not above the floor, so no collapse | 8 -> 8 |
| `fx_links_cat_nopitch` | Rigid links asked of a belt without a link pitch: the line "not applied" | |
| `fx_r_tracks_hybrid_cat` | the conveyor: the line "not applied" | |
| `fx_c_caterpillar_static` | static tracks: the `CATERPILLAR` tier at 60 beside a Turret box at 50 (81 -> 34 vertices) | |
| `fx_x_caterpillarreduce` | a `nan` percent: the script's exit in stage 1 | |

The drill holds each of these two to Blender's run of the same job. That the tread is then the tread without the dial
is held on the C# side alone (`VehicleRigTreadTests`, positions and faces). In the one-off harness below, Blender's GLB
of `fx_r_tracks_hybrid_cat` was `fx_r_tracks_hybrid`'s byte for byte, and `fx_links_cat_nopitch`'s was
`fx_r_tracks_fallback`'s.

The parity run (`tools/blender_parity.sh`, Blender 5.1 live, 2026-12-24, on the commit with the review's fixes): all
nine drills pass; in the vehicle_rig drill 57 of the 71 saved recipes and 271 fixture jobs, 266 exports, all 266
byte-identical between Blender and the C# Generate, the nine fixtures above among them (six of them cut a link, on
both sides).

**Unit tests.** `VehicleRigTreadTests`: on a flat strip the cut link's copies are all one link, span their cells from
end to end and keep the whole surface (1.0 per cell, as the uncut link), no face joins two links, and a dial of 0.5
changes nothing; on a strip with UVs, two colour layers and two materials every copy's corners carry the template
link's UV, both layers and the same faces per material; on a ribbed strip no copy reaches past its cell and a dial of
95 stops at a target of 8 vertices (the floor is on the target: the modifier's ratio is applied to faces, as in every
tier); through the
stages the conveyor's tread is the tread without the dial, rigid links keep their whole job (loop, cells, pace, rest
places), static tracks are cut in stage 2 and a live tread never is, and a belt without a pitch gets its line.
`VehicleRigStage1Tests` / `VehicleRigStage2Tests`: the malformed tag, the clamp to 0 .. 95, the conveyor's line.
`VehicleRigArgsTests`: the tag only when the dial acts as it is sent (0.54 is sent as 0.5 and is not sent at all) and
never on the fast path, the recipe key, the window's save, load and reset. `VehicleLabRulesTests`: an older project script is refused by name. `test_vehicle_rig_math.py`: the tier's
place, the names taken before `track_names` is emptied, the link's evaluation in its own scene. 4,781 C# tests and 70
Python tests pass.

**Planted.** Sixteen defects, each in its own copy of the tree: the weld before the triangulation, the dial on at any
value, the target computed from the cut instead of the rest, no floor of 8, the tag on the fast path and below zero,
no conveyor line, the conveyor line under Rigid links too, the tier on a live tread, no tier for static tracks, the
copies left in the link's own frame, the copies' faces not moved past the earlier ones, a negative dial kept, no line
for a belt without a pitch, no clamp at the cell's ends, an older script not refused. Fourteen failed a named test at
once; "no floor of 8" and "no clamp" passed every test, which is how the ribbed strip came to be written. With it,
all sixteen fail.

**The review (2026-12-24).** A second reader, read-only, on the first commit. No place where the script and the port
differ. What it found: no dialled link in the repository carried UVs, colours or a second material, so the copies'
per-corner layers were held only by the one-off run below (hence `fx_links_cat_textured` and the strip with layers);
the Lab's old-script refusal and Verify's sentence tested the raw dial where every tier judges the value as it is sent
(at 0.54 Verify said the link is cut and nothing was); the drill's census row "a reduction tier run" matched a link's
line; one assertion could not fail; and "a link keeps at least 8 vertices" said more than the code. Seven more defects
planted against the fixes (the UVs at half the offset, the corner colours, the point colours and the materials all on
the first copy, the tag sent for a dial that does nothing, the tag on the fast path, the refusal reading the raw
dial): all seven fail a named test.

**On a model.** A Mark I tank (`GB86_Mark_I_Male_split_fused.glb`, its recipe of 2026-12-07, 42 links a side), with a
one-off harness outside the repository (the Lab's C# Generate and Blender on the same job, as in the section above):

| dial | a link, welded -> cut | triangles, both tracks | triangles, the model |
|---|---|---|---|
| 0 | | 6,048 | 9,668 |
| 30 | 48 -> 30 | 4,032 | 7,652 |
| 50 | 48 -> 24 | 3,024 | 6,644 |
| 70 | 48 -> 16 | 1,680 | 5,300 |

Blender and the C# Generate wrote the same bytes at 0 and at 50. Rendered at frame 100 from the side and from above,
the track at 50 reads as the track at 0; at 70 the band is still closed and the plates' texture has started to smear.

**Not seen, not covered.** The row in the Lab's window (the editor compiles headlessly; the window was not opened),
the Lab's preview and the game. The advisor (`tools/advisor`) does not know the dial. No drill fixture is known to
carry a vertex past its cell's end, so the clamp is held by the C# unit test and by the script's source guard, not by
a comparison with Blender.

### Links per track

A link count for Rigid links (`treadlinks=<n>`, recipe key `treadLinkCount`, the Lab's *Links per track*; 2026-12-25,
a half-track whose tracks are smooth bands with the links only painted on: "I want them to move correctly ... like the
other tracked units"), in `editor/Tools~/vehicle_rig.py` and its C# port together (`BlenderVehicleRig.Tread.cs`:
`TreadLinkCells`, `TreadInstanceLinks`; `BlenderVehicleRig.cs`: `TreadLinkCountOf`). At 0, or without the argument,
nothing changes: each rule below is gated on the count.

**What stood in the way, found on the model.** The half-track (`sd.kfz._72.glb`, 138 units long, each side's track two
smooth bands, fused to one part per side in the Model Fuser) logged `link pitch: 0.000` and rode the carrier fallback:
rendered at frame 7 of 15, the bottom run sagged below the road wheels and the rear wrap folded. Before the change a
copy of the model was prepared by hand (scaled to metres, the flat bottom run cut across every 0.2), and the search
for a cut that gave level links showed three separate causes:

- **The pitch search assumes metres.** It reads periods of 0.04 to 0.5 units. At 138 units the model had none to find.
- **The template is the cell with the most faces.** On a smooth band that is a cell where a ramp meets a wheel, not a
  link of the ground run.
- **The path follows the vertices' mean.** The path is the belt round the wheels plus the smoothed offset of the
  vertices' mean per sample, and the slope taken out of the template is fitted over the subdivided band's vertices
  against that path. Two layers with few vertices put inner and outer vertices into different samples. Twenty
  prepared variants of one flat ground run (five cut spacings, four cut positions) gave fitted slopes from -0.57 to
  +0.49; the best pair was -0.049 and -0.033.

**What a count does.** The loop is that many links long, measured pitch or none. The Generate log reports when the
bone limit reduces the requested count. A count below 4 makes 4. The band as modelled is kept for the template.
The smoothing window uses the initial belt length divided by the effective count. The speed dial uses the fitted
belt length divided by that same count.
And three rules replace the measured tread's, for a counted tread only:

| rule | measured tread | counted tread |
|---|---|---|
| centre line | the vertices' mean per path sample | the middle of the band's thickness: each vertex's height above the belt, clipped to the 5th and 95th percentile of all the tread's heights; per sample the point half way between the lowest and the highest, over the samples within the band's longest edge each side |
| template link | the most faces by their centres (within a tenth), straight, lowest | the ground run is the longest stretch of neighbouring links in the lowest tenth of the loop's height, read off the path. The template is its whole link nearest the middle, with a fallback to the nearest link with some coverage in every cell |
| template slope | fitted over the subdivided band's vertices in the cell | level until the cut, then fitted over the template's own vertices |

What a link holds is read off what the band *covers* along the path: a face covers the path's samples from the first
to the last its vertices project to (across the loop's seam when they lie more than half the loop apart), and it
reaches every cell those samples lie in. A link is whole when the band covers every sample of its cells. So a link
shorter than the band's faces counts, and is cut from, the faces that span it, and a link beside a gap in the band is
not taken for a complete one. The "longest edge" is that of the subdivided band in space, across its width included.
If the ground run has no usable link, Generate looks elsewhere on the loop. A counted template must produce
geometry in every cell, so a failed cut reports an error before it can repeat the gap around the track.
A tread under Rigid links with neither a pitch nor a count keeps the carriers as before, and now says so: `no
measurable link pitch ... Set 'Links per track' ... (the bone wall leaves N per track)`, unless the wall leaves fewer
than the four a loop needs. A counted tread prints `RIGID LINKS count: n link(s) asked by 'Links per track'; the
measured link is 0.498` (or `was not found`). Both lines are shown under the Lab's Generate button.

**On the models** (a one-off harness outside the repository, `C:/tmp/haf-build/linkcount`: the Lab's C# Generate and
Blender on the same job; the half-track is the user's fused file as it is, not the prepared copy):

| model | count | links per track, link length | template cell, faces | fitted slope (two tracks) |
|---|---|---|---|---|
| half-track, 138 units | 49 | 49, 3.938 and 3.930 | 38, 26 | -0.0024, -0.0032 |
| the same, re-exported at 0.05 | 49 | 49, 0.197 and 0.196 | 38, 26 | -0.0024, -0.0033 |
| Mark I (measured: 42 links, cell 22, 60 faces, slope 0.0963) | 42 | 42, 0.413 | 30, 24 | 0.0021 |
| Mark I, Caterpillar dial 50 | 30 | 30, 0.578 | 21, 12 | -0.0200 |
| Mark I | 60 | 48 (the wall), 0.362 | 34, 24 | -0.0098 |
| Jagdpanzer (measured: 25 links, cell 22, 40 faces) | 25 | 25, 0.486 | 20, 32 | -0.0026, -0.0025 |
| Jagdpanzer | 45 | 45, 0.270 | 34, 32 | 0.0092 |

Blender and the C# Generate wrote the same bytes on every row, on the Mark I with `treadlinks=0` and with a malformed
`treadlinks=4x` (both the uncounted file), and on the half-track without a count (the hint line). The half-track at 49
has 119 bones and 23,371 triangles. Rendered at frame 7 from both sides, the top and bottom runs are straight bands of
flat links and the wraps follow the wheels. The Mark I's link holds 24 faces at one cell and 12 at another with the
same 32 edges cut: the number of faces depends on whether a modelled station falls inside the cell, not on what the
link covers.

**Three versions, and what two independent reviews found.** Each review was a second reader (a subagent with the
diff and no conclusions) who ran the C# on test bands of its own.

1. The first commit kept the vertices' mean and smoothed the offset twice, and read the ground run off the links "with
   faces" by their centres. The first review found that a link shorter than a face holds no face centre: from 32
   links up on a smooth test band the run broke into fragments of one to four links and the template came off a wheel
   wrap. Fixing that showed the rest: with the run read off the path, the chords over the half-track's flat ground
   run still tilted by up to 0.11, because the path wandered, not the template. A wider window (an eighth of the loop
   each side, twice) levelled the half-track to 0.006 and cut the Mark I's counted links in half, because that tank's
   belly is curved and the offset is what follows it.
2. The second commit took the middle of the thickness (lowest and highest vertex) and counted, per link, the faces
   that reach it, preferring the most reached in the run's middle third. The second review found two things by
   running it. One small triangle 0.2 inside the loop over the ground run moved the centre line by half its distance
   and the template was levelled by a slope of 0.12 it did not have (the mean moved a fifth as far). And a gap in the
   band over the run's middle gave a template of a quarter or half a link, or the "empty rigid-link template" error,
   while a whole link lay on the same run: "the most reached" was judged inside the third only, and a face counted as
   reaching a cell it merely touched.
3. The third commit clips the heights to their 5th and 95th percentile before the thickness is taken, and replaces the
   count of reaching faces by coverage: whole links only. With that the middle third and the preference for many
   faces were redundant and are gone. On the reviews' own cases: the stray triangle leaves the path within 0.01 of the
   band's middle line and the template's slope within 0.005; four gaps over the run's middle each give the one whole
   link, eight faces.

The reviews' other findings, all taken: a count of 1 to 3 made four links of a link length for one to three; the hint
was given where a count could only end in the "at least 4 bones" error; the two log lines did not reach the Lab's
status; the slider, the rule and the script had three upper bounds (now 0 or 4 to 126 in the Lab); a fixture that
could not fail on its own claim (the count on the conveyor, where the tag is never sent) is gone.

**Fixtures** (`tools/vehiclerig-drill/vehiclerig_fixtures.py`; each must be equal to Blender through the export, the
C# must have taken the branch itself and Blender's log must show the line):

| fixture | what it holds |
|---|---|
| `fx_links_count` | the plain belt's 120 molded links cut into 40 |
| `fx_links_count_wall` | a count of 200: merged to what the bone wall leaves, with the warning |
| `fx_links_count_cells` | 12 links at Tread detail 2: two cells, two templates, per link |
| `fx_links_count_cat` | 40 links under the Caterpillar dial at 50 |
| `fx_links_count_layers` | two smooth layers, stations only at the bends and a half step apart: no link to measure, a vertex mean that zigzags; cut into 24 |
| `fx_links_count_sparse` | the same band cut into 52: links shorter than its faces |
| `fx_links_count_nopitch` | the 8-vertex belt cut into 12 |

**Review by planted defects** (one-off scripts outside the repository, `C:/tmp/haf-build/linkcount/pplant.py` and
`pyplant.py`). On the final rules: 62 in the C#, each in its own copy of the tree, and 32 in a copy of the script
against the Python guards, counting only tests that pass on the unplanted copy. All 32 script plants and 60 of the 62 fail a named test. The two that pass every test: the
height above the belt measured straight up instead of along the path's normal (on these fixtures the belt already runs
through the band wherever the path is steep, so the direction changes nothing), and the window one sample narrower (a
margin, held by nothing). It took four rounds to
get there. Of the first 36, two were not caught: a ground-run cell without faces joined the run, and the subdivided
fit was left in for a counted tread. The second looked like dead code; removing it on purpose changed the half-track
(one side took 52 faces a link, the other 26), so the level height limit stays and is tested. The first reviewer's
plants found five rules that no test held (the floor of four links, the first of two equal runs, each vertex once in
the fit, a loop whose every link is low, a link's height summed over its cells); the second reviewer's found six more
and two that were caught only by accident (where the centre line lies, as opposed to how much it ripples; the seam;
the fallbacks). Each has a case now, on a path and a band of its own. Three expected values of mine were wrong before
they ran and were re-derived from the rule.

**The parity run** (`tools/blender_parity.sh`, Blender 5.1 live, on 96b86565, the third commit): PASS, all drills. The
vehicle rig drill ran 54 of 68 saved recipes and 279 fixture jobs through `vehicle_rig.py` and the C# port: 271 of 271
exports byte-identical, 272 jobs through all five stages. The seven fixtures above are among them; the saved recipes
carry no count, so they hold that a tread without one is unchanged. The second commit had passed the same run with
the same numbers.

**Not seen, not covered.** The field in the Lab's window (the editor compiles headlessly; the window was not opened),
and the half-track's own file with a count in Unity, in the Lab's preview or in the game: what ran in the Lab is the
prepared copy, on the measured rules. The measured tread still assumes metres: without a count, a molded track in
other units measures nothing or the wrong link. The count is one number for every track of a vehicle. Geometry that
is no track but holds more than a twentieth of the part's vertices - a mudguard fused into the track part and meshed
densely - still moves the centre line, as it moves the mean: that is the marking's to fix. On a band with only two
stations per straight the window lets the wraps' vertices lean on the straights' ends (the second review measured a
dip of 0.003 there). Coverage is read at the path's 512 samples, so a gap in the band shorter than a sample is not
seen. That the conveyor and static tracks ignore the argument is held on the script's side by a guard on its text
only. The Python tests of these rules are guards on the script's text: what the rules do is held by the C# unit tests
and by the drill's comparison, where a fixture reaches the branch.

### A corner's normal follows its own face

The fuse's vertex-normal step (`GlbDisconnectedParts.cs`, "a corner's normal follows its own face"; 2026-12-25, a xebec
whose sails showed a bright triangle at each end of the foot after fusing: "after fusion some of the vertices seem to
get reverse lighting on the sail"), behind the Model Fuser's box **Fix corners lit from behind**, off by default
(`FuseJob.CornerNormals`, the last argument of `FuseNodes`).

**What was wrong, found on the model.** Each sail is one 428-face island: two skins a hair apart (0.19 units at the
middle of a sail some 200 tall), joined round the rim, authored facing each other, under a material flagged
double-sided. At the tack and the clew the two skins' last triangles lie in one place, wound opposite ways. The fuse
turned the 428 faces outward (`reversed whole`, by the twin evidence: 426 twins in front, 2 behind) and the two tip
triangles of each corner kept their authored winding, as a pair wound both ways does. Each tip shares two of its three
vertices with the next face of its own skin, and a vertex has one normal, signed by the sum of its faces: the tip, the
larger of the two, won, and the face beside it was written with the far side's normal at two corners of three. Before
the fuse no face of the three sails had a normal against its winding; after it 12 had (15 in the group). Drawn with
back faces culled, as the editor's previews draw (Unity's Standard shader), 1,293 of one sail's 179,634 pixels were lit
from the wrong side, from either side, in a triangle at each end of the foot - the picture the user sent.

**The first cut, withdrawn.** Turning the doubled pair together with its skins (both copies, so the pair stays wound
both ways) cleared the sail. Fused over every fused model on the same disk (56 files with a `.glb.fuse.txt`), it
turned doubled faces on 25 of them, 9,229 on one, changed what the hidden-twin pass leaves out on 9 (face counts
moved by -127 to +10) and raised the count of wrong normals on 2. An independent review with fixtures showed why that
matters: on a house stored inside out with a deck of another material laid on its top, the fuse then left the DECK
out and showed the house's own top - the same number of faces, the other material. A doubled region is not the
plain faces' to turn. The rule and its nine tests were removed before any push; neither they nor the review's
fixtures for them are in the repository, and these figures are that evening's runs.

**The rule.** With the box ticked: after the per-vertex sign, a corner whose vertex normal points more than 120 degrees
away from its own face's final winding carries the normal turned over. The vertex written for it is a new one, or one already written
in that place with that normal, the same texture coordinates, the same extra attributes and the same layer lift (the
emission's ordinary test; on the xebec's sails 29 corners needed 2 new vertices, the other skin's vertices served the
rest). Turned-over vertices are written after all others, so a part with none is the file it was, byte for byte. Two
kinds of face ask for nothing: one a million times longer than it is high (a needle has no side: its normal is the
rounding of its vertices), and one too small to sign its vertex in the step before (an area vector under 1e-18, the
same number). The rule does not ask whether the fuse caused the corner: the per-vertex sign never did, and the
`normals:` line reports both kinds.

**Why 120 degrees.** It is a choice, not a gap in the data. On master's fuse of the 25 models above, the corners with a
normal behind their face are a crowd near dead opposite (29,159 within 26 degrees of it) and a thinner spread all the
way down to a right angle (11,677 more beyond 120 degrees, 25,568 short of it); a second count, on real faces of seven
models, found 552 corners between 110 and 120 degrees and 984 between 120 and 130. The line cuts through that spread.
Beyond it the normal is nearer the face's back than its side, and turning it over brings it within 60 degrees of the
face; short of it lies what a smooth normal on a sharp crease looks like from one of its two faces, and those are left
as they were: after the change the xebec still has 470 corners between 90 and 120 degrees behind their
face.

**Review before the push.** A second independent review (58 fixtures of its own, the corpus fused again, plants)
confirmed the measurements below and found four things, all taken in:

- *A needle was given a side.* Three vertices in a line under a node that scales come through the matrix a rounding
  apart; the cross product of the two edges is then some 1e-20 long and looks anywhere - too short to sign its vertex,
  long enough to stand "more than 120 degrees" from it. On one model 32 corners of 11 such faces were turned over and
  17 vertices were left in the file that no face named. The first cut had no guard on the face's size: a guard on its
  area alone had been removed as doing nothing, tested with a needle whose area is exactly zero. The review proposed
  the face's height against the fuse's rounding, a millionth of the group's length, and that went in first. The run
  over the 56 models refused it: on a finely modelled ship (527,704 faces in groups 2 to 16 long) it put well-shaped
  small faces under the line, and 2,470 corners of real faces stayed lit from behind where the unguarded rule had left
  none; over all 56, 2,506 against 2. A needle is a shape, not a size. The guard is now the two tests above: with the
  1e-18, a vertex whose every corner is turned over cannot exist (the faces that would do it are the faces whose sum
  signed the vertex), so no vertex is written unnamed; the shape test keeps the rounding's normals out. Fixtures: the
  review's line of three under three small scales, the same line made large, a speck 1e-10 long with normals behind
  it, and a triangle 100 long that is a needle at a height of 0.00002 and a face at 0.01 in a group 50,000 long.
- *The count of corners "turned in part" walked a vertex's faces once per corner*: at the hub of a fan of 120,000
  faces 23 seconds where master's whole normal step took 18 ms. It is now asked once per vertex.
- *The report line said the vertex "is shared with faces wound the other way"*, which is false on a fold whose faces
  are wound alike. It now says what was measured: the normal stood more than 120 degrees from the face.
- *Three planted defects passed the first tests*: a turned-over vertex shared across a layer lift, shared whatever
  its extra attributes, and written without them. The review's fixtures for them are kept (below).

Two findings stand as limits of the box when ticked. *Only what is drawn stays the same*: every face keeps its place and its winding, but a
corner on a vertex of its own no longer shares that index with its neighbours, so faces that share no index edge with
any other rise from 189,280 to 195,488 over the 56 models. A split by index (the Lab's loose split of a model that
is one mesh object, the game's quad pairing) sees those faces alone; no model on that disk is one mesh object after
the fuse, and the pairing was not measured through a bake. *A turned-over corner can meet the other copy's vertex*:
two copies of a triangle wound opposite ways, on vertices of their own, with normals 119 and 121 degrees from their
faces, end on one index triple where master kept them apart (the review's fixture; over the 56 models pairs of
opposite faces on one triple fell from 1,228 to 1,076 and rose on none, counted by the review before the needle
guards).

**Unit tests.** `Tests/GlbFuseTests.CornerNormals.cs`, 34 cases, every fixture fused with the box unless it says
otherwise; the fuse classes run 378 where they ran 344. The
pinched sail with a tip smaller than the skin's faces (the tip's corners are turned over: 4 corners of 2 faces) and
larger (the skin's: 6 of 4, the xebec's case), both with the windings asserted unchanged and ten vertices in, ten out;
the same sail with the two skins on different texture coordinates (14 vertices, each tip on its own skin's
coordinates); the sail authored the right way round (no line, nothing added); a fold of two faces at 100, 119, 121 and
170 degrees, the last three wound both ways (turned over only past 120, and counted as the source's when the passes
turn the sheet whole); an upright plate doubled on one set of vertices (6 corners of 2 faces, 8 vertices, no two faces
on one index triple); the same twice in one place (the second set shares the first's turned-over vertices); a level
one, whose underside the hidden-twin pass leaves out (a face left out asks for nothing); one with a needle face of no
area; the line of three under a scaling node, small and large; the speck; the needle told by its shape; the sail as
two parts with one material, with colours on one part only
and with two materials (a corner keeps its own part's colour, coordinates and primitive); the plate on a strip with
the Z-fighting box off and on (a turned-over corner does not follow a lifted vertex); and the plate and the sail in
one group (six corners the source's, four the passes'). For the box: the sail and the doubled plate unticked (the
corners behind their faces as before, on the vertices the part came with, the line naming the box, and the same bytes
from every overload that does not name it); two sails in a fuse of two groups, one ticked and one not; and a group
that is planned a second time for the mirrored verdict and keeps its box.
`The_gather_writes_the_file_that_the_gather_of_whole_accessors_wrote` holds over its 600 files unticked as it did (321
end with fewer vertices than they named) and now also ticked, where 300 do.

**Plants.** 32 defects planted one at a time in a copy of the source, the suite green without them: the rule off, the
line at 0 and at 162 degrees, a face left out still asking, the corner marked and the old vertex written, the new
vertex with the old normal, three ways of mistaking a turned-over vertex for a plain one, never sharing and always
sharing a vertex, the two counts of the line swapped, a vertex turned whole counted as turned in part, faces counted
per corner, the line not made, the line not carried into the report, only the first vertex served, the shape test
off, the 1e-18 off, the needle told by the group's size, a slim face taken for a needle, sharing across a layer lift,
sharing whatever the extras, the extras not written, one vertex's answer serving all; and for the box: unticked and
turned over all the same, the two report lines swapped, the overload without the box ticking it, a job of several
losing its box, a group planned again losing it, the plan not handing it on, the plan not remembering it. 32 caught on
the final source - four of them only after a fixture was added for them (the fold wound the other way; the plate and
the sail in one group; the needle by its shape, twice).

**On the user's models.** Each of the 56 fused with master's build and with the change, unticked and ticked, from a
snapshot of the inputs (one-off scripts, not in the repository; the second review repeated the ticked comparison with
its own). Unticked: all 56 are master's files, byte for byte, and 268 groups' reports say the box would act. Ticked,
compared face by face: every
face in the same place, in the same order, with the same winding on all 56, texture coordinates within the emission's
1e-4; every changed corner normal is the old one turned over (within the emission's 0.999, taken twice where both the
old and the new corner share a vertex: at most 3.8 degrees off); no vertex is written that no face names (0 before, 0 after).
8 models are byte-identical, 48 change: 45,456 corners turned over, 29,585 at a vertex the winding
passes turned some faces of and not others, 15,871 that stood so in the source. Corners more than 120 degrees behind
their face, on faces that are no needles (height at least a hundredth of the longest edge): 30,997 before, 2 - one at 120.00 degrees, one on a face 0.0001 long -
after. Vertices over those 48: 16,681,428 to 16,706,402. On the xebec: 111 corners, 59 new vertices on
158,651, the sail group 15 faces with a wrong normal to none, and 0 wrong pixels in the culled drawing from both sides.

**Why it is a box.** The rule was always on at first. A golden of the Bake Tests' Workshop row records the fused
vertex count (`FUSE ... verts=<named>-><written>`), and `tools/workshop_golden_drill.sh --gate` over the 65 recipe
sources read: with master's editor 61 equal their golden and 4 have none; with the rule always on 9 equal theirs and
52 differ, each in that one number and nothing else, by 1 to 3,459 vertices more. A golden is blessed by the Unity row
only, so 52 would have had to be captured again by hand; the user, asked whether to delete them: "can't you just make
an checkbox option?". Unticked, the corners are counted and reported and written as they always were: every overload
and every job that does not name the box leaves it off, the row among them, and the goldens stand. The box is the
window's (as *Check mirrored parts* is), not a group's, and is not saved with the groups.

**Review after the merge.** The pull request was merged the night it was opened and the user asked for one more
critical review. A third independent review, of the box alone, found no defect in its code: it replayed every fuse
input of the 378 tests (1,595 distinct ones, with welds, lifts, mirrored nodes and several groups) on master and on
the merged code unticked, all 1,595 outputs equal; fused four real models with *Check mirrored parts* on and off,
unticked equal to master on all eight; and read every consumer of the report's lines (each reads the first line or by
prefix; the new line is never first). What it found were holes in the tests: each wire of the box was held in one
direction only, and four of its ten plants passed - a group planned again gaining the box, the same group taking its
*Check mirrored parts* tick for the box, an unticked group with the Z-fighting tick turned over all the same, and a
ticked group with that tick losing the box. Seven cases were added for them (41 in the file, 385 in the fuse classes;
the four plants are caught by name, 36 in all). Two things it names stand: nothing automated holds the window's own
line that hands the box to the jobs (the window is not compiled into the unit tests), and the report line that says
the box would act appears on 268 groups of 48 models and so does not single out the visible cases. The unticked claim
over the 56 models was measured at weld 0 with *Check mirrored parts* on and the Z-fighting box off; the other
settings are held by the fixtures and the replay above. A comment in `GlbDisconnectedParts.cs` on the report line
still describes the ticked wording only; it was left so that this follow-up changes no file the parity drills cover.
Beside the review, the user's own run of that night was read back: the file they fused in Unity with the box ticked
is the drill's ticked output byte for byte (Unity's Mono against the .NET Framework), the Vehicle Lab output they
generated from it has all 1,858 sail faces with normals on their own side where the earlier one had 15 against, and
the editor's log since the change holds no compile error and no exception of ours.

**Seen in the editor.** The user fused the xebec in the Model Fuser with the box ticked (2026-12-26): "the corners look
good now with the box ticked".

**What this does not show.** The game was not looked at, and the pixel counts above are a software drawing of the
written file, not the editor's preview. No Vehicle Lab Generate and no bake was run on a fused output of the change; in
particular a pair doubled on one set of vertices leaves a ticked fuse on two, and whether the Lab's import then keeps
both faces was not run (the Vehicle Lab guide's table of sail back sides describes the case as it was). Needle faces
are counted apart because their normal in the written floats is rounding (8,760 corners of needles read as
beyond 120 degrees after the change). A vertex without an authored normal whose faces cancel gets the placeholder
(0, 1, 0): its faces are helped only where that happens to stand more than 120 degrees from them. The corpus ran at
weld 0 with *Check mirrored parts* on and the Z-fighting box off; a weld, a mirrored node and the box have fixtures
only (the review's, of which the Z-fighting box's is kept). The xebec's sails have a third spot each where the two skins pass
through each other (two faces a side, 0.003 apart): it is in the download, no normal is wrong there, and a renderer
that draws both sides shows it. (The first version of this section listed a lighter rectangle in the middle of the sail
in the user's third picture as unexplained. There was none: asked, the user said it was the light on the sail's
bulge. Nothing in the fused file had matched it because nothing was there to match.)

### A moving tread runs along X

A refusal, not a new capability (2026-12-26, the user on a half-track in the Vehicle Lab: "it appears the tracks are
moving around along the wrong axis"). The tread rig reads x as the way a band travels and y as its side - the link
pitch off the bottom run's x, the sprocket and the idler as the wheels with the largest and the smallest x, the belt's
path in the x-z plane - in `editor/Tools~/vehicle_rig.py` and in its C# port alike, and nothing held a model to it.
The Sd.Kfz. 251/22 (`sd.kfz.25122_war_thunder_split_fused.glb`) imports with its hull along Y: each track part is
0.28 x 3.65 x 0.89, the gun runs from y 1.81 to y -2.53. All five recipes with moving tracks saved until then run
along X as imported (the half-track's own, saved since at Yaw Z 90, is the sixth), so this was the first such model, and a defect the script and its port share is equal rows to every parity
drill.

**What it did.** Measured on a copy of the user's files, through the C# stages, as imported and with
**Orientation ▸ Yaw Z** at 90:

| | as imported (hull along Y) | Yaw Z 90 (hull along X) |
|---|---|---|
| loop, `Object_3` / `Object_7` | 2.45 / 1.70 | 7.78 / 7.80 |
| links per track | 5 / 4 | 20 / 20 (40 link bones each at 2 cells a link) |
| template cells' slope, largest | 3.45 | 0.05 |
| bottom-run vertices the pitch search read | 220 | 522 |

2.45 is about the outline of the band's cross-section (2 x (0.28 + 0.89) = 2.34): the path went round the band seen
from its end. The as-imported run printed the lines of the user's editor log digit for digit. Rendered at frame 31 from
both sides, the turned rig's tracks wrap their sprocket, road wheels and idler.

**The rule** (`_tread_runs_along_y` in the script, `BlenderVehicleRig.TreadRunsAlongY` in the port, asked once per
moving track before its bones are made): the track part's world box is longer along Y than along X and no shorter
than it is high, unless the tread's own wheels are spread wider along X than along Y and the part is as long along X
as they are spread. The wheels are the rig's wheel clusters that are not Secondary wheels alone, each at its anchor's
centre (a rotor's hub is a cluster too). The exception is both tracks of a short, wide hull in one part: such a part
is wider than long and still runs along X. The second condition came from the review of the first form, where the
wheels alone decided: with only the two sprockets marked Wheel, the half-track's wheels are spread 1.6 across the
hull and 0 along it, and a band along Y was cleared; a band 0.28 wide does not span 1.6. Then the script prints `VEHICLE ERROR: Track '<name>' runs along Y. Moving treads need the hull
along X. Adjust Orientation to align the hull with X, or enable Static tracks.` and raises; the port dies on
the same line in stage 3. Static tracks and a rig with Spin switched off make no tread bones and are not asked. The
Lab reads the same rule off its part list before a Generate (`BlenderVehicleRig.TrackAlongYInLab`: the boxes turned
by the Orientation dial in the script's order; its wheels are the box centres of the parts marked Wheel, not the rig's
clusters), says so on the Spin section's header, shows a warning under *Static tracks* that names the track, and
offers **Turn the model 90° (Yaw Z)** when it can verify the shortcut. On the Blender
backend a project `vehicle_rig.py` from before the check is refused by name when the Lab finds such a track
(`VehicleLabRules.TreadAlongYScriptRefusal`), like the other settings an older copy would ignore.

**What holds it.**

- *Unit tests.* `Tests/VehicleRigTreadTests.cs`: the rig of the drill's tracked fixture turned onto Y dies on the
  line above; Static tracks and the dial at 90 and at -90 rig it; the fixture along X turned onto Y by the dial is
  refused (the rule reads the turned model); a belt 5 across and 4 long with its wheels 3.2 apart along X is rigged,
  also with a Secondary wheel far out to the side; fourteen rows of the rule itself; the Lab's reading on the
  half-track's own numbers and under all three angles at once. 98 tests in that class from 80, one more in
  `Tests/VehicleLabRulesTests.cs` (the older script's refusal and the window's wiring, read from the sources): 4,967
  in the suite on 2026-12-26. `Tests/test_vehicle_rig_math.py` holds the script's function to the same fourteen rows
  (78 tests from 77).
- *Plants.* 24 faults, one at a time, each restored from a kept copy: 17 in the C# (a tie counted as Y, no height
  test, equal spreads clearing, the spreads swapped, the part not asked to span its wheels, that test made strict,
  the spreads taken in float32, no wheel clearing, the refusal switched off, every wheel asked instead of the
  tread's, the Lab's box rows swapped, its wheels not turned, the dial ignored, the roll before the yaw, a wrong sign
  in one of the matrix's mixed terms, the cure left out of the message, the note left out) and 7 in the script's
  function. All 24 fail a named test. Three did not at first: my first roll-before-yaw plant was no fault (it
  equalled the true matrix at pitch 0; rewritten as the other order whole, it fails), and the strict span test
  passed in both languages until a row with a part exactly as long as its wheels are spread was added. The rows for
  the two sprockets, the float32 spreads and the mixed-term sign answer the review's findings. The script's CALL of
  its function has no unit test and is held by the drill's fixture below.
- *The parity drill* (`tools/vehiclerig_drill.sh`, Blender live). Two fixtures: `fx_d_tracks_along_y`, the tracked
  fixture turned onto Y by the Orientation dial, must be the script's death in stage 3 with the C# dead on the same
  line, on the C#'s own note and Blender's COVER row that the branch was taken; `fx_r_tracks_wide`, the belt 5 across,
  must come out equal through the export, on the C#'s note that it met the shape. Run with Blender live on the
  branch (2026-12-26), once on the first form of the rule and again on the one above: PASS both times - 57 of 71
  saved recipes (14 over the size limit) and 287 fixture jobs, Blender 226 s and 225 s;
  `COVER 1 a moving tread along Y refused by name`, `MODEL 1 a moving tread along Y: the script's own refusal`,
  `MODEL 1 a tread part wider than long whose wheels are spread along X (not refused)`. Run again on 2026-12-28 on
  the branch merged with master (the roll-back of #417 and the staged static bake of #418 beside it), before it
  merged as #422: all 14 parity drills PASS, the vehicle_rig drill on 73 of 73 saved recipes and 308 fixture jobs,
  with the same three rows.
- *Old code against new* (2026-12-26, before the merge with master; not run again after it). The five saved recipes with moving tracks and every drill fixture through the in-process
  rig of origin/master and of the branch, into the same work path one after the other: 292 jobs, 291 with the same
  log and the same GLB bytes (233 with a GLB, 58 with none on either side), 1 different - `fx_d_tracks_along_y`
  itself, which the old code rigged. Run on the first form of the rule and again on the one above, with the same
  counts.
- *The user's model through Blender.* With the branch's script, as imported: exit 1 on the line above, no file
  written. At Yaw Z 90: a GLB whose 409 buffer views of geometry, skin and animation are the C# backend's byte for
  byte; 7 of its 28 images are compressed differently by the two PNG writers (their decoded pixels were compared on
  the first run and were equal).
- *The review's case on the user's model.* As imported with only the two sprockets marked Wheel, through the C#
  stages: the code of origin/master writes a rig with loops of 1.60; the branch refuses `Object_3` on the line above.

The old-against-new run, the plants and the two runs of the user's model were made with scratch scripts that are not
in the repository (one-off: `regress.sh`, `regress_cmp.py`, `plants.py`, `blrun.sh` under `C:/tmp/haf-build/ht251`).

**Seen in the editor.** The user ran it on the half-track in the Vehicle Lab the same evening (2026-12-26), with the
Orientation at 0 / 0 / 90 and the tracks on Rigid links at the wheels' pace: "yes it moves really well now". Their
picture of the window shows both tracks round their sprocket, road wheels and idler.

**The button only where it cures (2026-12-28, the review of PR #422).** The button added a quarter turn to
**Orientation ▸ Yaw Z** whenever a track was named, and the dial applies the yaw first (Rx @ Ry @ Rz). With Roll X or
Pitch Y set, a quarter of yaw is then no turn about the vertical. The review ran two cases against the Lab's reading:
a band whose length lies along the file's Z, laid down with Roll X 90, is named at Yaw Z 0, 90, 180 and -90 - the
button never clears its own warning; and a band 0.89 x 3.65 x 0.28 under Pitch Y 90 is stood on end by one click
(0.28 x 0.89 x 3.65), where the warning goes, the rule no longer names it, and Generate would rig a band on end.
`BlenderVehicleRig.QuarterYawCuresInLab` evaluates the wrapped yaw before offering the turn. The proposed pose must
clear the along-Y check for every track without newly standing one on end. Both
poses must map file axes to rig axes because the Lab has the probed bounds and Generate measures the transformed
mesh. At an oblique angle the rotated box can favor X while the mesh favors Y. With grouping enabled, two wheel
parts can also look wide enough to clear a belt in the Lab but become one cluster with no spread in Generate.
The shortcut relies on wheel spacing only with individual wheel parts and no rotor clusters or placed wheels. It
withholds the shortcut for placed tracks because their stored bounds can predate an edit. The original half-track
still gets the shortcut and the dial then holds 90. The warning otherwise points to manual Orientation and the
Caterpillar markings. Both Generate backends advise aligning the hull with X or enabling Static tracks.

`Tests/VehicleRigTreadTests.cs` covers the wrapped dial, tilted poses, a part already standing on end, a second
track stood on end by the turn, crossed tracks, the half-track's part list, and a wide belt that needs its wheels.
The diagonal-belt and grouped-wheel regressions also exercise the C# Generate stages to establish the difference
between the Lab estimate and the rig. `Tests/VehicleLabRulesTests.cs` checks the script refusal and the window's
button wiring.

**Not seen, not covered.**

- The Lab's warning and its button were not seen by me: `tools/editor_compile_check.sh` compiles the editor with
  them, and the user's picture shows the model after the turn, when neither is drawn. The game was not looked at.
- A track in more than one Caterpillar part: each part is asked as a track of its own, so a short piece that is wider
  than long (0.3 x 0.5 beside a band 3.65 long) is named along Y on a hull along X, at every quarter turn, and no turn
  clears both. None of the six saved recipes with moving tracks has such a part. Static tracks, or the piece left
  unmarked, is the way round.
- The script's call of its rule (`vehicle_rig.py`, the line before the tread's first bone): that it hands over the
  tread's own wheels and not every cluster, and that it asks every track, is held by reading. The drill's two
  fixtures have one belt each and no Secondary wheel.
- A model at another angle than a quarter turn. The rule compares the box's extents, so a track 45 degrees off the
  axes is a coin toss between refused and rigged askew; the cure it names is a quarter turn either way.
- A band on end (longest along Z) is not named: it is another fault, and the preview shows it.
- The Lab's warning is a reading before the rig, not the rig's. It reads the part list's boxes as probed (a
  placement changed since the last Probe is not in them), under a turn that is no quarter turn the box of a turned
  box is larger than the turned mesh's, and its wheels are the Wheel parts where the rig asks its clusters (the same
  under *Every part its own wheel*; under *Grouped by distance* a shard beside its anchor widens the Lab's spreads,
  and a rotor's hub is asked by the rig only). Near a tie the two can differ: the warning can show on a model
  Generate rigs, or stay away on one it refuses; with an older project script the Lab's reading alone stops the run.
  Generate's own refusal, on the meshes, decides.
- A both-tracks-in-one part along Y with only one axle's wheels marked is still cleared (the part spans its wheels),
  and a hull along X with both tracks in one part wider than long is refused when a part marked Wheel stands beyond
  the part's length (mark it Secondary wheel). Neither was met in a model.
- On a fused source whose fuse left out unseen faces, any turn of the Orientation dial - the button's too - brings
  the Lab's existing question at Generate ("The model is turned now"). The half-track's fused file has no such
  record, so it was not met here.
- The rule's fourteen rows are written out twice, in the C# test and in the Python test; nothing holds the two
  copies equal but their reader.
- Which end points along +X. On the half-track, Yaw Z 90 gives two equal tracks (7.78 and 7.80, 40 link bones each);
  Yaw Z -90 gives `Object_7` (the vehicle's left track) a loop of 8.42 and 44 link bones against 7.78 and 40 for
  `Object_3`. At 90 the log has
  `top roller at x=-1.61 lies under the belt's line between its neighbours: the path passes over it` for that track,
  at -90 it has no such line; the wheel at that place is one of the idler's two discs (two parts on one axle, each a
  wheel of its own under *Every part its own wheel*). Why the other turn keeps it in the path was not followed up; the
  tread code is the same before and after this change.
- The sail strike, a flag held below the keel and *Fix inside-out faces* still read the hull along X without a check
  (named in the oars' section above).

### One glossiness image, two factors

The material export's roughness image for a specular-glossiness texture (`editor/BlenderMaterialExport.cs`,
`RoughnessImage`; 2026-12-27, a War Thunder S-100 from Sketchfab, user: "it texture only becomes visible after baking").

**What was wrong, found in the editor's log.** Every Generate of that model in the Vehicle Lab logged
`Generate: using Blender because stage 5: the GLB export (material '8079cd54-...': image 4: a specular-glossiness image
shared by materials of different glossiness (not measured)) is not modelled yet`. The model's 32 materials are all
`KHR_materials_pbrSpecularGlossiness`, and some share one specular-glossiness image at different `glossinessFactor`s:
the one shape of that conversion the port of 2026-12-11 had left to Blender by name. Two things followed. The Lab
generated in Blender, and after a Blender Generate the Lab shows Blender's preview FBX. For this model that file has
no pictures: the one in the user's project (written at that Generate, 5.8 MB) holds no image data and 128 references
to texture files that are not on disk - the source's pictures are packed inside its GLB, and the script embeds
textures in the preview only when a brightness dial is off 1 (`vehicle_rig.py`, `_embed_previews`). A C# Generate
shows the generated GLB itself, pictures included (`VehicleLabWindow`, `generatedInProcess`). And the vehicle_rig
parity drill failed on the recipe, for every branch, because a job the C# leaves to Blender fails it.

**The rule, from Blender's source, then measured.** `make_roughness_image`
(`io_scene_gltf2/blender/imp/KHR_materials_pbrSpecularGlossiness.py`, Blender 5.1) caches the baked copy on the IMAGE
(`pyimg.blender_roughness_image_name`) and returns it to every later material, whatever its factor; a factor of 0 takes
no texture, bakes nothing and caches nothing. So an image has one roughness copy, baked at the factor of the first
material that asks for one, and a later material of another factor is exported with that roughness, not its own. The
port already kept the first factor per image, in the importer's order; it now uses it where it refused. "First" is
the order the importer makes the materials - a mesh's materials when the mesh is first used (`imp/mesh.py`), the nodes
depth first from the roots, the roots by node index (`imp/vnode.py`; the scene's own list does not order them) - not
the materials' order in the file and not the order they are written in.

**Measured.**

- *The S-100 itself* (`tools/vehiclerig_drill.sh`, Blender live, on a snapshot of the recipe and the model, alone): its
  five stages equal Blender's, and the run's 228 exports (the recipe's and the drill's fixtures') equal Blender's files
  byte for byte, 11 composed images by their pixels. With the other rule planted (each material's own factor) the same
  run fails on the recipe: 51 images against Blender's 50, the first difference at image 3.
- *Five fixture pairs* (`tools/glb-reader-drill/fixtures.py`, `export_spec_gloss_texture`: one image at 0.2 then 0.4,
  at 0.4 then 0.2, at 0 then 0.4, at 0.4 then 0, and a fifth whose two meshes use each other's material) through the
  deploy drill's material round trip, Blender live: 208 materials, 199 textures and 173 images equal to what Blender writes (198 materials, 181 textures
  and 163 images before the pairs), 69 specular-glossiness materials converted (59), 54 composed images equal by their
  pixels (49) - one composed image for each of the five shared images.
- *Which material is first.* The review of the first push found that the four pairs, the unit rows and the S-100 all
  have the file's order, the importer's order and the written order as one order (the S-100's one such image is used
  by material 1 at 0.3996 and material 21 at 0.1175, made in that order), so none of them could tell a port that
  takes the lowest material index from one that takes the first made. The fifth pair can: its first node carries the
  higher material (0.2 before 0.4), Blender's composed image equals the port's by its pixels, and the unit test of the
  same arrangement holds the port's byte at 204, where the lowest index would give 153. (The first version of that
  test and fixture reordered the scene's node list instead and failed at once: the importer takes the roots by node
  index. It was the test that was wrong.)
- *Unit tests*: 5,169 passed (5,163 before: the four rows of
  `An_image_shared_at_two_glossiness_factors_has_the_roughness_the_first_material_baked`, and the two tests of which
  material is first). With the other rule planted (each material's own factor), the two rows with two factors other
  than 0 fail by name; the two rows with a 0 pass either way, as they must (only one material bakes). The plant was
  run before the two later tests were written.
- *Shared images with different samplers.* The fifth fixture pair uses two texture indices with different filters.
  Blender and C# agree on the material and texture rows, the two samplers and the shared roughness pixels. The C#
  exporter now encodes each roughness PNG once per source image in a material build. On the S-100, the median material
  build took 66 ms, down from 212 ms on the same machine (five timed runs after warm-up for each revision).
- *S-100 preview in Unity 2021.3.1f1 batch mode.* The Vehicle Lab's Generate action used C# with the saved recipe.
  After turning off Checker, all 30 textured materials in the GLB had decoded textures on the preview renderers.
- *Full review run.* Thirteen of 14 parity checks passed, including all 72 Vehicle Rig recipes and 294 byte-identical
  exports. The FBX model drill threw an `ArgumentOutOfRangeException` in `FbxModel.ExportMesh` on
  `Thronycroft  2nd Class Torpedo Boat 1882.fbx`. The same failure reproduced on the original PR head. The parity
  stamp still records the last full pass.

**What this does not show.** The full parity run (`tools/blender_parity.sh`, Blender 5.1.2) passed on its
second go: 14 of 14 steps, vehicle_rig on 72 of 72 recipes, the S-100's among them (on the first commit; on the second, with the fifth pair, 14 of 14 at the first go). The first go failed two other steps
by crashes - the GLB writer drill threw a null reference on one file of 193, the deploy drill's tamper check exited
139 - and both passed alone on the same code minutes later; what crashed them was not found. The Unity check inspected
the preview renderers in batch mode. Before Generate the previews (the Model
Reader, the Workshop, the Lab's probe) still draw such a model without its textures: they read the standard
base-colour texture only, and a specular-glossiness material keeps its picture in the extension's `diffuseTexture`.
A material that is not written (the vehicle route writes only those still on faces) but baked the copy of an image
it shares: the port gives the written one that copy, from the importer's source and a unit test; no drill has such a
pair. Still left to Blender by name, among others: a specular-glossiness image with an alpha channel (a palette's
tRNS included), 16-bit or under 8 bits, one that is neither a PNG nor a JPEG, one beside an occlusion texture, and
every route but the vehicle one. The game was not looked at.

### A skinned part, fused where its skeleton holds it

The Model Fuser refused every group that held a skinned part (`'Object_31' is skinned — fuse static parts only`;
2026-12-27, user, on a WW1 anti-tank gun from Sketchfab: "it seems I'm unable to fuse"). The file: an animated `.fbx`
converted by Sketchfab, 72,642,112 bytes after the Cutter's Split, one skin of 8 joints, one animation, 47 mesh parts,
every one bound to the skin; 31 of them are the children the Cutter split from one part and point into its one buffer
of 6,557 vertices. The user's five groups name all 47, so nothing could be fused.

**Which pose.** A skinned part has two places, and on this file they are not the same. Measured by hand on a copy of
the file (two scratch scripts, not in the repository: the joint matrices read from the GLB, and Blender 5.1's glTF
import of it): every joint below the root stands 25.4898 above its bind place (the seven joint matrices are the identity
to within 6e-7 and a translation of 25.48983 +- 0.000002 along Y, under 7e-6 across), so the posed model is the
unposed one lifted whole.

| | Object_33, Y | Object_47, Y |
|---|---|---|
| its stored vertices under its own node - what the Workshop draws; Blender's mesh data | -12.7776 .. -8.9431 | -25.3360 .. -9.8733 |
| through its joints - the glTF rule, by the scratch script; Blender's evaluated import; the fused shells | 12.7122 .. 16.5467 | 0.1538 .. 15.6165 |

The posed gun stands on the ground. A first cut of this change fused the parts where the Workshop draws them (each
shell's box equal to its parts' unposed boxes); the Vehicle Lab's probe places a part left unfused at its posed box
(below), 25.49 higher. The fuse writes the posed part, by the rule `HafTransforms.WorldPositions` has, at the pose
HAF's reader and the Lab's probe evaluate: the joints as the file's first animation has them at time 0, and as they
are stored where it has no channel (`HafTransforms.PoseAt(m, 0, 0)`; "The pose both sides evaluate" above). On the
gun every first key is the stored value to the seventh decimal, so the two are one pose there.

**How** (`editor/GlbDisconnectedParts.Skin.cs`). When a selected part has a skin, `FuseNodes` and `FuseGroups`
plan against a copy with skinned positions and normals stored in world space. The gather, occluders and model frame
use those buffers directly. The shells are written to the source document, and each fused node loses its skin with
its mesh. `FuseGroups` selects which geometry to use before scheduling the groups.

**Checked.** See `Tests/GlbFuseTests.Skinned.cs` and `WorkshopRulesTests`.

- the twin against HAF's own reader: read as the static file it is (`GlbReader`, `HafTransforms.WorldPositions` and
  `WorldNormals`), every vertex and normal stands within 1e-5 of where that reader's skinning puts the source - under
  a joint turned an eighth round with a bind matrix of its own, a part whose node is scaled unevenly and moved, and
  eleven shapes of joint data and pose (weights uneven, summing to 0.4, all on the second joint, none at all with the
  first joint named joint 0 and with it named joint 1, the second joint in `JOINTS_1` / `WEIGHTS_1`, no inverse bind
  matrices, ushort joints with weights as normalized bytes, an influence on a joint the skin does not have, and a
  first animation that holds the joints elsewhere at time 0, as LINEAR and as CUBICSPLINE keys); the static part
  beside them keeps its mesh; two instances of one mesh and skin share a posed buffer;
- the fuse against the fuse: two boxes (one wound inward) and a quad, skinned, give the shell - positions, normals,
  indices, every count and every report line but the skinned one - that the same parts give as static parts under
  nodes at the posed place; with the skeleton in its bind pose the whole output is, byte for byte, the output of the
  same file with the parts' `skin` taken away;
- the parts round a group: a pair of faces lying on each other is "buried on both sides" when a skinned case stored a
  hundred above them is held round them by its skeleton, and "shows on both sides" with that skeleton in its bind pose;
- a run of a static and a skinned group (the static shell as in a file without the skeleton, the unfused skinned part
  left bound with its own vertices, the bar ending at the group count, one group at a time giving the same shells);
  the Cutter's split children over one buffer (one posed buffer for both, each child's distance over its own
  vertices); a second node on the fused mesh still named; a group with a skinned part re-planned with the run's
  mirrored verdict; unreadable selected skins are refused by name;
- the review's four (below): the shell at the first clip's start, against the reader at `PoseAt(m, 0, 0)`; a skinned
  sheet under a mirrored node fused facing as stored, box on and off, with no word about mirrors; a skinned part in
  no group that cannot be posed (three kinds) leaving the fuse to go on and the report to say so once; the case
  round the pair again with a mirror in the case's own node;
- a mesh with zero scale or a 100-million-unit translation on its own node produces the same posed shell;
  an unreadable animation channel affects only skins that use the targeted transform.

**Planted**, one at a time, each undone from a copy (twelve changes to the two source files; the 407 fuse tests run
on each). Eleven fail tests by name: the fused source keeps its skin (5 tests); the first plans' shared read is kept
for the second pass (3 tests: the plans meet the skinned parts again); the weights ignored, not normalized, or only
the first influence set read (`The_posed_twin_stands_where_the_model_readers_skinning_puts_the_part`, each); the node
not undone (that test and the first); the normal not taken back through the node (that test); no pose at all, the
first cut of this change (6 tests); the plan keeping the twin's mesh numbers
(`A_node_that_shares_a_fused_skinned_mesh_is_still_named`); float noise called a distance
(`Float_noise_of_a_resting_skeleton_is_not_a_distance`); a posed buffer per part
(`Split_children_of_a_skinned_part_share_one_posed_buffer`). Two of them passed a first version of the tests: the
normal's plant, because the fixture's joint turned the normal a quarter round onto the node's X axis, where an uneven
scale cannot turn it (the joint now turns an eighth), and the second influence set, which no fixture had. The twelfth
changes nothing and fails nothing: a re-plan handed the file instead of the twin still reads the twin, because a
re-plan happens only among several groups and those read the run's shared parse (`PlanFuseCore`: `shared ?? ...`).

**The review** (2026-12-27, a second reader on the pushed PR, read-only, with eight probe tests of its own). Seven
findings, none on the gun; what was changed for them:

1. *The pose was the joints' stored transforms*, where HAF's reader, the Model Reader preview and the Lab's probe pose
   at the first clip's start. A fixture keying a joint to 20 up at time 0 got its shell 5 up. The joints are now read
   at the clip's start.
2. *A skinned part in no group refused the whole fuse* when its joint data could not be read (`JOINTS_2`, a node scaled
   to nothing, a sparse accessor), though a static group of the same file fused. Such a part is now left where its node
   places it and named in the report; a part OF a group is still refused, and its refusal names it.
3. *A skinned part under a mirrored node had its winding reversed*, against the Lab's probe
   (`VehicleProbe.Visibility.cs`: a skinned part is never `Mirrored`) and against this change's own comment: a sound
   sheet came out facing down, with a warning that blamed the file. The twin now marks a posed part and the gather and
   the ray tree wind it as stored.
4. *Every static group was planned to the end before the refusal was acted on, then planned again.* A run of several
   groups now looks before it plans. Not measured.
5. *Tests.* The row "a vertex without weight rides its first joint" could not tell the first joint from joint 0; the
   rows above were added for it and for the rules that had none.
6. *The Bake Tests' Workshop row* skipped a skinned source with "the Workshop fuses static parts only". It now fuses
   one, and skips only on a part of its group that cannot be posed (`GlbDisconnectedParts.PoseRefused`), saying which.
7. Small claims: a comment that joint data "cannot occur" in the gather (it is passed over); the rule test's gun
   numbers; a node scaled to a millionth refused as "flattened" (only a determinant of zero is, now).

Planted again after those changes, twelve more (the 421 fuse tests of that moment on each): ten fail tests by name - the clip not
asked; a cubic key giving its tangent; the gather reversing a posed part under a mirrored node; the ray tree doing
so (caught only by the row added for it); an unposable part in no group refusing the fuse; a vertex without weight
riding joint 0; a joint the skin lacks counted as joint 0; a skin without bind matrices left unposed; the unposed
note said with every shell; a group's refusal left unmarked. One was withdrawn with its code: a posed part under a
mirrored node counting as "a plain part of the file" passed every test, and on reflection was wrong - whether the
MODEL hangs under a mirror is asked of every part's node, a posed one's included. One changes no result and fails
nothing: not looking before planning costs time only.

On the gun (a copy of the user's file and of their `.fuse.txt`, through `FuseGroups` in the test host as the window
calls it, weld 0, *Check mirrored parts* on; by hand, the harness is not in the repository): the five groups fuse in
about a second, each shell reports `up to 25.4898 from where the Workshop's preview draws them`, shell G's box is
(-1.163, 12.7122, -24.7147) .. (1.1777, 16.5467, -11.0095) and shell M's (-1.6322, 4.1391, -11.3359) .. (2.2566,
15.34, 14.5505) - Blender's evaluated boxes of their parts to the four decimals printed - the output holds 5 mesh
nodes, none rigged, with the skin and its 8 joints still in the file, and it fuses again. Rendered in Blender from one
direction with back faces culled (Workbench, 900 x 700, by hand), the fused file and the source as Blender poses it
differ in 183 of 630,000 pixels, 4 of them by more than 16 of 255. At the clip's start group H welds to 17,557
vertices and leaves out 2 hidden twins, the counts its unposed parts give. (Posed by the joints' STORED transforms -
the pose before the review, in which the boxes, the render and the probe below were taken - the joints differ among
themselves by three millionths and H gave 17,553 and 4; the shells' boxes are the same to the four decimals printed
in both, the island counts the same.) A partly fused copy (groups G and M; 44 parts left bound) through the Vehicle Lab's Blender probe
(`vehicle_rig.py probe`) lists the shells and an unfused part in one frame: `Fused_M_Object_45` centred 9.7396 up,
`Object_47` 7.8852 - the middles of the posed boxes above.

**Not checked.** The Fuser window itself in the editor (the status line is a tested rule, `WorkshopRules.
SkinnedFuseSummary`; the window's use of it was compiled, `tools/editor_compile_check.sh`, not run). A Vehicle Lab
Generate and a bake of a shell made of skinned parts. A file whose skeleton changes the model's SHAPE (the gun's
only lifts it), or whose first clip starts away from the stored pose, beyond fixtures. And the Workshop's own
preview, sizes and cuts still read a skinned part unposed ([Review-Backlog](Review-Backlog.md), "Model Workshop —
skinned parts", with what else is left open).

### The fuse run in named stages

One fuse group was planned by one method, `PlanFuseCore` in `editor/GlbDisconnectedParts.cs`: 2,280 lines, seven
numbered stages, 26 local functions and 243 statements at its top level (2026-12-27, after a review rated the
project's maintainability 4.5 and named the method's size first). It is now a class, `GlbDisconnectedParts.FuseRun`,
in six files (`editor/GlbDisconnectedParts.FuseRun*.cs`): `Run()` calls 21 stage methods in the order the statements
always ran, the 26 local functions are methods, and shared state is listed under the stage that sets it.
`PlanFuseCore` keeps its signature and is one line. The longest stage is 154
lines (`Gather`); the longest method is `JudgeSheet`, 362 lines, a local function before and the same length now.
The main file went from 5,794 lines to 3,519. Nothing was meant to change in what a fuse writes.

**How it was moved.** By a script, not by hand (a one-off script outside the repository,
`C:/tmp/haf-build/fuse-stages-tool`): it reads the method with the compiler's own model of the test project, finds
which locals are read by more than one stage or local function, and rewrites only their declarations (`var pos = ...`
became `pos = ...`, `out int x` became `out x`). In the initial split, the rest moved as text with five exceptions: the
empty group's exit returns `false` to `Run()` where it returned the plan (and the gather's end returns `true`), and
three fields are set to `null` after
their last reader (`allIslands`, `fEdgeFaces`, `edgeSame`), so that three large tables the method could let go of
early are not held to the end of the run.

**Review follow-up.** The flattened native weld positions are local to the weld. The run releases the gathered
primitive data after centroid replay, ghost weights after the body frame is measured, twin search data as the census
and direction passes finish, and authored normals after the final normal signs are determined. The review also ran the
Model Workshop group-tick drill in Unity batch mode. It wrote and reopened fused and split GLBs. On the Barbaros,
Electric Submarine and Heavy Xebec, with both corner-normal correction and z-fighting correction enabled, the reviewed
build matched `master` (`42d31550`) byte for byte and in every report line apart from timings. This held in all twelve
pairs across native and managed kernels at weld 0 and 0.5 per mille. The reviewed branch passed all 14 live Blender
parity checks on Blender 5.1.2, including all 72 Vehicle Rig recipes.

**What was checked.**

- *Line for line* (one-off, `C:/tmp/haf-fuse-stages/linecheck.py`): of the method's 2,269 non-empty lines, 2,186
  stand unchanged in the new files. The other 83 are the signature, the empty group's exit, and 81 lines that
  declare a local that is now a field, each read against its rewritten line. The main file is identical before and
  after the method.
- *Unit tests*: 5,156 passed, 0 failed, the count unchanged (5,169 once the branch stood on the master of the same
  day and the fix named below, which had gained thirteen between them). One run of some twenty reported 1 failed; its output
  had been cut to the last line, so the test's name was not kept, and seventeen runs after it (fourteen of them with
  full logs) passed. It is unexplained.
- *Unity's compiler* (`tools/editor_compile_check.sh`): passes, 206 sources (200 before).
- *Every fused model* (one-off, `C:/tmp/haf-fuse-stages/corpus_resume.sh`): the 58 models under `D:\3DModels` that
  have a fuse sidecar, from a snapshot, fused by master's build (`d7bc5375`) and by this one, four ways: the Fuser's
  defaults (*Check mirrored parts* on, weld 0); *Check mirrored parts* off with *Fix corners lit from behind* on; a
  weld of 0.5 per mille; and *Fix z-fighting* on. 228 pairs: the written bytes are the same in every one, and so is
  every report line apart from the times. The z-fighting set left out the four models whose default fuse takes more
  than 8 seconds (that pass takes some 25 times the fuse).
- *The fuse drills on the branch*: `tools/workshop_golden_drill.sh` judged 69 Workshop rows: 64 match their
  goldens, 4 have no golden yet, and 1 fails by its input (the drill's words: the KMS Schnellboot's source file changed
  since its golden of 2026-12-07, "stale by input, not by code"). `tools/check-goldens.sh` passes (141 goldens).
  `tools/workshop_compact_drill.sh` compiled and ran the new files on Unity's Mono and ended SKIP: its Blender
  record is stale for today's inputs, so it compared nothing.
- *Parity, Blender live* (`tools/blender_parity.sh`, on the first commit as it first stood): 13 of 14 steps passed, the
  Workshop compaction drill among them (the parity drill that compiles the fuse). The vehicle_rig drill failed on one
  recipe saved that night, `s-100_war_thunder_split_fused`: Blender's own script stops at "part 'screw01' not found",
  a part the recipe names and its model does not have. A second run on both
  commits, after that recipe was saved again with its own model's parts: the same 13 steps passed, and vehicle_rig
  failed on the same model at its last stage, where the C# GLB export refuses the model's materials as "not modelled
  yet" (a specular-glossiness image shared by materials of different glossiness). The branch changes no code that
  drill compiles: that refusal stood in the way of every branch, and was fixed on its own first ("One glossiness image,
  two factors", above). This branch was then moved on top of that fix, and the third run passed: 14 of 14 steps,
  vehicle_rig on 72 of 72 recipes, Blender 5.1.2.

**Time.** On the .NET Framework (64-bit), which the unit tests and the corpus run on, the sets without a weld took
the same time on both builds (totals over the 58 models: 259 s and 247 s; 248 s and 240 s; with z-fighting 5,248 s
and 5,240 s). With the weld the branch took 2,105 s against 3,461 s: between 0.54 and 0.71 of master's time on each
of the 14 slowest models. Master ran first in every pair there, so two models were timed again with the branch first, two
rounds each: 13.3 s and 13.2 s against 18.5 s and 18.5 s, 38.5 s and 39.3 s against 71.7 s and 70.1 s, the output
the same. The stage times put all of it in one stage, the lap-strip check (`FindStitchedParts`: 40.7 s against 73.0 s,
summed over the groups); no other stage moved. Why that runtime compiles the loop better as a method of its own was
not probed. On Unity's standalone Mono (32-bit; one-off, `C:/tmp/haf-fuse-stages/mono`) there is no such gain and no
loss: five models without a weld and two with it, the builds alternating, two rounds, 14 pairs with the same output;
the branch took between 0.93 and 1.02 of master's time (the torpedo boat destroyer with the weld: 117.0 s and
117.8 s against 119.2 s and 119.1 s).

**Limits.** The timing runs used the standalone runtimes. The standalone Mono ran out of memory on the first model
tried (25 MB fused), so the Mono times are
from models of 2 to 15 MB. The z-fighting set did not run on the four largest fuses, and no pair was run with a weld
and one of the two boxes together in the 58-model comparison. The order of the stages
is held by `Run()` alone: a stage reads fields that earlier stages set, and nothing checks that a reordered run
still has them.

**Stage guards.** `Tests/FuseRunStagesTests.cs` reads the fuser's source with Roslyn and checks:

- The private, sealed partial class has six files with one part each and no preprocessor directives in those files.
  The editor source tree is scanned with and without `UNITY_EDITOR` to find parts under other filenames.
- `PlanFuse` forwards the arguments unchanged, disposes its native resources in `finally`, and is the sole caller of
  `PlanFuseCore`. The core constructs and runs the plan, and the constructor only assigns its ten parameters to
  their corresponding fields.
- `Run()` starts the 21 stages in order, with an empty gather as the only early return. Each stage has its current
  signature, and the other methods cannot call it or pass it as a callback.
- Every stage and helper has a path from `Run()` through calls or method references. Roslyn resolves the references
  to methods on `FuseRun`, including the `JudgeSheet` callback. A same-name native kernel, a `nameof` expression or
  a cycle of uncalled helpers does not establish a path.
- Local declarations and parameter names in the methods cannot shadow a `FuseRun` field.

These checks pin the wiring and stage order. The functional tests and model comparisons above exercise the behavior
of the stages together.

### The whole gun rolls back when it fires

The roll-back (`rollback=<permille>|<frames>`, recipe keys `rollBack` and `rollFrames`, the Lab's *Roll back (fraction of
tube)* and *Roll-back frames*; 2026-12-28, a WW1 anti-tank gun whose source animation rolls the whole gun back when it
fires: "the unit need to move in game backwards and forward again like a real gun"), in `editor/Tools~/vehicle_rig.py`
and its C# port together (`BlenderVehicleRig.cs`: `RollBackOf`; `BlenderVehicleRig.Stage3.cs`: the `RootRoll` arm and
the `RootRollBody` bone; `BlenderVehicleRig.Stage4.cs`: `RollTravel`, `KeyRollBack`). Without the argument nothing
changes: no bone and no key is made.

**What the source animation does** (220 frames at 24 a second; measured per joint from the file, one-off scripts). The
barrel recoils over frames 42 to 66: the tube 4.0 units into its jacket, the jacket 3.2 on the carriage, 7.05 at the
tip. From frame 73 to 133 the whole gun rolls back 20.25 units - the model is 52.4 long - and the wheels turn 179
degrees. It does not come back: it ends 17.2 behind its start. The Lab had the barrel's motion only.

**What was built, and on what it rests.** [Animation-Pitfalls](Animation-Pitfalls.md) holds two readings. The
2026-08-22 one: a bone's own translation does not show in the game, and a position derived from an ancestor's rotation
does, which is why the barrel's recoil is an arc under a far-pivot arm. An older bullet of Law 5: such an arc "renders
as a small in-place pitch". The roll-back follows the first: the same construction above the whole rig. The decompiled
engine's CPU path agrees with it (plain forward kinematics: `TRS.Mul` down the parents); the GPU pass is not in the
decompiled code. **Nothing here was seen in game.** If the older bullet holds for a whole rig, the gun tilts 2 degrees
in place.

The arm's pivot sits distance / tan(2 deg) below the middle of the wheels' centres (below the gun's trunnion without
wheels). The `Recoil` clip turns it by distance / radius times a travel curve: back over 3/10 of the frames, held to
4/10, forward over the rest, and one more frame at rest. Each wheel on the ground turns by (distance / its radius) x
((axle x up) . back) times the same curve: rolling contact, independent of the Spin dial.

**What the game's clip importer does with it** (decompiled, not run):

- It samples a clip of n frames at frames 0 to n - 1 and never its last key. A roll that ended on the clip's last frame
  would stop one frame short of home, a tenth of the travel at 8 frames. The combined clip ends one frame after
  whichever motion finishes last, so the final sample holds both at rest.
- It stores each bone as rest^-1 x pose, a rotation-only bone as an axis plus sqrt(1 - w) in 16 bits, from a float32 w.
  Float32 cannot hold 1 - w below 2^-24, so the first step away from rest is 1.98% of the arm's 2 degrees: 0.4 units
  on the gun's 20-unit roll. Further out the steps shrink (809 codes over the whole swing).
- A bone at a quarter turn from its parent has rest^-1 x rest = 0.99999994 in float32, which is that first step and not
  zero: the whole model would stand 0.4 units off at rest. The arm therefore keeps its parent's rest orientation (its
  tail along +Y, as Root's and the body bone's).

**Unit tests** (`Tests/VehicleRigStage4Tests.cs`, `Tests/VehicleRigArgsTests.cs`, `Tests/VehicleLabRulesTests.cs`;
47 cases, with 5,294 tests passing in the full suite):

- `Roll_back_carries_the_whole_rig_back_by_the_asked_distance_and_home_again` covers both duration orders, a lead-in,
  and barrel recoil ending exactly one frame later than the rollback. The chain is Root, RootRoll, RootRollBody, and the wheels and the
  gun hang from the body. The arm bone's own head is the pivot, and Root, the arm and the body share one rest
  orientation. The expectations come from the rig's definition: a 4-unit tube at 0.8 is 3.2 units; the radius is
  3.2 / tan(2 deg) = 91.636; the pivot stands at 0.4 - 91.636. A point is carried about the arm bone's head through
  the keyed quaternion on every frame: never further back than 3.2, at 3.2 (to 0.01) while the carriage stands, 0.056
  lower there (R (1 - cos)), home on the roll's last frame and on the rest frame after it, still under way on the
  frame before, and the hull tilted 2.00 degrees, muzzle up. The wheels: 3.2 on a radius of 0.4 is 8 rad, and on every
  frame the rim point that stood on the ground at rest lies travel - r sin(travel / r) behind its start (the cycloid of
  a wheel that rolls; turned the other way it would be travel + r sin).
- `Roll_back_turns_the_wheels_by_rolling_contact_whatever_the_Spin_dial_says` (Spin at -360, +360 and 0): the same
  +10 rad every time.
- `Roll_back_goes_the_way_the_tube_points_away_from_when_the_model_is_turned` (the model turned 30 and -115 degrees):
  the way back is the measured tube's own, off both axes, and the carried anchor stands the distance along it.
- `Roll_back_of_a_gun_set_across_its_carriage_slides_and_a_wheel_too_fast_for_its_frames_is_named`: the tube along
  the axle gives the wheels a turn of 0; three tube lengths in eight frames is 1,289 degrees in the first frame, and
  the warning names both wheels.
- `Roll_back_adds_curves_and_leaves_every_pose_as_it_was`: the same rig with and without the roll holds the same
  location, rotation, scale, Euler and rotation mode on every pose bone, the same Spin keys bit for bit and the same
  current frame. (The port writes no pose in `KeyRollBack`, so this fails only when someone adds one; the script's
  put-back lines are held by the parity drill.)
- `Roll_back_alone_is_the_Recoil_clip_and_holds_the_deployed_stance` (two cases): no barrel recoil, no wheel; the pivot
  below the trunnion, the trails and the raised gun held on two keys to the clip's end, 6.00 units back.
- `Roll_back_without_a_tube_along_the_ground_preserves_the_original_rig` checks the warning and the unchanged hierarchy
  for a missing or upright tube.
- `Roll_back_argument_is_two_whole_numbers_or_not_this_argument` (14 cases).
- `The_rollback_tag_carries_whole_permille_and_frames_only_when_the_dial_is_up` (10), `A_recipe_names_the_roll_back_or_means_none`
  (6), `The_window_carries_the_roll_back_through_save_load_reset_and_the_argument_line`,
  `A_blender_script_from_before_the_roll_back_is_refused_by_name`. The two window tests read the window's source text:
  they hold the wiring, not the behaviour, which the Unity drill below holds.

**Planted defects** (first version, the suite green at 1,004; a one-off script, its output not kept). Eleven defects
in the port, one at a time, each failed a test by name: the wheels' sign and the roll's direction reversed, the hold
dropped from the travel curve, a wheel's pose left assigned, the anchor at the origin, the tilt at 3 degrees, the
deployed hold dropped from the roll alone, five digits accepted, the permille unclamped, the tag sent on the fast
path, and the lead-in ignored. Not planted: the script itself, the fixtures, the drill's greps.

**Three reviews of the first version** found what its tests could not, and the list above is the second version's:
the wheels' direction came from the Spin dial's sign (wrong with Spin off, and for a gun that faces backwards); the
arm stood at a quarter turn from its parent; the roll ended on the clip's last frame; a round upright tube passed the
"upright" test only when its extreme vertices happened to stand above each other (the test is now under a fifth of the
tube along the ground, 78 degrees); a Cradle-only gun rolls back although the Lab said it would not; the anchor's mean
was a plain sum in C# where Python's `sum()` is compensated; the unit tests took the pivot from the stage's state and
not from the bone, and every unit rig lay along an axis.

**Parity against Blender** (`tools/vehiclerig_drill.sh`, section *THE ROLL-BACK IS COMPARED, NOT LEFT*). Twenty-one
fixtures (`fx_roll_*` in `tools/vehiclerig-drill/vehiclerig_fixtures.py`): beside the barrel's recoil and alone,
longer and shorter than it, with a lead-in, beside the wave rock (which is keyed on the body bone, here RootRollBody;
RootHull stays unkeyed above the arm), turned 27 degrees, with a Deploy clip held through it, on wheels Spin turns
either way and with Spin off, from a cradle alone, on a turret beside a rotor, with a tube raised 70 degrees, across
the carriage, too fast for its frames, with wheels off the ground, with no tube, a zero-span one, an upright box and a
round mortar leaning 2 degrees, at 400 frames and three tube lengths, and on a tracked vehicle with static tracks, the
conveyor's carriers and its link bones (also beside the wave rock). Each must come out byte-identical through the
export, the C# must have taken each of thirteen branches itself and Blender's side must have printed each of seven
lines. All 21 roll-back fixtures matched Blender through the five stages and produced byte-identical GLBs in the
follow-up review. The parity stamp records the full run across the saved recipes.

**Through the Lab's window, in Unity** (`tools/vehiclerig-drill/UnityVehicleGenerateTests.cs`, `RollBack`, run with
`HAF_GENERATE_TEST_METHOD=RunChecks bash tools/vehiclerig_unity_generate_drill.sh`): a recipe with the dials generates
the arm and the travel beside the barrel's recoil (the log's distance, frame split and wheel turn read off the
fixture), one without the keys makes none, and without a barrel recoil the Recoil clip is the roll's alone; the dials
load, save, survive a reload and are cleared by a recipe without them and by New model; Verify says what Generate
will do. Ten rows, all passed; the first run failed one of them on the drill's own expectation (the window writes `0,8`
on a machine with a decimal comma, as its other lines do).
The preview check also sampled all 32 frames of `fx_roll_short`'s combined `Recoil` clip in Unity. The skinned
vertices matched Blender's GLB throughout, including the final rest hold after the barrel returns.

**The gun itself** (one-off measurements on the generated file). Tube 13.7 (the thin front tube marked Gun, the jacket
Cradle), Recoil 0.29 over 38 frames, Roll back 1.47 over 130. Generate: a 20.18-unit roll on a radius of 577.9, the
wheels 171.7 degrees. Read back from the exported file: the wheels' middle 20.18 back and the body bone 19.94 back at
frames 39 to 52, 0.35 lower, 0.00 on frame 130; a point of the wheel that stands on the ground at rest is back on it
at the end; while it rolls, the wheel's lowest point moves at 1.0% to 3.8% of the axle's speed (median 2.3% over the
113 frames in which the axle moves): a wheel that rolls instead of sliding. The trail's end, 27.6 behind the axle,
dips about 1.3 units at the far end (derived: 27.6 tan(2 deg) + 0.35). Rendered beside a fixed post at frames 0, 6, 39 and 90 for
the first version (the pictures were not kept).

**The bake's rig step** (`rig_anim.py` run by hand as the Model Factory calls it for this kind of model: Convert raw rig
on, Idle `Spin[0..0]`, Movement `Spin`, Attack `Recoil`). Eight bones in, eight out; the attack clip is frames 0 to
131. In the attack file Unity imports, the middle of the model's box stands 0.202 back at the export's 0.01 scale
(20.2 units) while the carriage stands at the far end, and 0.000 on the last two frames - with Keep bone translations
on and with it off. The step reports `RootRollBody` as translation-animated: the body bone's place under an arm 578 units away
differs by up to 0.0005 units from frame to frame in float32, which crosses the step's 0.0001 test. With Keep bone
translations those keys are kept; the game's importer drops a translation under 0.01.
The same conversion on `fx_roll_short` kept the 31-frame attack range with either translation setting. In the
reimported attack FBX the carriage moved 0.019898 units at export scale and returned by frame 30. The barrel also
reached its rest orientation before the final key.

**Not tested.** The Unity bake of the skeleton and clips and the game: whether the gun travels or
only tilts, how the first steps near rest read, how the roll reads at playing distance, and whether 20 units is too far
for a gun 52 long on its tile. The C# rig route of the bake was not run on this file; its own drill holds it to
`rig_anim.py`. No saved recipe carries the keys yet, so the Bake Tests' Lab rows do not run a roll-back.

### The static bake in named stages

The static bake was one method, `BuildInner` in `editor/UniversalBaker.cs`: 913 lines, 224 statements at its top
level and 26 ways out (2026-12-28; the review of 2026-12-26 named it second among the long methods, and it is the one
that changes most: 42 commits touched it in the 30 days before, and it grew from 635 lines to 904 in ten of them). It
is now a class, `UniversalBaker.StaticBake`, in a file of its own (`editor/UniversalBaker.StaticBake.cs`): `Run()`
starts 25 stage methods in the order the statements always ran, and the 66 locals that more than one stage reads are
fields, each listed under the stage that sets it. `BuildInner` keeps its signature and is five statements. The longest
stage is `ExtractSource`, 150 lines (one `if` of the old method, moved whole); the next are `CombineMeshes` (117) and
`PackAtlas` (91). `UniversalBaker.cs` went from 5,141 lines to 4,237. Nothing was meant to change in what a bake
writes. The animated bake (`BuildAnimatedInner`, 852 lines) was not touched by it; it was split on 2026-12-30 ("The
animated bake in named stages", below).

**How it was moved.** By the script that split the fuse run ("The fuse run in named stages", above), adapted (a
one-off script outside the repository, `C:/tmp/haf-build/bake-stages-tool`): it reads the method with the compiler's
own model of the editor sources, finds which locals are read by more than one stage, and rewrites only their
declarations (`string name = ...` became `name = ...`). What is new, written by hand:

- A stage returns `BakeResult?`: `null` to go on, or the result that ends the bake. So each of the 25
  `return Fail(...)` lines stands in a stage word for word, and `Run()` is one chain of `??` that stops at the first
  stage that returns a result. 24 stages end with a new `return null;`; the last one, `Finish`, returns the result.
- The prepared copy of the source was a `using var` of the one method, released when the method ended. It is a field
  now, and `Run()` releases it in a `finally`: at every exit, as before.
- `BuildInner` creates the run, starts it and hands on `extraction` (which extraction a bake that succeeded read).
- The timing helper `Lap` was a local function and is a method. Its lines in the Console name the same spans as
  before: a lap can end in a later stage than its name suggests, which is how the one method counted them (`Run()`
  marks the stage that writes each).
- One comment line above each stage that had none, and the class's head.

**What was checked.**

- *Line for line* (one-off, `C:/tmp/haf-build/bake-stages-tool/split/linecheck.py` and `diffclass.py`): of the
  method's 890 non-empty lines, 826 stand unchanged in the new file: all in the same order but the ten of `Lap`
  and its note, which moved up beside `Run()`. 63 declare a local that is now a field, each compared with its old line by rule: nothing but the type
  is gone. 1 was a declaration without a value (`bool useMarked;`) and is gone. `UniversalBaker.cs` is identical
  before the method but for the word `partial` on the class line, and identical after it.
- *Unity's compiler* (`tools/editor_compile_check.sh`): passes, 208 sources. It gives 6 warnings before and 6 after.
- *Unit tests*: the source checks read the static bake, the main baker, or both through `Tests/BakerSource.cs`.
  The order checks for flags, texture pages, and packed meshes look in the relevant bake path. The material-mode
  check reads every static stage and the `BuildInner` entry point.
- *Stage tests*: `Tests/StaticBakeStagesTests.cs` parses the C# source. It checks that `BuildInner` starts the
  bake and forwards its result and extraction, that `Run()` short-circuits in the original stage order and
  disposes the prepared source, that each stage is accounted for, and that method-local declarations cannot
  shadow fields. For example, a stage that declares a local `tintMask` writes to that local and can leave the
  field empty when a later stage needs it. Planted changes confirmed that the checks reject a tuple declaration
  shadowing `tintMask`, a pair of stages swapped in both the call chain and the file, an empty cleanup block,
  an uncalled extra stage, and an entry point that skips the bake.
- *Real bakes, old code against new* (one-off, `C:/tmp/haf-bake-stages`: `BakeCompare.cs`, `compare.py`,
  `compare_files.py`). Unity 2021.3.1f1 in batch mode, in two throw-away projects that hold a copy of the game SDK's
  assemblies and this package by a `file:` path, one on master's `editor/` (`63680b3b`) and one on the same folder
  with the two changed files. 29 cases from a snapshot of the registry (`pack.json`) and of each model file, baked
  through `UniversalBaker.Build` as the Factory configures it: 13 entries as they are saved and 9 with an option
  changed, which between them have the reduce step, Recalculate and Faceted normals, a convert grid, double-sided,
  the winding fix, height-based UVs, the solid-atlas box, the preview's alpha cut, surface detail (on a model that
  has no maps for it), multi-mesh, Pack mesh, the owner's colour on flags, a nation's flag, full-size pictures, a
  model over the quad ceiling baked as one mesh, a second bake that reuses the extraction and a bake with the Model
  file field empty; three direct sources (one `.obj`, and two `.fbx` that the native reader took); and four that
  must be refused. For each case the record holds the result, every Console
  line, every baked mesh (positions, normals, tangents, texture coordinates, triangles, bone weights and bind poses,
  as the floats' bits), every texture (its compressed bytes), the materials, the prefab's nodes and renderers, and
  the extracted files. **All 29 records are the same on both sides** once the times and the GUIDs in the Console
  lines are masked (472 and 50 lines). Three kinds of file differ in bytes between any two bakes and were compared
  with exactly that taken out: the `.obj`'s first comment names a temp file (23 files, the same after it), the
  prefab's objects are written in the order of ids Unity invents (24, the same as a set), and the skeleton asset
  holds GUIDs as numbers (23, the same with those masked; this is the SDK's real skeleton bake).
- *The Bake Tests' feature rows* (`BakeFeatureTest.RunTier1Section`, in the same two projects): 37 passed, 0 failed
  on both sides, the rows the same word for word.
- *Would the comparison have seen a difference?* Planted once, in a third project: the new code with `FixWinding` taken out of `Run()`, on three of the cases. The one without the winding fix is the same as master's; the two with it (the saved Hovercraft entry and the variant with the box) differ, each in the Console line the stage writes and in the mesh (normals and tangents; on the Hovercraft, whose back faces are added after it, the positions too).
- *Parity stamp* (`tools/check-parity-stamp.sh`): current with the change in place. The Blender drills do not
  compile the bake core, so no Blender run was needed.

**Time.** Not measured cleanly. The six longest cases were baked again in the two projects, the sides alternating, two rounds, each case clocked by the harness in whole seconds: 180 s and 128 s on master's code, 152 s and 102 s on this one, summed (full-size pictures, the slowest: 67 s and 40 s against 51 s and 35 s). Other sessions ran Blender and push checks on the machine during three of the four runs, so the rounds differ more than the sides do. It shows no sign that the split costs time; it does not show that it saves any.

**Limits.** Of the 25 refusals, two ran in the comparison (a resource name with a space, an unsupported file type);
the other two refused cases are turned away by `Build` before the stages start. The other 23 stand as they were
written and were not made to happen. Not baked: a `.blend` source, an `.fbx` the native reader leaves to Unity's
importer, Strip parts, a nation flag whose cut is refused, a bake refused for too many draw pieces. Nothing was run in the editor on screen or in the game, and the district, prop
and projectile windows were not opened: they reach the same `Build`, with configurations of their own that the 29
cases do not include. The stage tests pin the execution order and check for declarations that shadow fields.
The Unity comparisons exercise how the stages set and use those fields.

### How far the slow tiers are behind

Two tiers of checks are too slow for a push and run only when somebody starts them: the Bake Tests window's
**Everything** set (the whole catalog baked, every recipe generated, the Workshop and Lab goldens; four to five hours
in the editor) and the Unity mode of the gate (`HAF_GATE=unity bash tools/check.sh`, about half an hour). The reviews
of 2026-12-20, 12-26 and 12-28 each found the Bake Tests several pull requests behind master (the one of 12-10 found
them run the day before; the Unity mode exists since 12-21 and was behind in the last two), and each time the number
was dug out of file dates and golden headers, because a run left nothing behind: the Bake Tests report is overwritten
by the next run and named no commit. Since 2026-12-28 a run leaves a record, and every push reads it.

**The record.** A finished run appends one line to `Logs/haf_slow_tier_runs.txt` in the Unity project
(`HAF_UNITY_PROJECT`, default `C:/Repo/ENCReload`); the file is only ever appended to. The Bake Tests window writes
its line at the end of every run, complete or not (`BakeTestRunnerWindow.FinishRun`; the line is composed by
`editor/BakeTestRunRecord.cs`), and the gate's Unity mode writes one at its verdict, PASS or FAIL
(`slow_tiers_say` in `tools/check.sh`, through `tools/slow_tiers.py --record`). A line says the tier, the time (UTC),
the verdict and the counts, whether the ticked rows were exactly the Everything set, whether the run was stopped,
whether Blender was found (without it the window skips 11 of the 19 rows of the Everything set), the Kernels mode, and
the commit. The line the window writes for a whole run under the mode Both, with 19 of its 21 rows ticked and 30
passes, is `Tests/slow_tier_run_line.txt`. For the Bake Tests the commit is read three times - when Unity loaded the editor package, when the run
started and when it ended - because the editor's checkout is shared and has moved under a running suite before; the
report's new `Code:` line names the commit when the three agree and says `NO SINGLE COMMIT` with the three readings
when they do not. The header of `tools/slow_tiers.py` has every key. A line is read only whole - every key of its
tier, each once, no empty value, counts not below zero, a commit id of 40 hex digits or `-` - so a line cut short by a
crash is counted as "not understood" and is never a run; both writers start on a new line when the file's last one
has no line end.

**The report.** `python tools/slow_tiers.py` prints each tier's last complete run, its verdict, and its distance from
master. A Bake Tests run must be the Everything set, not stopped, finish every planned pass with Blender there, and
have at least one passing or failing check. A Unity gate run must finish every drill with zero skips, even when
`HAF_ALLOW_SKIP=1` accepts its verdict. Every other run is counted, and the newest is named with its reason. Distance
is the number of commits on `origin/master`'s own line - one per merged pull request - that the run's commit does not
reach and whose change against their first parent touches `editor/`, `Patches/`, `shaders/`, `native/`, `baker/`,
`Haf.Schema/`, `Plugin.cs` or `Prober.cs`, with the pull requests named. A merge that changes only documents, tests or
tools does not count. The editor's checkout usually holds a local merge of master with an open branch, and two rules
follow from that. A pull request whose branch tip the run already reached is not counted when it merges - the run held
that branch whole - and is named as "not counted". And when the run held commits of its own that master does not
have, the line says how many: "up to date" is then not "master's code". When the last run failed, the last clean one
is shown under it with its own distance. Missing commit readings, commits this clone lacks, and shallow history give a
distance of "NOT KNOWN", never a number; under a run this clone lacks, the newest run it can place is shown. When all
readings are available and differ, the report uses the furthest-behind commit. A Bake Tests run under one Kernels mode
counts and its line names the mode. The push and "all" modes print the same report before CHECK and write its summary
to `PROGRESS.md` (the parity mode has its own stamp). The report has a 30-second timeout and the gate's verdict is
independent of its exit status - a push is not the moment to start a five-hour run, only to see that one is owed.

**What it cannot see.** The Unity gate reads worktree status at the start and end and marks a dirty reading with
`dirty=1`. The Bake Tests window cannot see uncommitted edits. A stale `origin/master` (nothing is fetched).
Whether a FAIL was a stale golden or a defect:
the report file says, and it is still overwritten by the next run. Runs made before the record began: the Bake Tests
run of 2026-12-28 13:15 (836 passed, 6 failed, 126 skipped, on `64089579`) left no line, so both tiers read NOT ON
RECORD until their next run. A change to a tier's own harness outside those folders - a new Unity drill under
`tools/`, the gate's step list - leaves the run before it reading up to date (3 of the 120 merges before 2026-12-28
were such). Whose run a line is: every checkout's Unity-mode gate writes the one record of the project, and the line
names a commit, not a branch. And the record lives in one Unity project on one machine: a clone that runs its gates
elsewhere reads "does not exist".

**The first push of this counted one short (found by the review of PR #420, 2026-12-28).** "Behind" was
`git log --first-parent <run>..origin/master -- <the folders>`. With a path, git simplifies history, and for a run on
a local merge it drops the first merge after the master commit that merge holds. On the real history: the Bake Tests
run of 13:15 sat on `64089579`, a local merge holding master at #416; #417 and #418 merged after it and both change
the editor, and the report said "1 behind (#418)". With exactly one pull request merged it said UP TO DATE. The tests
did not show it because in their history the dropped merge was the documents-only one. The count now lists master's
own line without a path and reads each commit's change against its first parent; the test history has a local merge
whose next master merge changes code (`test_a_local_merge_whose_next_master_merge_changes_code_counts_that_merge`),
one with master as its second parent, as the real checkout has it, and with the old command put back that test fails.
On the real history the same record line now reads "2 behind (#418, #417)".

**How it is held.** `Tests/BakeTestRunRecordTests.cs` (34 cases): the line against `Tests/slow_tier_run_line.txt`,
the verdict word, the Everything set against every other choice of rows (a row missing, a quick twin in place of the
thorough one, both twins), the three commit readings in their order, a 24-hour clock, Blender, a comma-decimal
culture, the `Code:` line and which reading is which, the append, the new line after a cut-off one, the file's name.
`Tests/test_slow_tiers.py` (62 tests) builds a small repository - four merged pull requests, one of them documents
only, a commit made on master itself, six local merges (master as the first parent and as the second, one whose next
master merge changes code, one that holds a branch before it merges, one whose branch grew before it merged, one
that holds documents only) and a line of fourteen changes - and expects each count from that history: behind by two, by one, up to date, a moved
checkout, no commit, a missing reading, a shallow clone, another clone's run, partial, stopped, Blender-less and
skipped runs with their reasons, the last clean run, more than a dozen behind, lines cut at six places, a key twice, a
byte order mark, a future date, the gate's own line appended, marked dirty and started on a new line, a hook's git
variables ignored. The reader is given the same `Tests/slow_tier_run_line.txt` the editor's test composes, and must
refuse it with any one of ten keys taken out: a change of the format has to change that file, and then the other
side's test fails. (Two constants, one in each test, did not do that: the review renamed a key in the editor together
with its constant, and the reader's tests stayed green.) `Tests/test_parallel_gate.py` holds the gate's side with a
stub tool: a push prints the report before its one CHECK line and notes the summary, the Unity mode records the
verdict the gate is about to give with its step counts (a SKIP makes it FAIL unless the partial gate was asked for; a
timed-out step or a step with missing completion status leaves the run incomplete), the recorded time is the Unity
run's own, the tool's error stream is shown, the parity mode does neither, and a missing, failing or hanging tool
changes no verdict; the two lines of the real gate that lie after the helpers those tests run - the Unity run started
once the lock is held, the push step that runs `test_slow_tiers.py` - are held by their text. That the WINDOW writes
the line is checked in a real Unity run by `tools/bake_tests_kernel_unity_drill.sh`, which reads the record after
each of its twelve runs, in both of its launches (194 checks: one line per run; the verdict, set, rows, stop and
mode; the three counts against what the rows returned; the passes done against the plan; the time against the UTC
clock; Blender, with one run without it; it also expects `NO SINGLE COMMIT` in the report, since its project compiles
the package from a DLL and no commit can be read there - so the three readings' order in the window's call rests on
the unit test of the line and on reading `FinishRun`).

**Planted.** Three rounds, each in a copy of the tree, each defect run against the suite that should see it. The
first push: 22 one-line defects, 21 failed a named test; the one that passed (a run stopped inside its last row, with
every planned pass counted done, taken for complete) got a case. The review of PR #420 then planted 25 of its own and
22 passed every test - among them the count's defect above, a pull request number cut to its first digit, the oldest
clean run shown as the last, a 12-hour clock in the line, and a key renamed on the editor's side only. After the
fixes and the reviewer's commit `cbb3a261`, on the merged code: 88 one-line defects - the first round's and the
review's, each rewritten for the code as it is now where it still can be, and new ones for what the second round and
the reviewer's commit added. 84 failed a named test at once. Three
passed, and each was a hole in the tests, not in the code: "dirty at the start is forgotten" passed because the
merge of the two rounds had dropped the reviewer's test for it (put back, and every test name of `cbb3a261` checked
against the merged file); "runs older than the last complete one are called newer" passed because a `assertNotIn`
had gone empty when the message's wording changed (it now names the wording in use); "documents of the run's own
count as its own code" had no case (a sixth local merge was added). One more had to be rewritten after the merge.
All 88 now fail a named test. The key renamed in the editor with the shared line following fails the reader's tests.
In the window - a file no unit test compiles or reads - four defects planted together (the pass and fail counts
changed places, the local clock instead of UTC, Blender always said to be there, done and planned changed places)
fail the Unity drill with 72 failing checks, each defect in a check of its own. The plant scripts are one-offs
outside the repository.

**Not done.** No Everything run has written a line yet, and no Unity-mode gate has: the first real lines come from the
owner's next runs. The Bake Tests window does not show the distance itself (it would have to start git from the
editor); the push does. Nothing schedules a run.

### The rig stage in named stages

Stage 3 of the vehicle rig - the armature and the skinning that Generate writes - was one method, `RunStage3` in
`editor/BlenderVehicleRig.Stage3.cs`: 1,051 lines, 144 statements at its top level, 11 local functions and 26 places
where it returned (2026-12-28). Of the long methods whose output can be compared exactly it was the one that changed
most: 21 commits touched it in the 30 days before, and it had grown from 996 lines to 1,051 in the last day. It is now
a class in the same file, `BlenderVehicleRig.Stage3Run`: `Run()` starts 19 stage methods in the order the statements
always ran, the 11 local functions are methods of the same names, and the 63 locals that more than one of them reads
are fields, each listed under the stage that first sets it. `RunStage3` keeps its two signatures and makes the run. The
longest stage is `AddOarBones`, 205 lines (one `if` of the old method, moved whole); the next are `ClusterRotors` (108)
and `AddGunBones` (103). The file went from 1,526 lines to 1,722: the stages' frames, the fields, the list in
`Run()`, the comments corrected after the review and the ten lines of PR 422. It stays one file because the drills and the test project name it in their compile lists. Nothing was meant
to change in what Generate writes.

**How it was moved.** By the script that split the fuse run and the static bake, adapted (a one-off script outside the
repository, `C:/tmp/haf-rig-stages/tool`). The method was `void` and left by a bare `return;`, each time after it had
said why (`s.Fallback`: a shape left to Blender; `s.Exits` or `s.Dies`: the script's own exit or error). A stage
returns `bool` instead: the script rewrote each of the method's own 26 `return;` to `return false;` - none of them
stood in a lambda or a local function - and every stage ends with a new `return true;`. `Run()` is one chain of `&&`
that stops at the first stage that answered false. The other rewrite is the declarations of what became a field. By
hand: the class's frame, the three arguments kept as read-only fields, one comment line above each of three stages
that had none, and after the review the comments the move had left untrue (below).

**What was checked.**

- *Line for line* (one-off, `C:/tmp/haf-rig-stages/tool/linecheck.py`, on the commit of the move, `735bdd95`): of the
  method's 1,033 non-empty lines, 936 stand unchanged and in the same order in the class. 26 moved unchanged (the local
  functions, each after the stage it stood in, and one comment). 45 declare a local that is now a field and lost only
  their type (four of them declared several on one line and are as many assignments). 26 are the `return;` lines. The
  file is identical before the method and after it. The comments corrected after the review (below) came later: the
  file's tokens before and after them are the same 24,302 (one-off, `C:/tmp/haf-build/tokcmp`), counted before PR 422's
  ten lines went in.
- *Unity's compiler* (`tools/editor_compile_check.sh`): passes on the final file with master merged in, 209 sources.
- *Unit tests*: 5,363 passed, 0 failed, on the branch with master merged in; six of them are new. The stage's own tests
  (`VehicleRigStage3Tests` and the stage 4 and 5 tests that run it first) pass unchanged.
- *Against Blender* (`tools/blender_parity.sh`, Blender live): 14 of 14 steps passed on the final file (Blender
  5.1.2). In the vehicle_rig drill Blender ran 73 of 73 saved recipes and 308 fixture jobs through `vehicle_rig.py`,
  cut at its five stages (319 to the end, 5 on the fast path, 57 stopped by the script's own exit). The C# was held to
  those dumps: 370 of 381 jobs equal to Blender row for row through stage 5, and all 317 export jobs equal to
  Blender's bytes. The other 11 are left by name, as they were before the move, and the drill says where (its
  `LEFTJOB` lines): five before the C# rig runs at all (a names file that is not UTF-8: `fx_x_tag_names_utf8`,
  `fx_d_pos_names_utf8`; an FBX the reader leaves to Blender: `BARBAROS_FBX`; a skinned or animated FBX:
  `fx_d_fbx_before_import`, `SKM_Ehrhardt_E_V_Games`); one in stage 3 (the oar blade roll of an infinite angle:
  `fx_r_oars_inf`); one in stage 4 (a clip of more than 100,000 frames: `fx_e_long`); four in stage 5, after the rig
  (a JPEG whose alpha is read: `ship_u_split_fused`, `rss_centurion_split_fused`,
  `spanish_battleship_espana_split_fused`; brightness-edited image bytes: `fx_b_bright`). Five of the 11 are saved
  recipes, so 68 of the 73 recipes were compared to their end. Old and new were each held to Blender, in separate
  runs, and never to each other: master's stamp was current, so where both equal Blender on the same input they equal
  each other, but that the recipes were the same files in both runs was not checked, and no direct old-against-new run
  was made (the static bake's split had one).
- *What the compiler does not see* (`Tests/VehicleRigStage3RunTests.cs`, six tests that read the file as C# syntax):
  1. `RunStage3` alone makes the run, with its three arguments, which are read-only fields. The class's name stands in
     three places in every file under `editor/` - where the run is made, the class, its constructor - whichever way
     `UNITY_EDITOR` stands, and in no text another symbol switches off.
  2. `Run()` is exactly the 19 stages in order.
  3. Every stage is declared once, plain, takes nothing, and is named in no other method; neither is `Run` or
     `RunStage3`; and every method of the class is reached from `Run()`, a local function nothing calls not counting.
  4. A stage answers `true` only on its last line, and each stage has the number of `return false;` it had as `return;`
     in the one method (a table: those 26, and a 27th that PR 422 added since - below).
  5. No method declares a name that is a field or a method of the class.
  6. Every one of the 63 fields is first set by a stage that comes before every other stage that names it; in that
     stage the first statement that names it, itself or through a helper, is `x = ...;` at the stage's top level; it is
     listed under that stage where the fields are declared; and exactly three are set by a second stage as well
     (`body` and `bodyBone` by `AddRollBackArm`, `flagAxis` by `AddFlagBones`). This is what the compiler held while
     they were locals.
- *Planted faults*, once each on a copy of the file in a throw-away worktree, each failing a test by name - 21 of 21
  (one-off, `C:/tmp/haf-build/flow421/plant.py`). A second run: made as `new BlenderVehicleRig.Stage3Run(...)`, as
  `Stage3Run again = new(...)`, in a part of the class in a file of another name, in such a part under
  `#if UNITY_EDITOR_WIN`; `Run()` or `RunStage3` named in a stage. The stages: one taken out of `Run()`, one started
  from another stage, a `return false;` turned into `return true;`, a method nothing names, the last caller of `Walk`
  replaced by a `nameof`, or wrapped in a local function nothing calls. The fields: one declared again as a local, a
  local function `Up` inside a stage, a field made `static`, the line that makes `boneOf` moved to a later stage than
  its first reader, the line that makes `trails` taken away, `turretBone = -1;` taken away, `AddBone` called before the
  bone tables are made, a field listed under another stage, a fourth field set again. Before that, ten on the first
  version of the tests; `checkpoint = null;` in a stage does not compile.
- *Reviews.* An independent reviewer read the move before the Blender run, and another read the final diff for the
  review of the pull request (2026-12-28). Neither found a change in behaviour: no name of the 66 fields, the 19 stages
  or the 11 helpers is a member of `BlenderVehicleRig`; every variable that stayed local is used in one method only;
  all 26 returns stood in the method's own body; nothing spanned what is now a stage boundary; no field is a struct
  that a read-only field would copy. A scan of the fields (one-off, `C:/tmp/haf-build/flow421`) found none read before
  the stage that sets it. What the review of the pull request did find, and what was done:
  - These notes said "every stage's dump the same" for all 379 jobs and "every saved recipe" in the editor's change
    log. The drill's own count is the one above; both are corrected.
  - The first five tests let a second run through in four ways, and a field read too early in three: seven of the
    plants above passed them. The first test now counts the places the class is named, and the sixth test is new.
    A third reviewer read those corrections and found more ways round them; five of the 21 plants are those.
  - PR 422 (a moving tread that runs along Y is refused) merged while this was in review. Its ten lines stand in
    `AddTrackBones` where they stood in the method, and its `return;` is `return false;`: that stage's third exit, the
    27th in all. The Blender run above is on the merged file.
  - Six comments were untrue or said less than the code: the old head of the turret block stood over the helper
    `CombinedBox`; "each field listed under the stage that sets it" is true of the first assignment only; the heads
    of the name sets, the skinning, the join and the published state were older than the code under them. Corrected,
    with the two lines of the file's head comment that left the two-sided set out.

**Limits.**

- Since 2026-12-30 the six tests are rules shared with stage 4, and hold two of the things named next: that an ending has
  its reason, and what `Find` and `CombinedBox` answer (the next section).
- Not held by the tests: that a `return false;` is preceded by its reason (`if (why != null) return false;` without
  the `s.Fallback` line ends the run in silence, and `RunStage3` has no use for `Run()`'s answer), where in its stage an
  exit stands, and what the helpers answer (`Find` returning null and `CombinedBox` returning false end the run in ten
  of the 27 places; a `continue` written there instead would go on with a part missing). All were as true of the one
  method, and the fixtures that make the script exit are what holds them. How many of the 27 exits a fixture reaches
  was not counted.
- The sixth test holds the first statement that names a field, not the order of what follows it in the same stage.
  The tests read syntax: a second run made from a name built as a string, or a lambda kept and never called, is beyond
  them.
- The split is partial. `AddOarBones` is still 205 lines; a stage reads 9 to 21 fields that earlier stages set and
  `PublishState` reads 38; `children` and `order` are fields only because `Walk`, which one stage calls, became a
  method.
- Time was not measured. The drill's C# side took about as long as in an earlier run on another branch, which says
  nothing at the grain of one stage.
- Nothing was run in the editor on screen or in the game. Stage 4 (`RunStage4`, 810 lines) and the Lab's own `OnGUI`
  are as they were (both were split in the two days after: the next two sections).

### The action stage in named stages

Stage 4 of the vehicle rig - the clips that Generate writes: Spin, Furl, Deploy and Recoil - was one method, `RunStage4`
in `editor/BlenderVehicleRig.Stage4.cs`: 810 lines, 14 local functions and 26 places where it returned (2026-12-30). It
is a class in the same file now, `BlenderVehicleRig.Stage4Run`, of the same shape as stage 3's: `Run()` starts 19 stage
methods in the order the statements always ran and stops at the first that answers `false`, the 14 local functions are
methods of the same names, and the 37 locals that more than one of them reads are fields, each listed under the stage
that first sets it. The longest stage is `KeyTreads`, about 160 lines (one `if` of the old method, moved whole). The
file went from 1,253 lines to 1,428. It stays one file because the drills and the test project name it in their compile
lists. Nothing was meant to change in what Generate writes.

**What was checked.** The scripts are one-offs outside the repository, in `C:/tmp/haf-rig-stage4`; the drill and the
tests are in it.

- *Line for line* (`linecheck.py`, on the final file): of the method's 797 non-empty lines 730 stand unchanged and in
  the same order. 29 declare a local that is a field now and lost only their type, one line that declared four values
  declares two of them still, 26 are the `return;` lines (`return false;` now), 5 moved unchanged with a local function,
  and 6 are comment lines that were corrected. The code after the method is identical; before it, only the file's head
  comment changed.
- *What every name means to the compiler* (`names/`): the old method's 3,100 uses of names have the same counts in the
  stages; the 37 more in the new file are the declarations that became assignments.
- *Old against new, directly* (`ovn/`): the drill's sources were compiled twice, once with master's file (`ce3d00c8`),
  and both programs run on a snapshot of the saved recipes and on the drill's fixtures: 385 jobs, 77 saved and 308
  fixtures. **All 385 are the same.** 323 of them run stage 4 (320 of those write a file, and so do four on the fast
  path); the other 62 end before it, so they say nothing about the split. Compared were the scene after the stage as the
  drill dumps it (every key of every curve, 2,892,855 of them, as the floats' bits), the log lines, the notes, the
  reason a run ends, how often the caller's checkpoint is polled (10,254 times), and the files (2.08 GB). Two saved
  recipes never reach the stage: their FBX is left to Blender when it is read (`BARBAROS_FBX`,
  `SKM_Ehrhardt_E_V_Games`). Three faults planted in the new file are each seen: an `Activate(spin)` left out after Furl
  (41 of the 253 fixtures run differ), the checkpoint not handed over (29), a wrong wheel angle on a hull with oars (4).
- *Against Blender* (`tools/blender_parity.sh`, Blender live, on the final file): 14 of 14 steps passed (Blender 5.1.2).
  In the vehicle_rig drill Blender ran 77 of 77 saved recipes and 308 fixture jobs, and 374 of the 385 are equal to
  Blender row for row through stage 5 and its export, all 321 export jobs byte for byte. The other 11 are left by name,
  the same 11 as for stage 3 above; five are saved recipes, so 72 of the 77 were compared to their end.
- *Unity's compiler* (`tools/editor_compile_check.sh`) passes, 211 sources. *Unit tests*: 5,521 passed, 0 failed; seven
  are new.
- *What the compiler does not see* (`Tests/VehicleRigStage4RunTests.cs`). The six tests of stage 3 were rules about one
  class; they are in `Tests/VehicleRigRunRules.cs` now, and both stages' tests hand it their own tables. Three things
  are new, for both stages. A `return false;` stands after a reason in its own braces, or is listed as one that ends by
  a helper that has said it (11 in stage 3, 13 in stage 4). What a helper answers when a stage ends by it is listed. No
  stage ends by a `throw` or a `goto`. Review added checks for an exit assigning a default or unchanged reason, a
  field assigned to itself in place of its real value, and a helper whose attribute could remove its calls.
- *Planted faults* (`plant4.py`, and stage 3's own set), each on a copy, the unplanted copy green first: 44 of 44 in
  stage 4 and 21 of 21 in stage 3 fail a test by name. 12 of 12 harmless edits pass (a renamed local, a constant, a
  comment, a `#region`, a static helper and others).
- *Review.* One independent reader compared old and new token by token and found no change in behaviour. What it found:
  comments that were older than the code under them (the heads of the wheels, the rowing, the roll-back and the purge),
  a stage named `MeasureBelts` that also picks the drive wheel (`MeasureWheelDrive` now), helpers' answers and reasons
  that no test held, and harmless edits that a test refused. A second reader checked these notes, the shared rules and
  the comments before the pull request: a new exit without its reason passed the tests, `RemoveLeftovers` was run by no
  test, four more comments were untrue, and these notes let all 385 jobs count for the stage. The review of PR 431 (the
  animated bake's tests) showed one more gap, here as well: a field given an empty value twice passed as set. All
  corrected; the runs above were made again on the corrected file.

**Limits.**

- Not held by the tests: the order of the statements inside a stage, whether the right value goes into the right field,
  and a list or set that one stage makes and another fills too late. Those are for the drill, as far as its jobs go. An
  `Activate(spin)` left out after Furl passes the tests as well; the direct comparison above sees it.
- Of the stage's 26 exits the 385 jobs take one (`fx_e_long`, the clip over 100,000 frames), and unit tests four more
  (the limits on Deploy, rowing and Furl, plus a singular oar bone that requests Blender and stops before Furl and the
  source-action purge). The other 21 are covered by the tables and source review.
- `RemoveLeftovers` finds nothing to remove in any of the 385 jobs; a unit test of its own holds it since this split.
- The split is partial. `KeyTreads` is still about 160 lines, and 37 fields are shared by 19 stages.
- Time was not measured.
- Nothing was run in the author's editor on screen or in the game.

### The Vehicle Lab window in named panels

The Vehicle Lab's window was drawn by one method, `OnGUI` in `editor/VehicleLabWindow.cs`: 1,254 lines (2026-12-29),
in a file that 66 commits touched in the 30 days before (`git log --since=2026-11-29 -- editor/VehicleLabWindow.cs`
on master, merges counted). It is 40 lines now: the scroll view, the note at the top and the window's sections,
called in the order the window draws them. Each section is a private method of the same class, a "panel": 16 new
ones beside `DrawTurntablePreview`, which was a method already. `OnGUI` calls 13 of the 16; the parts section
(`DrawPartsSection`) calls the other three - its filters (`DrawPartFilters`), its keys (`HandlePartKeys`) and the
selected part's placement (`DrawPartPlacement`). The file went from 4,384 lines to 4,475. No change was meant in what
the window draws or does, and none was found.

**The version compared.** The split was made on master with PR 423 in it. Master then got PR 424's track warning and
quarter-turn button inside the old method, four non-empty lines more; they stand in `DrawSpinSection` now, and
`Tests/VehicleLabRulesTests.cs` holds the button's guard, what it sets and the GUI state it gives back. Every figure
below was taken on the merged file, against master's `656367ff`.

A window writes no file that an old and a new build could be compared on, so this split is held in another way than
the three before it: by the lines themselves, by what every name in them means to the compiler, and by pictures of
the window before and after.

**How it was moved.** By a one-off tool outside the repository (`C:/tmp/haf-lab-ongui/tool`), written on Roslyn. It
is given the lines to cut at and asks the compiler's own flow analysis about each piece: which locals it reads that
were set before it, which it sets that are read after it, whether a `return`, `break` or `continue` leaves it, whether
a local function is used across a cut, whether a name it declares is already taken. The cuts were made in three
passes, each on the result of the one before (its output was not kept). What the analysis answered is why the panels
look as they do:

- Two locals cross a cut, and both are the part list. `OnGUI` makes `list` once (`var list = ActiveParts;`) and
  hands it to four panels (`DrawPartsSection`, `DrawSpinSection`, `DrawVerticesSection`, `DrawGenerateRow`); the parts
  section hands it on to its filters, makes the filtered list `shown` from it, and hands that to its keys. The other
  ten take nothing.
- The old method had no `return` in it, so a panel answers nothing. What can end the draw half way is what could
  before: `MaxImport.ExitGuiAfterDialogs()`, called in `DrawSourceRows` and `DrawSecondModelSection`, leaves the pass
  by Unity's `ExitGUI` when a `.max` file was picked in it.
- No field was added.

Two of the pieces were bare `{ ... }` blocks in the old method; those braces are now the method's own
(`DrawVerticesSection`, `DrawPartPlacement`). By hand: the comment above `OnGUI` (13 lines), a short comment behind
ten of the calls, and 12 comment lines above five panels, each marked "written 2026-12-29": `DrawSourceRows` had no
comment; for `DrawPartFilters` and `DrawGenerateRow` the comment that stood there opens the body instead;
`DrawSpinSection` and `DrawDeploySection` keep theirs under the new lines. A comment that moved with its code was
left as it stood, also the two that the code had outgrown before the move: the head of `DrawVerticesSection` speaks
of three reduction tiers where there are more, and the head of `DrawGunSection` does not name the roll-back.

**Changing the window.** A row inside a panel needs nothing else. A new panel, or a piece cut out of one, is named
`Draw…`, declared where it is drawn, and gets a line in the table `Panels` of `Tests/VehicleLabGuiPanelsTests.cs` (a
`Draw…` method that is not in the table fails a test that says so); if `OnGUI` calls it, also a line in that file's
first test. Another name or another parameter: the same two places. A helper that several panels call is not a panel
and gets another name, as `Section` and `RolePopup` have.

**What was checked.** The line check, the name check, the pictures, the plants and the reviews are one-off runs
outside the repository; nothing in the push gate repeats them. The Unity drills are in the repository, and are run by
hand. What the push gate runs is the compile check and the unit tests, the four below among them.

- *Line for line* (one-off, `C:/tmp/haf-lab-ongui/tool/linecheck.py`, on the final file): with every panel put back
  where its call stands, the 1,237 non-empty lines of the old method's body are there, all, in order, indentation
  aside (the method has no verbatim string that indentation could change). Four of them are the braces of the two
  bare blocks, which stand as the braces of their methods. The file is identical before `OnGUI` and after the last
  panel, and between the panels stand 16 empty lines and nothing else. The 12 new comment lines are set aside.
- *What every name means* (one-off, `C:/tmp/haf-lab-ongui/bind`, on the final file): the old file and the new one
  were each compiled with the other 208 editor sources, and each identifier of the old method was looked up in the
  compiler's model beside the same identifier of the panels put back. 9,901 tokens on both sides; of them 2,817
  names, each bound to the same thing: 778 to a field, 723 to a type, 487 to a method, 179 to a property, 391 to a
  local of the same type (a panel's parameter counts as the local it was), 76 to a lambda's parameter; the other 183
  are mostly declarations. A panel that read a field where the old line read a local of the same name, or the other way
  round, would show here and nowhere in the line check. The comparer was tried on three planted changes in copies - a
  field turned into a property, a parameter of another type, two sections changed places - and reported each.
- *Unity's compiler* (`tools/editor_compile_check.sh`): passes, 209 sources.
- *Unit tests*: 5,466 passed, 0 failed; four of them are new (below).
- *Pictures of the window, before and after* (one-off, `C:/tmp/haf-lab-ongui/pic`, on the final file): a temporary
  Unity 2021.3 editor on an empty project (Direct3D 11, one pixel per point, the window 1,088 by 1,272) opened the Lab
  and drew it in 50 states: empty, then 12 of the author's saved recipes (copies: ships with and without sails,
  galleys, a canoe, a gunboat, a tank destroyer, a half-track, a field gun, a helicopter, and an armoured car with its
  own skeleton of 14 bones and 3,350 parts), each with every section open, every section closed, a part selected, and
  after eleven key presses in the part list (arrows and role keys); the model with a skeleton also on the other side of
  its fast-path box. In each state the window was scrolled page by page to its end and its own pixels read back
  (`GUIView.GrabPixels`), 137 pictures, 121 of them distinct, and its serialized fields written as text
  (`EditorJsonUtility.ToJson`), 50 texts, 38 distinct: the selected part, the status line and the scroll positions are
  not serialized and so not in them. Old against new: 187 of 187 files the same, byte for byte for the texts and pixel
  for pixel for the pictures; two runs of the old file had shown before that runs do not differ by themselves. 132 key
  presses in each run, no error logged. The run's own log - where every page scrolled to, and after the keys the
  selected part and the first eight roles - is byte for byte the same.
- *The Unity drills that open the Lab*, six, on the final file: `vehiclelab_filter_unity_drill.sh`,
  `vehiclelab_save_unity_drill.sh`, `vehiclelab_stale_probe_unity_drill.sh`, `vehiclelab_verify_place_unity_drill.sh`
  (55 checks with a graphics device, 5 without) and `vehicle_source_guard_unity_drill.sh` pass.
  `vehiclerig_unity_generate_drill.sh` ends FAIL on one saved recipe,
  `animation_world_war_1_anti_tank_gun_split_fused`: its author saved it again on 2026-12-29 with 24 spin frames, and
  its golden, of the day before, has 15 (`Spin 0..15` expected, `Spin 0..24` got; "stale by input, not by code" is the
  drill's own word for it). 70 recipes passed, two were the expected Blender fallbacks, and two captured a first golden
  in the drill's own copy and were verified against it. The same recipe gave the same FAIL on master without the split
  (`2d050e68`). The drill starts Generate by the window's method, not through `OnGUI`.
- *What the compiler does not see* (`Tests/VehicleLabGuiPanelsTests.cs`, four tests that read the file as C# syntax):
  1. `OnGUI` is exactly its statements: the scroll view, the note, the panels in order with the part list where it
     is handed over, the status line, the end of the scroll view. The note and the fast-path box draw one control each
     (calls into another class aside), the box reads and writes the source-rig
     setting, and nothing in `OnGUI`'s own lines returns, throws or calls `ExitGUI`.
  2. In the parts section nothing is drawn above its header and the filters are drawn first under it; the filtered list
     is the one spelled out in the test (the sliders, Show only, Visibility); the keys are read before the rows' scroll
     view begins, the rows' loop goes over the filtered list, the placement is drawn after the scroll view ends, and no
     `return` or `ExitGUI` stands among them. The filters' panel begins with the block that drops the keyboard focus on
     an arrow key - the focus of a slider or popup clicked earlier, never of a field being typed in - held token for
     token.
  3. Every method of the window named `Draw…` is in the test's table. Each panel in it - the 16 and
     `DrawTurntablePreview` - is declared once in a window that is not `partial`, private, `void`, with exactly its
     parameters, and its name stands in two places in the file: there and in one plain call in its caller, whichever
     way `UNITY_EDITOR` stands. No `#if` stands in or round `OnGUI` and the panels (a call under `#if !SOMETHING` reads
     as plain code both ways), and nothing calls `OnGUI`. Each caller draws its panels in the table's order, and the 16
     are declared in it: older tests compare where two lines of this file stand (`VehicleRigArgsTests`: the banner box
     before the flag block, both before the Gun section), which was the order of drawing while the window was one
     method.
  4. No panel sets the list it was handed (`list`, `shown`), and each of the two is made once.
- *Planted faults*, each on a copy of the file outside the worktree, the tests green on the unplanted file first: 50
  of 50 fail a test by name, and 17 harmless edits pass all four (one-off; `C:/tmp/haf-build/labplants/plants.py`
  names each and holds its exact edit). They came in three rounds, 26 with the first version of the tests, 11 with the
  second review and 13 with the third: sections swapped, repeated, dropped, conditional, called from elsewhere,
  switched off by `#if` or `[Conditional]`; the keys or the rows on another list; a control where none stood, also by
  the window's own helpers; a pass ended early; the focus block weakened. Run on the version of the tests before them,
  10 of the second round's 11 and 11 of the third's 13 passed all four: those were holes.
- *Reviews.* Three independent rounds read the move - before the pictures, on the first two commits, and on the first
  four (two reviewers) - and two of them put the panels back by a script of their own. None found a change in
  behaviour. What they found was in the tests (the holes above; harmless edits refused; a new panel that no test asked
  to be listed; messages that did not say what to change) and in these notes and the comments, which said more than had
  been checked: among others that one local crosses a cut (two do), that the draw never ends half way, that the focus
  block takes the keys "from a text field" (never), and that the picture runs had shown that block at work (they had
  not, see Limits). All of it is corrected here, or stands under Limits.

**Limits.**

- The pictures are of what the window *shows* in those 50 states, driven by key presses only. No mouse click was
  sent: what a button does when pressed (Probe parts, Save, Verify, Generate, Convert, Reload, Remove, the file
  dialogs) and what a dial writes when dragged were not exercised through the window. For those lines the proof is
  the line check, the name check and the compiler. The Lab's drills call the window's methods directly; one of them
  (the Verify report's place) also shows the Lab and draws it.
- The temporary project has none of the models, so no state shows a probe's or a Generate's result, and
  `DrawTurntablePreview` - the one panel that was a method before - put nothing on screen in any of the 50 states:
  that it stands where it stood rests on the line check and the first test. One screen scale, one size of window,
  the skin the batch editor came up in.
- The split is partial. `DrawVerticesSection` is 282 lines, `DrawGunSection` 139, `DrawDeploySection` 129; the flow
  analysis found no further cut in them that needs no more than the part list.
- The tests stop at a panel's door. Not held: what a panel draws inside, so not a row moved from one panel to another
  or two bodies exchanged under their names; a `return` written into a panel that calls no other panel; `GUI.enabled` or
  the indent left changed for the next one; what the rows' loop does with a part; that a panel which asks `ActiveParts`
  or `parts` itself keeps doing so; and a list changed in place - `shown.Reverse()` before the rows, or
  `list.RemoveAll(...)` in a panel, which changes the marking itself, since `list` is the window's own list.
- The block that drops the keyboard focus was not seen at work. Its lines are the old ones and the second test holds
  them, but the picture runs cannot tell it from no block: a left arrow sent with a made-up control holding the
  keyboard gave the same log on a copy of the file without the block.
- The tests read syntax: a panel started through a name built as a string, or by reflection, is beyond them. Some
  harmless edits are refused; the head of the test file lists the forms it asks for.
- A branch that edits the old `OnGUI` conflicts with this one, and git can put the conflict in the wrong panel: in a
  trial merge a change to the Spin section came up inside `DrawPartPlacement`. Such a change is placed by hand, in the
  panel that now holds its lines; the four tests do not see it missing.
- The Bake Tests and the other Unity drills were not run for this split.
- The Generate acceptance run above used a golden for an older revision of the recipe. That fixture needs
  a golden captured from the matching revision.
- Nothing was run in the author's editor on screen or in the game. `RunStage4` (810 lines) is as it was (split the day after: "The action stage
  in named stages").

### The animated bake in named stages

The animated bake - every unit with a rig - was one method, `BuildAnimatedInner` in `editor/UniversalBaker.cs`: 852
lines (2026-12-30), the longest left in the bake core. It is now a class, `UniversalBaker.AnimatedBake`, in a file of
its own (`editor/UniversalBaker.AnimatedBake.cs`): `Run()` starts 22 stage methods in the order the statements always
ran, and the 85 locals that more than one method names now are fields, each listed under the stage that sets it first.
Its local functions are five methods beside the stages. `BuildAnimatedInner` keeps its signature and is one line. The
longest stages are `SlimRig` (101 lines), `ImportRig` (89) and `ExtractMaterials` (80). `UniversalBaker.cs` went from
4,270 lines to 3,423. No change was meant in what a bake writes, and none was found.

**How it was moved.** By the script that split the static bake ("The static bake in named stages", above), adapted (a
one-off outside the repository, `C:/tmp/haf-anim-stages/tool`): it reads the method with the compiler's own model of
the editor sources, finds which locals must become fields, and rewrites only their declarations (`string name = ...`
became `name = ...`). A stage returns `BakeResult?`: `null` to go on, or the result that ends the bake, so each of the
57 `return Fail(...)` stands in a stage word for word and `Run()` is one chain of `??`. By hand: the class's head, a
comment line above the stages, two notes put beside the code they are about (the timing helper's, and the one on
deciding early whether the bake packs an atlas), and four comment lines about code that is in another file or stage now
(three said "below").

**Changing the bake.** The head of `Tests/AnimatedBakeStagesTests.cs` says what a new line, stage, helper or shared
value needs.

**What was checked.** The line check, the name check, the bakes and the planted faults are one-off runs outside the
repository (`C:/tmp/haf-anim-stages`); nothing in the push gate repeats them. The push gate runs the compile check and
the unit tests, the six below among them. A second review (2026-12-30) found that the first version of these notes
claimed more than was run; the bakes were then compared again, more strictly and with nine cases more, and the
numbers here are from that second comparison.

- *Line for line* (`check/lines.py`): of the method's 834 non-empty lines 755 stand unchanged and in order, 9 moved
  unchanged with the two notes, 65 declare what is a field now and lost nothing but the type, 4 are the comments
  reworded above, and 1 hands a field over (`out clipColl` for `out var clipColl`). `UniversalBaker.cs` is identical
  before the method and after it.
- *What every name means* (`names/`): old and new were each compiled with the other editor sources, and the uses of
  each name counted by what the compiler takes it to mean, the types in declarations left out. The old method's 2,102
  uses have the same counts in the stages; the 85 more in the new file are the declarations that became assignments.
- *Unity's compiler* (`tools/editor_compile_check.sh`): passes, 211 sources. It gives 6 warnings before and 6 after.
- *Unit tests*: 5,514 passed, 0 failed; six are new. Four older tests that read the bake's source were pointed at the
  new file.
- *Real bakes, old code against new* (`r2/BakeCompare.cs`, `r2/compare.py`). Unity 2021.3.1f1 in batch mode, in two
  throw-away projects that hold a copy of the game SDK's assemblies and this package by a `file:` path: one on master's
  `editor/` (`c1d1d227`), one on this one (comments were touched up after; the code lines are the same). 45 cases from
  a snapshot of the registry (`pack.json`) and of each model file: **35 bakes of 14 models that succeed, and 10 that
  must be refused. All 45 are the same on both sides.** 23 finished on the C# route, 9 on Blender's, and 3 began on
  the C# route and were handed to Blender (`csharp-fallback`: two of an `.fbx` source, one with `localNodeAnim`).
- *What those cases turn on.* C# route: a soldier with four clips and with all nine roles, roles taken away, a re-bake
  that reuses the slim, a bake without a Model file, single and multi material, the split, Pack mesh, the owner's
  colour on flags, surface detail on several materials and on one, a deploy conversion, donor sockets, static parts,
  the solid atlas (`opaqueAlbedo`), the default route. Blender's route: roles, reuse, "Fix 100x oversize", the split,
  surface detail, sockets, and a switch back to C#. The slim was really reused in four cases (04, 05, 18, 33); taking
  roles away (03, 32) makes a new one, because the roles are part of the cache note. The refusals: a bad name, no
  name, no movement clip, a clip that is not there, no slim file and a missing model file; two of them (58, 59) over an
  existing bake, whose 14 shipped files were put back.
- *What each record holds*: the result, every Console line, every mesh (positions, normals, tangents, texture
  coordinates, triangles, bone weights, bind poses, as the floats' bits), the clips' curves, the textures' bytes, the
  prefabs' nodes, a hash of each file and of its import settings, and the text of every Unity asset with each
  reference written as the file and object it points to. In numbers: 2,059 Console lines; 382 files in
  `Assets/Resources`, with 15 meshes and 39 textures; 1,261 extracted and rig files, with 106 meshes, 274 clips and 288
  materials; 806 asset texts (37 skeletons, 143 clip collections, 66 prefabs, 365 material files, 195 others), all the
  same to the byte.
- *What was masked in that comparison*, each traced first: times and the time of day, GUIDs and Unity's invented ids
  (a reference is compared by what it points to), the two projects' and packages' folder names, file times in the
  cache notes, the temporary id in an `.obj`, the order of the objects inside an asset, and the order of one Unity
  warning ("Main Object Name ... does not match filename"). Blender's own `.fbx` files are not compared as files, only
  what Unity imports from them: in the first comparison their size differed in 13 of 22.
- *Is that noise?* Master's code was baked a second time in a fourth project, ten of the first comparison's cases. The
  size of all 12 of Blender's `.fbx` that could be compared differs there too, and so does the warnings' order. Beyond
  that only four Console lines differ, which the editor writes at its first bake of a session.
- *Would the comparison have seen a difference?* Four faults were planted, in a third project, and each is seen.
  `LoadSurfaceDetail` taken out of `Run()` (first comparison) changes the Console lines and the atlas picture. Three
  that the unit tests let through (second comparison): the wrong idle clip in the result changes the result line; the
  single atlas without its detail source changes the atlas; the role files imported on the C# route too makes the bake
  fail.
- *What the compiler does not see* (`Tests/AnimatedBakeStagesTests.cs`, six tests that read the file as C# syntax): the
  entry makes one run, both public overloads route through the transaction that restores a failed bake's old files,
  and neither the overloads before forwarding nor the stages directly reference the baker's entries again.
  `Run()` starts the 22 stages in order. Each stage and helper has a reference from that chain, and the stages and
  helpers take no shortcuts to other stages. The tests count `return Fail(...)` by stage, check the rig checkpoint's
  timeout and the cancellation handler's rethrow, and reject new `throw` or `goto` statements. A local may not
  take a field's name. Each field starts with a top-level write before another stage reads it, with the five that more than one
  stage writes listed. A first write through `out` must be a direct call in the opening statement so a conditional or
  deferred call cannot skip it. A field that starts with null, false, an empty string or `default` needs an assignment
  or `out` call in that stage that could replace the placeholder.
- *Planted faults*, each on a copy, the unplanted copy green first: 64 of 70 fail a test by name (`r2/plantset.py`
  holds each exact edit). The six that pass: one refusal removed while another is asked twice, state kept in a static
  of `UniversalBaker`, one role's clip in another role's result, the success stamp not deleted before the slim, the
  single atlas without its detail source, and the role files imported on the C# route too. Of 17 harmless edits 14
  pass. Three are refused, and the code has to be written the other way: the entry handed over as a lambda, a
  `static readonly` in the class (a `const` is accepted), and several fields set in one chained line.
- *First review.* One independent reader compared the move line by line and found no change in behaviour. What it
  found was in the comments (among them one that said every GUID is checked: the atlas's is not, before and after) and
  in the tests (a run started from another file of the class, writes by `|=`, `??=`, `++` or a tuple, harmless edits
  refused); corrected.
- *PR #430 follow-up.* The original guards accepted six planted faults involving re-entry through `BuildAnimated`, a
  skipped transaction, a conditional `out` write, or a missing static atlas resize. The revised guards reject all six
  and accept a formatting change and a validation failure before the transaction. The 5,514 unit tests passed.
- *Second review*, two more readers, one on the code and the tests, one on these notes. No change in behaviour found.
  In the tests: the other ways into a second bake, a `throw`, a `goto`, a write through a `ref` local and a field left
  at its placeholder were not held, and a `#region`, a `#pragma` or a longer heading was refused; corrected. In these
  notes: the Bake Tests' 48 feature rows were given as evidence, but they never run the animated bake and are taken
  out; the skeletons and clip collections had been compared for only some of the cases (a later case with the same
  name replaced the file); a reuse, the file counts and the reasons for two limits were wrong.
- *PR #431 follow-up.* The revised tests rejected five edits that the previous tests accepted. They covered an
  escaped reference to the private entry in another partial, a bake started before the transaction, cancellation
  converted to an ordinary exception, a placeholder assigned again and a reference alias that never changed the
  field. An unrelated `Build` member and a comment in an inactive branch both passed after the revision.

**Limits.**

- Of the 57 refusals six ran: a bad resource name, no movement clip, a clip that is not there on each route, no slim
  file on each route. (The case without a name is turned away before the stages.) The other 51 stand as they were
  written.
- Not baked: a `.blend` source, a bake refused for too many draw pieces, a model whose rig the C# route refuses for
  a reason other than its file type or `localNodeAnim`.
- Three settings had little or nothing to do. The nation's flag box only prints a warning in an animated bake. "Fix
  100x oversize" is ignored on the C# route, which says so (it did work in the Blender case). Pack mesh did nothing in the
  case without a split, and says so.
- The tests hold no order inside a stage, as nothing did before: among others that the settings note is deleted before
  the rig is slimmed, so that a failed run is not taken for a good one by the next bake.
- In the failed Blender re-bake (59), the transaction restored the shipped files on both revisions. The failed
  slim had already removed the intermediate FBX files, so the restored clip collections could not resolve those
  editor references until a successful re-bake. The links survived the tested C# failure (58).
- No performance comparison was made.
- The batch runs also executed the 48 Tier 1 feature rows on both revisions. Tier 1 only exercises the static bake,
  so those results are excluded from the animated-bake comparison. The Tier 2 row that exercises the animated
  pipeline was not run. No checks ran in the author's editor on screen or in the game.

### The Model Factory window in named sections

The Model Factory's window was drawn by one method of 809 lines, `OnGUI` in `editor/ModelFactoryWindow.cs`; 38 commits
since 2026-10-31 changed lines in it. Since 2026-12-31 it is 38 lines that name the window's rows and sections from
top to bottom. Each is a private method of the same class, 16 new ones beside `DrawSettings` and `DrawPreview`, which
were methods already. What a click on Clone and on Remove does is a method too (`CloneForm`, `RemoveSelectedEntry`).
The longest of the new ones is `RemoveSelectedEntry`, 138 lines, then `DrawSourceGeometrySection`, about 85. No change
was meant in what the window draws or does, and none was found.

**The tests came first.** `Tests/WindowOutline.cs` reads a window's source as C# syntax and writes down what `OnGUI`
draws, in order: every control with its caption, the setting it shows and sets and its limits, the conditions and
greyed groups it stands in, and under a button what a click does. It follows a call to any method of the window that
draws, also inside a `switch` or a loop, and fails on a statement it cannot look into, so the list is the same whether
the window is one method or many. The list of this window is kept in `Tests/ModelFactoryWindow.outline.txt`, about 455
lines. It was made from the window before the split and committed
with it; the split changes six lines of it, all about one variable. Clone and Remove both put the dropdown back on
`<New>` by `sel = 0`. `sel` is a local of the row, so that line now stands behind the click's method, and
`RemoveSelectedEntry` answers whether it is due.

**Changing the window.** Change it and run `ModelFactoryGuiTests`. The first test shows every line that differs
and names two files: if all of them are changes you meant, copy the new list over the old. A new section is any private
method that draws and returns nothing, called as a statement of its own; it needs no entry in the tests. The code of
one click, cut out into a method of its own, does: add its name to `Clicks`, or the list holds only the call.

**What the seven tests hold** (`Tests/ModelFactoryGuiTests.cs`):

1. The window draws its list.
2. Every setting is set by a control that is handed that same setting (its name in a tip does not count). Accepting
   a new list does not switch this off. A result that goes through a local first is not seen here, only in the list.
3. Remove takes the entry selected in the dropdown, not the name typed in the field. It refuses a name with a path in
   it, completes the undo copy or ends the click, then changes the registry, and deletes baked files only after a
   removal that happened and only for the button that says so. Undo is offered only after such a removal, and the copy
   is thrown away only when the entry is certainly still there. No test held any of this before.
4. Clone and Remove leave the dropdown on `<New>`.
5. What draws is called where the list can follow it: not from a lambda or another method, not under `#if`.
6. The reader itself: one method and many give the same list.
7. The report of the first test names every line that differs, not only the first.

**What was checked** (the tests are in the repository; the rest are one-off runs outside it, `C:/tmp/haf-factory-ongui`):

- *Line for line:* two old lines are changed, the two with `sel = 0`; every other line of the old file is in the new
  one. New are 18 method heads with their braces, the 18 calls, two `return` lines and six comment lines.
- *What every name means:* old and new file compiled with the other 210 editor sources; 1,528 names, each bound to
  the same field, method, type or local, with `sel = 0` and the two answers set aside.
- *Planted faults:* 63 of 63 fail a test by name (one of them, an `#if UNITY_EDITOR` round a call, changes nothing in an
  editor window but is refused all the same); 15 harmless edits and the unchanged window pass.
- *The real window, before and after:* a temporary Unity 2021.3 editor on an empty project, with the registry, the
  game's config folder and the backup folder all copies of its own, drew the window in 20 states: new, ten saved
  entries, and what no saved entry brings (a taken name, a taken pawn, a name with a space, a missing file, a registry
  that is broken or held open by another program). Then it clicked in the window's own row: Refresh; Clone, from a form
  in step with the registry and from one that was not; Remove answered with Cancel, with keep files and with delete
  files, Undo after both; and four removals that have to be called off (registry held open, no undo folder possible, a
  name with a path, an entry that is gone). Old against new: 58 pictures (27 distinct) and 32 texts (the window's
  fields, its status line, the files on disk), all 90 the same. Delete files took the two baked files and left the
  portrait; Undo brought both back. The old window drawn a second time: 84 of the 90 the same; six texts differ only
  in the undo folder, which gets `-2` when two removals fall in the same second. A copy that ignores the answer of
  `RemoveSelectedEntry` was caught too, by its status line and not by a picture: after the first confirmed removal
  the window did not say `Removed`, and the run stopped there, with the 70 files up to that point the same.
- *Every control, clicked:* the same editor pressed a grid of points over every page in six states (settings open, a
  static entry, an animated one, a new one, a form that differs from the registry, a broken registry), at most a few
  times a control, and typed a 7 and Enter where the keyboard went. After each press it compared the form, the window's
  fields, the registry, the backup folder and what was asked or opened, then put all back. Bake, the Animation Lab's
  opening, file pickers, dialogs, popups and pick lists were stand-ins that note how they are called; Save settings, Make
  static, Reset, Validate pack and the two registry recoveries ran for real on the copies. 1,023 presses changed
  something, in all 42 settings; old and new gave the same 1,023 records. A copy with three mistakes in clicks (the note
  that Disable was touched, the entry that Reload takes, the guess after Browse) differed in 28 of them. Not told by
  it: what Center does (the view already stood there), and a recovery from git that succeeds (the copy has no git).
- *Review:* one independent reader found no change in behaviour, and holes in the first version of the tests: that
  version shortened a click to the calls it made, left out `DrawSettings` and `DrawPreview`, and followed only methods
  named in a table. Fifteen of the planted faults are from that review or its kind. A second reader, on the finished
  pull request, found no change in behaviour either, and more holes in the tests: a section called in a `switch`
  vanished from the list, a control under the 3D picture and a `when` on a `catch` were not noticed, and the report
  stopped at the first difference. A third reader read the tests as they were then and found two faults they let
  through: a row cut out with `sel` as a plain parameter, which puts only its own copy back on `<New>`, and a text that
  lost its `$` and shows `{name}`. The reader of the window now refuses the first and marks the second. The tests as
  described above are the answer to all three.

**Limits.**

- The list leaves out tooltips, widths and heights, and a text after its first 48 characters; of a text joined from
  pieces it holds the first piece, whether a later one has values in it, and what is no text. Of the preview it holds
  the row of controls, and of the mouse and
  the 3D picture under it only what draws or leaves the method, with the conditions it stands under.
- It is made by syntax. A control drawn by a helper of another class (`MaxImport.TypedPathGui`) is one line with its
  call, and a method that a click calls (`DoBake`, `SaveOnly`, `UndoRemove`) is named, not followed.
- Renaming a local that the list shows changes a line of it.
- Nothing was run in the author's own editor on screen. The answers of the Remove dialog were given by the drill, in its
  place. Not clicked: the buttons whose lines did not change (Pick, Browse, Bake, Save settings, Reset, the Animation Lab,
  Validate pack), and no setting was changed by mouse. The temporary project has no models, so the preview stayed empty.

### A tiled cell holds the picture's own range

A material whose texture coordinates run over more than 1.5 tiles is *tiled*: the bake maps its whole run linearly
across its atlas cell (`UniversalBaker.TileSpan.Cell`) and makes the cell's image to match (`PreTileAlbedos`). Until
2026-12-29 that image was the picture repeated a whole number of times from its own origin, `round(run)` repeats. On an
Sd.Kfz. 251 half-track (unit `MechanizedInfantry`, an animated bake) one picture, `Tracks`, holds the track strip and
the wheel faces. The track band runs V -0.546 to 1.303 (1.85 tiles); the wheels use the picture once. The cell got the
picture twice and every coordinate was spread over the band's run, so a wheel mapped at V 0.5 read the picture at
2 x (0.5 + 0.546) / 1.849 = 1.13, that is 0.13: every wheel drew pieces of other wheels' pictures ("the dark circles ...
get clustered, while in the Vehicle Lab it looks fine"). Now the cell holds the window of the wrapped picture that the
run covers (`editor/AtlasTileRules.cs`: `Window` decides, `SourcePixel` is the pixel a cell pixel shows), and the same
linear map lands every coordinate on the texel it was painted on (to the cell's own pixel: a cell pixel shows one
source pixel, so a coordinate reads at most half a run of source pixels beside its own). A run of more tiles than the
picture has 48 px strips keeps the capped whole repeats (where the run starts has no say: a tile of the run must keep
48 of the picture's pixels), and its cell is the one it had. A *short run*, up to 4 tiles, needs only 16 pixels a tile
(`ShortRunTiles`, `ShortRunMinPx`; the third review): a stealth helicopter has eight 32 px pictures run over 1.65
tiles, which under the 48 px rule alone kept the old fault. A picture that fails both keeps the cell it had. Every other tiled cell changes with this, also one whose run started on a tile edge and was a whole number of
tiles: a cell pixel shows the source pixel under its centre (row 2y + 1 of a two-tile run, where it showed row 2y).
Two tiled materials of one picture share a cell only when their cells hold the same range (`TileSpan.WindowKey`: the
same run, to the bit); with whole repeats, equal repeats were enough. No golden was found that holds a Factory atlas's pixels: the Bake Tests' goldens are the Workshop's, the
Lab's and the rig routes' files (looked for by name in `editor/`, not by reading every golden).

**How the cause was found.** From the user's own bake, before any code was read for a fix: the Console line
`tiled material 'mat0_Tracks': UVs span 1 x 1.8 tiles -> 1 x 2 repeat(s) baked into its cell`, the rigged file's
coordinates per mesh (wheels inside the unit tile, the two track meshes V -0.303 to 1.546 in glTF's frame, no triangle
of the 4,680 crossing a tile edge), and the shipped atlas decoded with the baked mesh's coordinates drawn over it: the
picture twice in its cell, the wheels' islands lying across the two copies.

**The half-track, old code against new** (a one-off outside the repository, `C:/tmp/haf-build/mechinf-wheels`: the
Factory's `BuildAnimated` on a snapshot of the registry entry and of the rigged file, in a throwaway Unity project with
stand-ins for the game's SDK types; old = master `89969116`). Both bakes: 38,999 vertices, 29,100 triangles, atlas
2048 x 2048 DXT1. Positions, texture coordinates and triangles are the same to the bit: the change is in the cell's
picture alone. (The bake's own line prints the run as `V -0.545 .. 1.303`; read from the rigged file it is -0.5456 to
1.3033. The Factory reduces the model's triangles before it reads the run, and in the reduced file the run starts at
-0.5449; the figures below use the original file's.) Per vertex in the `Tracks` cell (26,351), the coordinate it was mapped on follows from the linear map
and the file's own V range; for 96.7 % that coordinate is one of the rigged file's own within 0.004 (the other 3.3 %
were not looked into). The colour the shipped atlas shows there, against the source picture at that
coordinate (picture scaled to the cell's 864 px; largest channel difference, of 1):

| vertices | old: mean | old: within 0.10 | new: mean | new: within 0.10 |
|---|---|---|---|---|
| wheel faces (U from 0.25), 23,926 | 0.060 | 84.9 % | 0.017 | 100.0 % |
| track strip (U under 0.25), 2,425 | 0.041 | 87.3 % | 0.019 | 97.5 % |

The share is a weak measure on this picture: the old bake, plainly wrong on screen, still scores 84.9 %. The drawings
of the two bakes are the stronger evidence (wheel discs with tyre tread on them before; the discs, the front tyre and
the sprocket as in the Vehicle Lab after). The new bake's 60 track-strip vertices that miss by more than 0.10 (the
largest miss 0.154) all lie at the top end of the band's run, at cell fraction 1 along V: on the cell's border, where
`TileSpan.Cell` puts the run's end with no inset. None lies within 3 px of the border along U. The bake's Console has
no `span outliers` line for the material.

**The Unity rows** (`BakeFeatureTest`, Bake Tests > Features): `a part reads its own place in a picture that another
part repeats (along V)`, `(along U)` and `(along V, a 64 px picture)`: a 256 px picture twice, and one that only the
short-run rule lets through (1.85 tiles of 64 px). One material with a picture of four colour bands along the run; a band-shaped
part mapped -0.30 to 1.55 along it and a second part inside one tile, on the green band; a second material so that an
atlas is packed. From the shipped mesh and atlas each row reads the texel under the second part's middle and under
five places along the band. A shift under an eighth of the picture passes: the bands are a quarter of it wide and the
places are read at a band's middle. They are static bakes (the animated bake has no row). In the same throwaway
project (four other rows fail there on every code, because the stand-in SDK has no mesh list: `split skeleton carries
one mesh entry per chunk` and three Pack mesh rows):

| code | pass | fail | the new rows |
|---|---|---|---|
| master `89969116` (the rows do not exist) | 33 | 4 | |
| the fix (`cd0989b1`) | 36 | 4 | all three PASS |
| the fix with `Window` answering no (the old picture) | 33 | 7 | all three FAIL: `the part inside one tile (mapped at V 0.375, band 1) shows (49, 90, 220): band 2, 1 off`, the same at `U 0.375`, and on the 64 px picture `the band (mapped at V -0.125, band 3) shows (200, 40, 40): band 0` |

The first two rows gave the same verdicts on `4a71a76d` and `80711fea`, before the third was written.

**The unit tests** (`Tests/AtlasTileRulesTests.cs`): the whole suite on `6e37a8df` (merged with master's #424) is
5,434 tests, none failing (5,418 on `cd0989b1`, before that merge). Thirty-six plants, each made in a copy of
`cd0989b1` and run against the two rule test classes (18 tests, green unplanted): 35 fail a named test. By what they
change:

| plants | number | caught |
|---|---|---|
| the window's rule: rounded, strict, floored, untiled | 4 | 4 |
| the short run: left out, no pixel floor, any length, strict at 16 px, strict at 4 tiles | 5 | 5 |
| the pixel a cell pixel shows: centre at a quarter, at three quarters, dropped; rounded; start, span, wrap dropped; the window ignored; the repeats unguarded | 9 | 9 |
| the sharing key: start, span dropped (U, V); an unwindowed axis read; minus zero; the `/` between the axes dropped | 7 | 6 |
| the cell sharing: window ignored, window not passed on | 2 | 2 |
| the Console line: mixed axes said as a range, the old line said as mixed, coarser by the smaller axis, an axis's coarser figure inverted, the axes swapped | 5 | 5 |
| the baker's lines: no key to `PackCells`, a column unmapped, the V window off, the line's axes swapped | 4 | 4 |

The baker's four are caught by a test that reads the baker's source, not by a bake. The one that passes every test
drops the `/` between the key's two axes. No test can tell it apart: each axis is `-` or two eight-digit hex numbers,
so the joined text names one key with the separator or without it.

**The Console line** was the baker's own until the second review, and nothing ran its line for mixed axes. It is
`AtlasTileRules.TiledLine` now; the test holds the half-track's old line to the letter, as the user's Console printed
it.

**The flag-tint drill's `Tower`** (`tools/flag-tint-drill/FlagTintBakeDrill.cs`, the Unity step that holds
`PackCells`' "same repeats") was mapped over 2 tiles of a 96 px picture: exactly the window's limit, so it had a cell
of its own by its window as well and the drill no longer held the repeats. It is mapped over 5 tiles now (capped at 2
repeats, and too long to be a short run: no window). On `cd0989b1` the drill passes (`4 materials in 3 cell(s) (mat0_Wall = mat1_Wall2)`); on a copy
with the repeats left out of the call it fails by name: `FAIL static cells: ...` with `4 materials in 2 cell(s)
(mat0_Wall = mat1_Wall2 = mat2_Tower)`.

**Seen in the editor.** On 2026-12-29 the user re-baked `MechanizedInfantry` in their own project with the fix (the
branch at `0485489c`) and looked at the Model Factory's preview: "the wheels look right now". The Console printed
`tiled material 'mat0_Tracks': UVs span 1 x 1.8 tiles -> its cell holds that range of the picture (U one tile,
V -0.545 .. 1.303): every part reads the picture where it was painted`. That bake's atlas, read from copies of the
project's files: the `Tracks` cell differs by 4.4 of 255 (rms) from the range computed from the source picture; the
same range moved by one row of the cell differs by 8.5 or more, and the old whole repeats by 16.7.

**How many models it touches** (a one-off count, the Review Backlog names the script and its limits): of the 85
extracted models in the user's project 37 have a tiled material. Galleons gets two more atlas cells and
SailShipOfTheLine one, because two of their materials share a picture with different runs; no other model gains a
cell. The short-run rule changes 13 materials: StealthHelicopter's eight, two of SailShipOfTheLine's, and one each of
LightCruisers', EarlyDestroyers' and OceanLiner's.

**Static bake regressions.** The three tiled-sheet fixtures also sample the baked normal and roughness atlases
at the same mesh UVs as the colour atlas. Their source maps have a different resolution from the albedo.
A height-based UV fixture compares the atlas with a control whose source UVs stay inside one tile.
All seven checks failed on the original PR code and passed with the fixes in the temporary Unity project.
The tiled cutout fixture has four transparent rows. The window alone reduced their sampled coverage below
the 1% threshold and produced DXT1. Checking the source before resampling produced DXT5.
All 48 feature rows passed with the fixes in a temporary Unity project using the modding SDK assemblies.

**What is not covered.** Nothing was seen in game. The old-against-new bake is one
model, with 1.85 tiles on one axis; it and the Unity rows ran in a throwaway project with stand-ins for the game's SDK
types, not in the editor project's own Bake Tests, and the old-against-new bake was made at `a3fcf2e3`, before the
three reviews' commits, and not repeated after them. The user's re-bake was made at `0485489c`, before the short-run
rule, and no model that needs that rule (StealthHelicopter) has been baked with it: the 64 px row holds it. No capped material, no material with one axis on its range and the other
capped, no long range (13 to 16 tiles), no district, prop or projectile was baked old against new. No row bakes two
tiled materials that share a cell. The vertices on the cell's
border were not looked at on screen. A run too long for its picture, the surface maps on capped axes,
the lost sharing and the cost in sharpness are in the Review Backlog ("Model Factory - a tiled cell holds the
picture's own range"). The comment at `BakerRules.TiledSpan` (`editor/EditorRules.cs`) still describes whole repeats
for every tiled run: that file is held by the Blender parity stamp, and two comment lines were not worth a parity
run.

### Parts stacked on different tiles of a picture are folded face by face

The Iowa (unit `Battleships`, a static bake, 2026-12-31) lost its railings in the bake. Its material 0 is a 128 x 128
picture, 12.5 % of it opaque: one wire, a stripe across it. Its 7,320 triangles lie over 7.98 tiles of V, but none
runs more than 0.045 past its own tile. Eight tiles are too many for a window on 128 px, so the cell got two repeats
under the whole run and most wires read see-through texels, which the game's 50 % cut removes. `AtlasTileRules.FoldFaces`
folds a capped axis when every face stays within `FoldEdgeSlack` (0.05) of its tile, including faces excluded from
the span estimate. This keeps one copy of the picture in the cell. The rule applies to static bakes with source UVs
and ordinary atlas cells. On the Iowa it applies to V of materials 0, 18 and 43.

**The Iowa, old code against new** (a one-off outside the repository, `C:/tmp/haf-build/iowa-rails`; old = master
`4ffaca86`; stand-ins for the game's SDK types, so with Pack mesh off; the entry is otherwise the user's). Each face
that reads a see-through texel was sampled at several points:

| | old | new |
|---|---|---|
| faces that read a see-through texel | 10,154 | 10,154 |
| of them, with no sample above the 50 % cut | 6,492 | 153 |

The 153 were not looked into one by one. In the drawn views the posts stood without wires before, and all three wires
are there after. One other thing changed: material 18, soft smudges that are mostly see-through in the middle, was
drawn as solid blobs and now keeps only its rim, which is what the source picture gives at a 50 % cut. With the real
SDK and Pack mesh on, as the user bakes it, the new code's bake succeeds and the SDK's quads match the prediction on
all 8 pieces. Not seen in game.

**The Unity rows** (`BakeFeatureTest`): `parts stacked on different tiles of a picture each show their own place in it
(along V)` and `(along U)`: eight strips, each on its own tile. With the stand-in SDK four other rows fail on every
code, as in the section above:

| code | pass | fail | the new rows |
|---|---|---|---|
| the fix | 46 | 4 | both PASS |
| the fix with `FoldFaces` answering no | 44 | 6 | both FAIL: `strip 0 at band 1 shows (200, 40, 40), 160 off` |

With the real SDK's assemblies in a temporary project, all 50 feature rows pass on the fix.

The review adds alpha-cutoff checks to both stacked-strip rows and a third fixture with a small strip spanning ten
tiles. That strip is excluded from the measured UV range because of its high stretch. Its baked UVs must still
span the cell under the fallback mapping, since it is part of the rendered mesh.

### The naval stealth hooks against the game's own code

`bash tools/naval_stealth_game_drill.sh` runs the hooks of `Patches/NavalStealthPatch.cs` on the **installed game's
own code** (the push gate's step *naval stealth game drill*, last on the lane, after the card image drill). The unit
suite (`Tests/NavalStealthRulesTests.cs`, 235 tests) holds what the file means and the arithmetic; this holds what only
the game can show: that the eleven reads HAF rewrites are still where they were, that the rewritten methods compile
on the game's runtime, and that the game's own turn pass then does what the feature promises.

How it is built: the game's property engine is started for real (`SimulationController.Initialize`), and a small
world is put in it through the game's own allocator: three empires with their diplomatic relations, four
territories and three tiles. One empire has a city that all four territories belong to, and has, in the first territory, a scout sailing with a destroyer, a sonar buoy
and a patrol plane; in the second, under a 1.5 detection factor, a scout, a destroyer and a buoy; in the third a
scout alone; in the fourth a patrol plane alone, which has no regular detection at all. Another empire has a hunter. The first empire's hidden units stand on the first tile (a submarine, a
spy, a corvette, a submarine with a spy, a balloon army, and three squadrons: seaplanes, bombers and stealth planes, called ghosts here) and on the second tile, in the
territory where only the scout watches (a submarine, a spy, a submarine with a squadron of missiles aboard, and a squadron with a line of two values, the
phantoms);
one more submarine and one more squadron of seaplanes are under the patrol plane. The game's own methods are then called:
`GetUnitCollectionStealthRegenFromSpecificTerritory`, `GetNumberOfTurnBeforeStealthDepleted` and `...Replenished`,
`GetStealthRegenFailureFlag`, `GetTurnBeforeExhaustingStealth`, the turn pass `NewTurnBegin_UpdateStealth` for
armies and for squadrons, `AirStrike.IncludeAttackerParticipant` with the game's own `UpdateStealthStatus` behind it, the two warning passes (through the game's own `Notify`, into the empire's own list of
notifications) and `AgentAncillary.GiveInfiltrationExperienceGainFor`: all nine rewritten methods, all eleven reads, each reaching the game's `GetBestStealthDetection` and its diplomacy test; and the strike's hook. The screen's
data goes through the game's own round over its snapshots (`Snapshots.Synchronize`, `Present`), with the detection
screen's snapshot the only one in it.

**On Unity's 64-bit Mono only**, entered through `tools/deploy-drill/MonoHost.cs`: the engine scans every type of
the game's simulation assembly when it starts, and .NET Framework cannot load one of them (`Region`). Without the
game or without a Unity editor the step is a SKIP. Five runs, each a process of its own because the plugin reads its
file once: 92 checks with the file below, 20 without a file, 49 with the number of units counted, 31 with spies found by
security and 41 with hidden units that have a threshold:

- **the control, unhooked:** every hidden army and squadron on the first tile loses the same 6 a turn (the scout's
  5 and the buoy's 1), the two on the second tile the same 5, whatever they are; a hidden squadron strikes hidden whatever watches the
  target, a found one strikes seen, and a submarine whose missiles are found loses all its stealth with them; the report of a
  hidden strike names the striker when anti-air fired;
- **hooked, with `haf_naval_stealth.json`** (sea found by naval, land and air units by land, which is the regular value;
  by their own lines one corvette by land, the seaplanes by naval, the ghosts and the balloon by air, the phantoms by
  naval or air. Naval: sea units give their regular value, the hunter 9, the patrol plane 2 and a buoy 2 by name. Air:
  a scout gives 3, the patrol plane 1, a buoy 4 and the hunter 6, all by name):
  - the submarine loses 7 (destroyer 3 + patrol 2 + buoy 2; the scout, the army's first unit, gives nothing), the
    spy and the corvette still 6, the mixed army 7; three turns left against four;
  - the turn pass takes 21 to 14, 15, 15 and 14 for both units of the mixed army, the seaplanes to 14 and the
    bombers to 15, and never below 0;
  - **found by the air value, the ghosts and the balloon fall from 21 to 13** (scout 3 + patrol 1 + buoy 4 = 8), the
    phantoms to 18 where only the scout's 3 is; the phantoms would lose 8 on the first tile (naval 7, air 8) and 2 under
    the patrol plane (naval 2, air 1);
  - **infrastructure:** the city builds a radar in two steps (air 2 and 4), a listening post (naval 5) and something
    the file does not name. In every territory naval rises by 5 and air by 6, under the detection factor where there is
    one: the submarine would lose 12 for 7 on the first tile and 15 for 7.5 under the factor, and is found where only a
    scout watches (5); the spy's 6 stays. When another empire takes the city the values go with it, and a territory taken
    out of the city loses them;
  - **where only a scout watches, the submarine is not under detection and regains 3 in the turn pass (21 to 24),
    while the spy beside it falls to 16**;
  - **the submarine with missiles aboard stays hidden there for six turns, and so do the missiles** (both back at 30,
    the spy at 0): the game takes all stealth from a ship whose squadron is found, and missiles are an air unit,
    which the scout finds. Off the ship the same missiles would lose the regular 5;
  - **an air strike:** the ghosts strike the first tile and lose 8 (21 to 13), and the second and lose the scout's 3, though
    they are based on the first both times; the phantoms, found by naval or air, lose the air 8 there and 1 under the patrol
    plane, never the naval value. All of those strikes are seen, the first one too; the bombers, found by land, lose nothing and stay
    hidden. Strike after strike the ghosts have 13, 5
    and 0, seen each time, and the game sends their owner its message once, at 0. In a mixed wing only a participating aircraft
    that is found by air gives the strike away and loses stealth;
  - **its report**, made by the game's own `AirStrike.Begin` for the state in which anti-air fires: the ghosts are named, the
    bombers, whom nobody found, are anonymous, and without anti-air there is no report at that point;
  - **missiles from a hidden submarine** and aircraft aboard one: the strike is seen, and the ship and the
    aircraft keep all they had. From a submarine that is found already, aircraft lose stealth
    like any squadron. A missile strike from land costs stealth like a bomber's, a nuclear one nothing;
  - where the regular detection is 0 and the patrol plane's fixed 2 is all there is, the submarine and the seaplanes fall to 19;
  - **the warnings and the infiltration:** a territory's owner reads 3 turns for the submarine (4 unhooked), nothing
    for the one only a scout watches (5 unhooked) and 11 for the one under the patrol plane (nothing unhooked); with
    7 stealth left the submarine, the mixed army and the seaplanes get the "found next turn" warning and the spies
    do not (nobody, unhooked); with 2 left the two under the patrol plane get it as well (not unhooked); an infiltration is rated by 7, 0 and 2 for those submarines, by 6 and 5 for the spies, by 8 for the balloon, which gets both warnings by its air value;
  - **the hint under the cursor** (the game's own `BaseArmyCursorClient.Refresh`, stopped where it asks for the text):
    moved to where the destroyer is, the submarine reads 7 and 3 turns and the spy 6 and 4; where only a scout
    watches, no hint for the submarine and 5 turns for the spy; under the patrol plane 2 and 11 turns for the
    submarine and no hint for the spy; the mixed army reads the higher of both each time, the balloon its air values
    (8, 3 and 1);
  - under the 1.5 factor the spy would lose 9, the submarine 7.5 (the destroyer's 3 and the buoy's fixed 2, both
    under the factor), the mixed army 9 (there the regular value is the higher);
  - when the agreement that shields the first empire from the third ends, the third empire's hunter leads the naval
    value (9) while the second empire still leads the regular one and the air one;
  - an inactive buoy gives nothing;
  - the table for the screen holds the same numbers per empire, an index outside it is 0, and a table that changed
    moves the game's own stealth frame, while an unchanged one does not;
  - **the screen:** closed, no table is made; opened in a frame that has passed already, or just after a round began,
    it has the table and is told to redraw; a change of the naval value alone reaches it in the frame it happens in,
    and so does the next change right after; the change is said before the round's first screen copies; when nothing
    changed it is not told; after a session's reset the table is made again, also at the same frame number;
  - **the labels**, written by the game's own methods on the game's own widget classes: the pin says the regular 6 and
    under it naval 7 and air 8, for either side of the screen's switch, 0 and 3 where only a scout watches, and the 6
    alone where neither is; the selected territory's line says 7 and 8, and 0 and 3 for the scout's territory; the popup
    says hostile 7 and 8 and own 0 and 0 for one empire, 9 and 6 and 7 and 8 for the other, 0 and 3 and 0 and 0 for the
    scout's territory, and what the three values are. The popup goes the
    game's whole way: it fills its request, the answer comes, the game clears the request, then the labels are
    written. For a territory the table does not have, or a popup that was not the last to ask, the game's text stands;
  - the one name in the file that is no unit, and the one that is no infrastructure, are each said once, after the definitions are there and not before;
- **a game that changed is refused:** the turn pass's two reads are found for an army, then a squadron; the same
  method with the reads expected the other way round, with one more, or with one fewer, throws by name;
- **a later patch that changes a detection read switches the whole feature off:** Harmony installs a second
  transpiler that changes the instruction sequence. HAF leaves one warning, the rewritten methods and the air strike
  give the control's numbers again, and removing the second transpiler leaves the feature off;
- **a file that does not count units leaves the land value the game's:** two more destroyers change neither value, the
  table holds no land value, and the four rewritten methods of the screens give the game's own pick and number;
- **the number of units** (the third run; the same file with `diminishingFactor` 0.5). The strongest unit in full, the next for half:
  - a scout (5) and a destroyer (3) with the buoy's 1 take 7.5 from the spy, 11.25 under the 1.5 factor; two more
    destroyers in another army make it 8.625, and the naval value goes from 7 to 9.25. The turn pass takes exactly that;
  - **a factor for each value:** the same world with a factor for naval alone (1: submarine 13, the others as in the
    game, the screen's land value the game's own), then for land and air alone (1 and 0.5: spy 15, submarine 7, ghosts 8);
  - planes on patrol are counted apart from the armies, their best in full;
  - **the empire that leads by number is the one the screens name:** its own copy, the popup's request, the value under
    the cursor and the hint are read through the game's four methods. An empire with an agreement is left out, of two with
    the same value the first is named as the game does, and a third that is hostile but weaker does not take the lead;
  - forty destroyers and one hunter that joins last: the order the units stand in does not matter;
  - **the screens' part fails alone:** the rule goes on counting, every screen gives the game's own pick and number
    together, and it stays off; switched off as a whole, everything is the game's again;
- **security** (the fourth run; the spy found by security, a hunter 3, a buoy 2 and one infrastructure 4 by name):
  - the spy loses the buoy's 2 where it lost 6, 3 under the factor, and regains stealth where only a scout or a patrol
    plane watches; ships, aircraft and the corvette are found as before. The turn pass, the turns left, the infiltration, the
    owner's warning, the hint, the table, the pin's two rows of two, the selected line and the popup all follow;
  - a factor for security alone: two more hunters take 5.25 where they took 3, and the submarine and the corvette still the best alone;
  - police in the city: 4 in each of its territories on top of the buoy, for the spy and nobody else;
- **thresholds** (the fifth run; every ship 2, the spy 4, the ghosts 2, the corvette 0 by its own line):
  - of the destroyer's 3, the patrol plane's 2 and the buoy's 2 only 1 is left against the submarine, 1.5 under the factor; under the
    patrol plane alone it regains 3, as where nobody watches. The spy loses 1 to the scout, the ghosts 3 (scout 1 + buoy 2), the corvette its 6 as before;
  - for land too, where the game keeps no value per detector: with 0.5 the spy loses the scout's 4.5 and the buoy's 0.5, and 2.5 more to
    an aircraft of 3 on patrol;
  - an old submarine gives away the one with a threshold beside it, whichever stands first; a submarine with a spy goes by the better of each
    value past its own threshold;
  - infrastructure one step at a time, security, the number of units (three destroyers past 2: 1 + 0.5 + 0.25), and forty-three
    old destroyers that take 9.999 from an old submarine and nothing from a modern one;
  - the strike: 3 and 1 are taken from the ghosts, and where the patrol plane's 1 does not get past their 2 the strike and its report are
    anonymous, while a phantom beside them would be seen;
  - the hint follows, the numbers on the screen do not, and only the player's own armies are in its table;
- **hooked, without a file** (a process of its own): the feature is not live, the log says there is no file, the nine
  rewritten methods and the air strike give the control's numbers, nothing is published, and the three widgets' texts are the game's.

Planted faults, 2026-12-30: eighty-one in the patch each failed a named check here (the added ones of the air value, the
infrastructure and the air strike are at the end of this paragraph; the rule returning the regular
value, an inactive district counted, a protecting agreement ignored, a mixed army taking its first or its last
unit's kind, units on air patrol left out, a unit's own line not read, the wrong argument passed as the army, the
table ignoring diplomacy, live without a file, only an army's first unit giving, the detection factor left out, the
first hostile empire taken for the best, the records read from the wrong territory, a failure forgotten or not
switching the feature off, a changed table not said or every publish said, the table made after the game's copy, held
back a frame, not made again after a reset, or made with the screen closed, either of its two hooks acting alone,
missiles aboard keeping their own kind, a squadron on an airfield losing its kind, the names checked before the
definitions are there, each of the two warnings and the infiltration left as the game has it, the naval value
skipped where the regular one is 0, six in the hint under the cursor, and eight in the labels: the popup reading the
request the game has cleared, using what another popup asked, a number for an unknown territory, hostile and own
swapped, no explanation, the pin ignoring the switch or showing a 0, the selected line showing the hostile value; and for air and infrastructure: the
table, a unit, a district or a label using the naval number for the air one, the rule swapping the two, one empire
leading both, the hint without the air value, infrastructure never looked at, only the last step of a family or only
the first family counted, counted for every empire, outside the detection factor, left out of the table or of the
rule, or giving its air value as naval, and a wrong infrastructure name not said; and for the air strike: not looked at, looked at while
the feature is off, paying the detection at the base, the naval value or the higher of both, aircraft found by land looked at too,
missiles judged by their ship's kind, a hidden submarine given away, nothing taken aboard any ship, the whole wing paying for
one or only the first striker, a found squadron striking hidden, every strike seen, the owner not told, the raw number written past
the game's setter, the engine not refreshed, no log line, a strike without detection logged, and a nuclear strike charged), and
thirty-seven in the rules each failed a named unit test. Two of the first thirteen passed the drill's first form: the ship that
gave the naval value was always its army's first unit, and no naval value above 0 stood under a detection factor.
The scout now sails first and the second territory has a destroyer. The second review of the same day found two
faults the drill had passed, because it called the plugin's table instead of the game's round and had no squadron
aboard a ship: a change of the naval value could stay unseen until something else happened in the game, and a land
scout could unmask a submarine through its missiles. In the third review the plant that left the "found next turn"
warning unrewritten passed at first: that pass's own reads decide only where the regular value is 0 and the naval
one is not, and no army stood that close to being found there. The plant that gave an infrastructure's air value as
naval passed at first too: the radar's two steps added up to the listening post's number.

The first run in the game found two faults the drill could not have seen, because it only checked that the
widgets' hooks were applied: the popup showed no naval value at all (the hook read the territory from the request the
game had just cleared), and the pin's number ended in a dot (the text was wider than the circle, and the game cuts
such a text). The popup is now run as the game runs it. What a label DRAWS is still not in the drill: that the pin's
two lines fit was read from the widget's prefab and the label's code, and seen in the game with the naval number alone.

Planted faults for the number of units and for security, 2026-12-31: the earlier ones were planted again on the new code
together with the new ones, 212 in all (134 in the patch, 78 in the rules), each on a copy of the tree. The new ones are in
the counting (only the first army, the sum begun with the weakest, a factor of another value, a buffer that does not grow or
is not emptied), in the pick of the leading empire (an agreement ignored, the last of equals, the game's own pick kept), in
the screens' hook (one read or pick left to the game, a failure that does not reach the screens, or that leaves them half
copied) and in security (each of its three sources, the police of another empire, the texts, the log). The full run caught
207. The five that passed, each caught since on a run of its own:

- the aircraft value using the naval factor: only one unit in the drill gave air where the factors differed. The drill now
  gives naval and air a factor of their own where three planes are on patrol;
- the screens copied again every round after a failure: the drill looked at the round after it and not at the next one;
- the police of any empire counting: the only other empire there has an agreement, so the best hostile value hid it. The
  drill now reads each empire's own value;
- no city looked at when security alone names infrastructure: the drill's file names some for the other values too. A unit
  test now has each value alone;
- the land value taken as counted when another value is: it was planted against the drill, where it changes no number. The
  unit test that was there already catches it.

The 207 were not run again after those checks were added; the checks only add to what a run looks at.

The popup's line of four values was wider than the popup in the game (2026-12-31), which the drill could not know: it reads
what a label says, not how wide that is. The game's prefab gives the popup 360 and each of the two lines a picture of the detection sign
in a margin of 28. The drill's two lines now have that margin and that picture, and it checks that both go
while the values are there, that the label is told its widest and its smallest letter, and that all of it is given back
when the popup has no values or the feature is off. Eighteen more faults were planted there and in the texts, and seven earlier ones again: all caught. The width the
letters really take is still for the eye.

After the fixes of the last review (which aircraft a strike looks at, large values scaled before they are cut to an int, a
failed rewrite that leaves the other mod's patch in place) forty-eight faults were planted on the merged code, eleven of
them new. One passed: a mixed wing aboard a hidden ship judged with the aircraft that air detection cannot find. The drill
now has such a wing, and catches it.

Planted faults for the thresholds and the air strike's yes or no, 2026-12-31: all earlier ones that still apply were planted again on the
new code with the new ones, 308 in all (191 in the patch, 117 in the rules). The first run of 307 caught 301. Of the six, two did not
compile and one crashed the drill; they were written anew and are caught. The other three passed, and each has a check or test
now: a strike without a report that failed quietly, the popup speaking of strikes where nothing gives air detection (its test looked for a
word the new text spells differently), and units found by land *and* security called out of reach. An earlier run of the thresholds' own
had passed three more: a land threshold with the districts or the patrols left out, and the hint for a unit found by security alone. After the
last changes only the faults near them were planted again.

What no check here covers: the rest of an air strike. The drill runs the step that notes whether the squadron is hidden,
and the one in which anti-air starts the report (with what the fire does left out), not the bombs or the diplomacy after them. That those go by
`AirStrike.IsInvisible` (the grievances do; war support for a killed unit does not, the guide says so), and that the report's window and notification go by the note the drill reads, was read in the game's code.

Measured once (2026-12-30, this machine, the drill's own print): one read for a submarine takes about 3
microseconds, one for a spy 0.1, in a territory with two hostile armies of three units, one district, one patrol
unit and a city with four infrastructures; one table for the screen takes about 13, and about 12 in the run
that counts the number of units (twelve empire-and-territory pairs and the hidden armies' kinds; that run's file names less), and 35 in the run with thresholds (2026-12-31). A real map holds more; nothing was
measured in the game.

What is not the game's code, said: the descriptors (the drill's own: a unit's detection and stealth pool, and a
copy of the game's formula for a territory's detection, since the game's data bundles are not loaded), the unit,
district and infrastructure definitions (bare objects with a name, in a database object of the game's own class), the three-tile world,
the map row a squadron is shown by, and five stubs (an entity registering itself with the sandbox, the refresh callback, the invisible status a stealth
change sets (in an air strike only the status itself), the question for that status, answered by "any stealth left", and the formula that turns an
infiltration's detection into experience: it is game data, and the detection it is handed is what is checked). The inactive buoy is made by
setting the status field the plugin reads; that the game's own status tag follows that field is read from the
game's code, not run.

For the report of a strike five of the game's methods are left out: the three that fill it with the fight's units and losses and the two
that show the fight and the way back. None of them touches the note on hidden, read from the code.

The hint runs with the move, the target's territory and the selected army handed to it, and stops before the text is
looked up in the game's language files.

The drill checks the startup instruction patterns and an incompatible patch applied after startup. It runs the
Intelligence screen's widget methods without drawing them and checks that a change is announced before any screen
copies. The forces list's own snapshot is outside the fixture.
