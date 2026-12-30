# Naval stealth detection

A second detection value that finds hidden **ships**. In Humankind every hidden army loses stealth to one and the same
detection value, whatever it is: a submarine is found by a spy catcher exactly as fast as by a destroyer. With HAF
and one settings file there are two values, the game's own **stealth detection** and **naval stealth detection**,
and the file says which of them finds which units, and who gives the naval one.

**Status:** not yet seen in the game. What is known comes from the game's own code: the push gate runs the game's
stealth rule, with HAF's hooks applied, on a small world inside the game's real property engine
([Testing](Testing.md#the-naval-stealth-hooks-against-the-games-own-code)). The look on the Intelligence screen has
not been seen at all: the three places that show the value are hooked, but no screen was drawn. What this page says
about the screen and about an army's own panel is read from the code, not seen.

Without the file nothing changes: the hooks are in place and the game's own code runs.

## Setting it up

1. Copy [haf_naval_stealth.example.json](https://github.com/sswelm/HumankindAssetFramework/blob/master/docs/haf_naval_stealth.example.json) to
   `<Humankind>/BepInEx/config/haf_naval_stealth.json`.
2. Change it to taste. As it comes it is a starting point for the ENC mod: hidden ships are found by the naval
   value only, every ship gives as much naval detection as it gives regular detection today, and the Sonar Buoy
   keeps its 2. What changes at once: land units (embarked ones too), aircraft and every other district no
   longer find hidden ships. That is the Airfield, and the harbours and military districts that ENC's Computer
   Modem bonus gives 1 detection. Give them a share or a value of their own if they should. For another mod, put in that mod's own
   names.
3. Start the game. `BepInEx/LogOutput.log` has one `[NavalStealth]` line about the file, and after it the line
   `hooked 11 detection reads in 9 methods`. For the example the first one reads:
   `[NavalStealth] haf_naval_stealth.json: revealed by - land regular, sea naval, air regular, 0 unit line(s); naval detection given - 0 unit and 1 district value(s), ...`

   | The line about the file says | Meaning |
   |---|---|
   | `revealed by - land ..., sea ..., air ...` | The file is in use, read as shown. |
   | `no haf_naval_stealth.json in BepInEx/config` | No file at that place (a hidden `.txt` ending counts): the game's own rule runs. |
   | `is not used and the game's own stealth rule runs: ...` | A mistake in the file; the rest of the line names the setting. |
   | `NavalStealthDetection is false` | The config switch is off. |
   | `every unit is revealed by the regular detection` | The file asks for nothing the game does not do already. |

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

**Aircraft and missiles aboard a ship** are found the way their ship is, whatever their own class or line says. The
game takes away all of a ship's stealth the moment the squadron it carries is found, so stealthy missiles that a
land scout can find would give away the submarine that carries them. On an airfield they follow their own class
again.

### `navalDetection`: who gives naval detection

- **`shareOfRegular`** is the class level. It says how much of the *regular* stealth detection a unit or district
  already has also counts as naval detection: `1` is all of it, `0.5` half, `0` none. With `"sea": 1` every ship
  gives as much naval detection as it gives regular detection, with no further line in the file. A bonus the regular
  value gets (veterancy, a technology) carries over.
- **`units`** and **`districts`** are the single level: a fixed naval value for one name, in place of the share.
  A fixed value does not move with bonuses on that unit's or district's own regular value (veterancy, or a
  technology that gives districts more detection); the empire's detection
  bonus still multiplies the territory's total (below). It also works for a unit with no regular detection at all
  (a patrol plane that only hunts submarines).

A file holding only `{}` is the default: hidden ships are found by the naval value only, and only ships give it (as
much as their regular detection). So with `{}` districts, land units and aircraft no longer find hidden ships. (A
file with nothing in it at all is a mistake, and is not used.)

If the file leaves nothing that gives naval detection (every share 0, no value by name), units found by the naval
value alone are never found. The log warns about that at start-up.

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
game is said in the log, once per launch, when the first game session starts:

    [NavalStealth] 1 unit name(s) in haf_naval_stealth.json are not units of this game (no effect): NavalUnit_Typo

(Drilled on the game's own database class holding the drill's few definitions, not yet seen with a real mod's.)

### Mistakes in the file

One mistake switches the **whole file** off, and the log names the setting. The game then runs its own rule, which
is easy to see; a file that was half read would run a rule nobody wrote.

- A name that is no setting: `"revealdBy"`, or `"Sea"` with a capital. Setting names are lower case, exactly as
  shown (`shareOfRegular` has its two capitals). The words `"regular"`, `"naval"` and `"both"` may be in any case.
- A wrong value: `"sea": "sonar"`, a negative number, a number in quotes (`"5"`).
- A share above 100 or a value above 10000.

Good to know:

- `"comment": "..."` may stand in any object of the file, and is read past.
- A setting written twice counts as its last. A second `revealedBy` block replaces the first; it is not added to it.
- Numbers are read to three decimals.

## What you see

On the Intelligence screen (the detection layer), wherever a territory's detection is shown, the naval value stands
with the game's own, in blue by default:

- the round pin on a territory, on a second line: your own detection, or the hostile one, as the screen's switch
  says. The game draws a pin only where a territory has a city, an outpost or a village: **open sea has no pin**, for
  either value. A naval value of 0 is not shown on a pin;
- the pin's popup: both the hostile value and yours, a 0 too, and under the last heading what the two numbers are:
  where each comes from and which hidden units it finds, made from your settings file;
- the selected territory's line in the forces list, a 0 too.

They change together with the game's own number. In the popup and the selected line the regular value is called
"Land" and the second one "Naval". "Land" is only its name: with the default settings it finds hidden aircraft too, as
the popup's text says. Both words and that text are English in every language.

Two things beside the numbers still speak of the regular value only: the colour of the pin's rim (the empire with
the best regular detection), and the sentence in the popup ("Provided by ...", or "No hostile detection on this
territory", which can then stand beside a naval value).

The pin and the popup have been seen in the game (2026-12-30). The selected line was checked on the game's own code only.

The look is two lines of the config in `BepInEx/config/` (the plugin's `.cfg`), section `[Stealth]`. `{0}` is the
game's own text, `{1}` the naval value, `\n` a new line; the rest is the game's own text markup, so the symbol, the
word and the colour can be changed without a rebuild:

    NavalStealthPinText = {0}\n<c=6EC6FF>{1} [StealthDetection]</c>
    NavalStealthLabelText = Land {0}   <c=6EC6FF>Naval {1}</c>

The first is the pin, the second the popup and the selected line. The pin is small: a line that does not fit in the
circle is cut by the game and ends in a dot. The game has no ship or anchor symbol; `[DetectionRange]` and
`[StealthDetection]` are two it does have. An empty value hides the naval value there (the rule itself is not
affected); for the popup it hides the explanation too.

The numbers a hidden army's own panel shows (stealth lost or gained per turn, turns until it is found) come from the
rule itself, so by the code they are right for either kind.

The hint under the cursor when you give a hidden army a move ("... will be discovered in N turns") counts with the
value that finds that army: for a submarine there is no hint where only a scout watches, and there is one where only
sonar does. Its numbers were checked on the game's own code for that hint; the hint itself has not been seen on the screen.

## Turning it off

Delete or rename `haf_naval_stealth.json`, or set `[Stealth] NavalStealthDetection = false` in the plugin's config,
and restart. Nothing is written into a save: a save made with the file loads as a vanilla game without it (the
stealth a unit had lost stays lost; from then on the game's own rule runs).

## Multiplayer

It changes the simulation. Every player needs the same HAF build, the same `haf_naval_stealth.json` and the same
`[Stealth] NavalStealthDetection` setting: a different file, or the switch off on one machine, is a different game.

## Not covered

- **The "stealth activity" warning** a territory's owner gets is decided for one foreign hidden army: the game picks
  the one with the least stealth left before it looks at detection. If that one is a submarine and only land
  detection watches, the owner gets no warning, although a spy in the same territory is being found.
- **The AI** still plans where its hidden ships go by the regular value. Its ships are found by the naval value all
  the same.
- **The breakdown lines** inside the stealth tooltip (which unit or district the detection comes from) list the
  regular value's sources. By the code, the total beside them is right.
- **The preview of what one of your own units would add** to a territory's detection when you move it there counts
  its regular detection only.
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

The same holds later: if another mod patches one of those methods so that HAF's rewrite no longer fits, the whole
feature switches off for that launch, with one warning (`switched OFF for this launch`).

Cost: while the file is not in use, one extra call per read. In use, a read for a ship walks every hostile army,
patrol unit and district in the territory: about 2 microseconds in the drill's small territory (measured once,
2026-12-30); nothing was measured in the game. The values for the screen are computed only while it is open or an
army is selected, and only when something happened in the simulation: 4.8 microseconds for the drill's twelve
empire-and-territory pairs.

Adding a real simulation property was tried first, and works: the engine finds properties by name in tables a
plugin can extend. It was dropped because a data asset that *names* a property the engine does not know stops the
game's data compile with an exception, so a mod's data could never have used it without this plugin installed.

The rules and the file's format are in `Patches/NavalStealthRules.cs` (no game types; `Tests/NavalStealthRulesTests.cs`),
the hooks in `Patches/NavalStealthPatch.cs`.
