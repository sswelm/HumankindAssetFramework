# Naval stealth detection

A second detection value that finds hidden **ships**. In Humankind every hidden army loses stealth to one and the same
detection value, whatever it is: a submarine is found by a spy catcher exactly as fast as by a destroyer. With HAF
and one settings file there are two values, the game's own **stealth detection** and **naval stealth detection**,
and the file says which of them finds which units, and who gives the naval one.

**Status:** not yet seen in the game. What is known comes from the game's own code: the push gate runs the game's
stealth rule, with HAF's hooks applied, on a small world inside the game's real property engine
([Testing](Testing.md#the-naval-stealth-hooks-against-the-games-own-code)). The look on the Intelligence screen has
not been seen at all: the three places that show the value are hooked, but no screen was drawn.

Without the file nothing changes: the hooks are in place and the game's own code runs.

## Setting it up

1. Copy [haf_naval_stealth.example.json](https://github.com/sswelm/HumankindAssetFramework/blob/master/docs/haf_naval_stealth.example.json) to
   `<Humankind>/BepInEx/config/haf_naval_stealth.json`.
2. Change it to taste. As it comes it is a starting point for the ENC mod that keeps today's numbers: every ship
   gives as much naval detection as it gives regular detection, the Sonar Buoy keeps its 2, and hidden ships are
   found by the naval value only. For another mod, put in that mod's own names.
3. Start the game. `BepInEx/LogOutput.log` says what was read:
   `[NavalStealth] haf_naval_stealth.json: revealed by - land regular, sea naval, air regular, 2 unit line(s); ...`

The file is read once, when the game starts. A change needs a restart.

## The file

Both halves have two levels: a **class** (land, sea, air) and a **single unit** by name. A unit's own line always
beats its class.

```json
{
  "revealedBy": {
    "land": "regular",
    "sea": "naval",
    "air": "regular",
    "units": { "NavalUnit_Era6_Common_StealthCorvettes": "regular" }
  },
  "navalDetection": {
    "shareOfRegular": { "land": 0, "sea": 1, "air": 0, "districts": 0 },
    "units":     { "NavalUnit_Era6_Common_Destroyer": 5 },
    "districts": { "Extension_Base_SonarBuoy": 2 }
  }
}
```

### `revealedBy`: which value finds a hidden unit

| Value | Meaning |
|---|---|
| `"regular"` | the game's own stealth detection (vanilla) |
| `"naval"` | naval stealth detection only: the regular value does nothing to this unit |
| `"both"` | whichever of the two is higher in that territory |

`land`, `sea` and `air` set it for a whole class; `units` sets it for one unit by its definition name. The classes
are the game's own: a land unit carried over water is still a land unit, and a missile counts as air.

An army is as hidden as its least hidden unit. So when the units of one army differ (a submarine sailing with a
surface ship that is found by the regular value), the army is treated as `"both"`.

### `navalDetection`: who gives naval detection

- **`shareOfRegular`** is the class level. It says how much of the *regular* stealth detection a unit or district
  already has also counts as naval detection: `1` is all of it, `0.5` half, `0` none. With `"sea": 1` every ship
  gives as much naval detection as it gives regular detection, with no further line in the file. A bonus the regular
  value gets (veterancy, a technology) carries over.
- **`units`** and **`districts`** are the single level: a fixed naval value for one name, in place of the share.
  A fixed value does not move with bonuses on the regular value. It also works for a unit with no regular detection
  at all (a patrol plane that only hunts submarines).

A file with nothing in it (`{}`) is the default: ships are found by the naval value, and ships give it (as much as
their regular detection). Everything else is as in the game.

### How a territory's naval value is made

The game's own formula for the regular value, with the naval numbers in it:

    (best army + best unit on air patrol + best district) x the empire's detection bonus

- an army's value is its best unit's;
- a district counts only while it is working (not inactive, not damaged), as in the game;
- the detection bonus is the same one the regular value gets (empire, territory and city bonuses).

A hidden army loses, each turn, the highest value among the empires that are hostile to it there. That is the
game's own rule too, including agreements that switch detection off between partners. The naval value is looked up
over the same empires, so the empire with the best naval detection need not be the one with the best regular
detection.

### Names

A name is the definition's name in the mod's data (for the ENC mod: `NavalUnit_Era6_Common_Destroyer`,
`Extension_Base_SonarBuoy`), matched exactly, capitals included. A name that is no unit or district of the running
game is said in the log, once, when the first game session computes its values:

    [NavalStealth] 1 unit name(s) in haf_naval_stealth.json are not units of this game (no effect): NavalUnit_Typo

(That check reads the game's database of definitions, which the push gate's drill does not load: it has not run
yet. Until it has been seen once, judge a name by its effect in the game.)

A misspelt *setting* (`"revealdBy"`) is named in the log at start-up and read past. A wrong *value* (`"sea":
"sonar"`, a negative number) switches the whole file off and the log says which line: a rule that silently ignored
the line you just wrote would be worse.

## What you see

On the Intelligence screen (the detection layer), wherever a territory's detection is shown, the naval value stands
behind the game's own, in blue by default:

- the round pin on each territory: your own detection, or the hostile one, as the screen's switch says;
- the pin's tooltip: both the hostile value and yours;
- the selected territory's line in the forces list.

It is shown only where it is above 0. The values on the screen follow the simulation at most twice a second.

The look is one line of the config, `[Stealth] NavalStealthPinFormat` in `BepInEx/config/` (the plugin's `.cfg`).
`{0}` is the game's own text, `{1}` the naval value; the rest is the game's own text markup, so the symbol and the
colour can be changed without a rebuild:

    NavalStealthPinFormat = {0}  <c=6EC6FF>{1}[DetectionRange]</c>

The game has no ship or anchor symbol; `[DetectionRange]` and `[StealthDetection]` are two it does have. An empty
value hides the naval value on the screen (the rule itself is not affected).

The numbers a hidden army's own panel shows (stealth lost or gained per turn, turns until it is found) come from the
rule itself and are right for either kind.

## Turning it off

Delete or rename `haf_naval_stealth.json`, or set `[Stealth] NavalStealthDetection = false` in the plugin's config,
and restart. Nothing is written into a save: a save made with the file loads as a vanilla game without it (the
stealth a unit had lost stays lost; from then on the game's own rule runs).

## Multiplayer

It changes the simulation. Every player needs the same HAF build and the same `haf_naval_stealth.json`: a different
file is a different game.

## Not covered

- **The AI** still plans where its hidden ships go by the regular value. Its ships are found by the naval value all
  the same.
- **The hint under the cursor** when you give a hidden army a move ("will be discovered in N turns") still quotes the
  regular value. The army's own panel and the Intelligence screen's preview are right.
- **The breakdown lines** inside the stealth tooltip (which unit or district the detection comes from) list the
  regular value's sources. The total beside them is right.
- **A bonus to naval detection alone** (a technology that improves only sonar) cannot be written in the mod's data:
  the naval value is not a property the game's data can name. It follows the regular value through
  `shareOfRegular`, or is fixed per name.
- **Detection inside a battle** (a unit's detection *range* against camouflaged units) is another rule of the game
  and is untouched.

## How it works

Nothing is added to the game's data or to a save. The naval value is computed when it is asked for, from what the
simulation holds at that moment and the file.

The game reads "the best hostile detection in this territory" for a hidden army in eleven places (the turn's stealth
loss, the under-detection test, the turns-left counts, two warnings, infiltration experience). HAF puts a branch in
front of each read. While the feature is not in use the branch falls through to the game's own two instructions.
When it is in use the value comes from HAF: the regular value, the naval one, or the higher, by the army's units.

All or none: before anything is patched every one of those methods is checked for exactly the reads expected, and a
game that changed one of them switches the whole feature off with one warning in the log. A game update never gets
half a rule.

Adding a real simulation property was tried first, and works: the engine finds properties by name in tables a
plugin can extend. It was dropped because a data asset that *names* a property the engine does not know stops the
game's data compile with an exception, so a mod's data could never have used it without this plugin installed.

The rules and the file's format are in `Patches/NavalStealthRules.cs` (no game types; `Tests/NavalStealthRulesTests.cs`),
the hooks in `Patches/NavalStealthPatch.cs`.
