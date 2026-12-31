# Naval and air stealth detection

A detection value of their own for hidden **ships** and one for hidden **aircraft**. In Humankind every hidden army
loses stealth to one and the same detection value, whatever it is: a submarine and a stealth bomber are found by a spy
catcher exactly as fast as by a destroyer. With HAF and one settings file there are three values: **land** (the game's
own stealth detection), **naval** and **air**. The file says which of them finds which units, and which units,
districts and infrastructure give the naval and the air one. A radar station can then give air detection and nothing
else, and it [can see who made an air strike](#an-air-strike).

**Status:** partly seen in the game. The pin and its popup were seen there with the naval value (2026-12-30), before the
air value was added. The rule itself (a submarine or a stealth bomber losing stealth over a few turns, or in an air strike) has not been
seen there. What is known of it comes from the game's own code: the push gate runs the game's
stealth rule, with HAF's hooks applied, on a small world inside the game's real property engine
([Testing](Testing.md#the-naval-stealth-hooks-against-the-games-own-code)). What this page says about an army's own
panel is read from the code, not seen.

Without the file nothing changes: the hooks are in place and the game's own code runs.

## Setting it up

1. Copy [haf_naval_stealth.example.json](https://github.com/sswelm/HumankindAssetFramework/blob/master/docs/haf_naval_stealth.example.json) to
   `<Humankind>/BepInEx/config/haf_naval_stealth.json`.
2. Change it to taste. As it comes it is a starting point for the ENC mod:
   - hidden ships are found by the naval value only. Every ship gives as much naval detection as it gives regular
     detection today, and the Sonar Buoy keeps its 2;
   - hidden aircraft are found by the air value only. Every aircraft gives as much air detection as it gives regular
     detection today, and these have a value of their own: the Mountain Top Radar Station 10 (it has no detection
     at all without the file), both kinds of airfield 1, Anti-Air Defence 2, Anti-Air Guns 1, Missile Destroyers and
     Missile Cruisers 2. Where that counts is told [below](#where-hidden-aircraft-are-looked-at);
   - what changes at once: land units (embarked ones too) and every other district no longer find hidden ships or
     aircraft, ships no longer find aircraft (but for those two), and aircraft no longer find ships. The districts are the
     harbours and military districts that ENC's Computer Modem bonus gives 1 detection.

   The numbers for air are first guesses, not balanced in play. For another mod, put in that mod's own names.
3. Start the game. `BepInEx/LogOutput.log` has one `[NavalStealth]` line about the file, and after it the line
   `hooked 11 detection reads in 9 methods`. For the example the first one reads:
   `[NavalStealth] haf_naval_stealth.json: revealed by - land land, sea naval, air air, 0 unit line(s); own values - naval 0 unit(s), 1 district(s), 0 infrastructure(s), air 4 unit(s), 3 district(s), 0 infrastructure(s); ...`

   | The line about the file says | Meaning |
   |---|---|
   | `revealed by - land ..., sea ..., air ...` | The file is in use, read as shown. |
   | `no haf_naval_stealth.json in BepInEx/config` | No file at that place (a hidden `.txt` ending counts): the game's own rule runs. |
   | `is not used and the game's own stealth rule runs: ...` | A mistake in the file; the rest of the line names the setting. |
   | `NavalStealthDetection is false` | The config switch is off. |
   | `every unit is revealed by the regular detection` | The file asks for nothing the game does not do already. |

The file is read once, when the game starts. A change needs a restart.

## The file

`revealedBy` says which value finds a hidden unit; `navalDetection` and `airDetection` say who gives those two values.
Each has two levels: a **class** (land, sea, air) and a **single** unit, district or infrastructure by name. A line by
name always beats the class.

```json
{
  "revealedBy": {
    "land": "land",
    "sea": "naval",
    "air": "air",
    "units": { "NavalUnit_Era6_Common_StealthCorvettes": ["land", "naval"] }
  },
  "navalDetection": {
    "shareOfRegular": { "land": 0, "sea": 1, "air": 0, "districts": 0 },
    "units":     { "NavalUnit_Era6_Common_Destroyer": 5 },
    "districts": { "Extension_Base_SonarBuoy": 2 }
  },
  "airDetection": {
    "shareOfRegular": { "land": 0, "sea": 0, "air": 1, "districts": 0 },
    "units":     { "LandUnit_Era6_Common_AntiAirDefence": 2 },
    "districts": { "Extension_Base_MountainTopRadarStation": 10 },
    "infrastructure": { "Infrastructure_CellularNetwork": 1 }
  }
}
```

### `revealedBy`: which value finds a hidden unit

| Value | Meaning |
|---|---|
| `"land"` | the game's own stealth detection (vanilla) |
| `"naval"` | naval detection only: the other two do nothing to this unit |
| `"air"` | air detection only |
| a list, such as `["land", "naval"]` | whichever of those is the highest in that territory |

`land`, `sea` and `air` set it for a whole class; `units` sets it for one unit by its definition name. The classes
are the game's own: a land unit carried over water is still a land unit, and a missile counts as air.

An army is as hidden as its least hidden unit. So when the units of one army differ (a submarine sailing with a
surface ship that is found by the land value), the army is found by the highest of their values.

**Aircraft and missiles aboard a ship** are found the way their ship is, whatever their own class or line says. The
game takes away all of a ship's stealth the moment the squadron it carries is found, so stealthy missiles that a
radar can find would give away the submarine that carries them. On an airfield they follow their own class
again.

### `navalDetection` and `airDetection`: who gives them

The two blocks have the same settings. What is said here of naval detection holds for air detection too.

- **`shareOfRegular`** is the class level. It says how much of the *regular* stealth detection a unit or district
  already has also counts as naval detection: `1` is all of it, `0.5` half, `0` none. With `"sea": 1` every ship
  gives as much naval detection as it gives regular detection, with no further line in the file. A bonus the regular
  value gets (veterancy, a technology) carries over.
- **`units`** and **`districts`** are the single level: a fixed value for one name, in place of the share.
  A fixed value does not move with bonuses on that unit's or district's own regular value (veterancy, or a
  technology that gives districts more detection); the empire's detection
  bonus still multiplies the territory's total (below). It also works for a unit with no regular detection at all
  (a patrol plane that only hunts submarines, a radar station that only finds aircraft).
- **`infrastructure`** gives a fixed value for one infrastructure by name. When a city has built it, **every territory
  of that city** gets the value on top. Infrastructure has no share: the game gives it no detection of its own that a
  share could be taken of.
  Several add up, and each built step of a family counts: with 2 on the first step and 3 on the second, a city with
  both gives 5.

A file holding only `{}` is the default: hidden ships are found by the naval value only, which only ships give (as
much as their regular detection); hidden aircraft by the air value only, which only aircraft give, likewise. So with
`{}` districts and land units find neither. (A file with nothing in it at all is a mistake, and is not used.) To leave
aircraft as the game has them, write `"air": "land"` in `revealedBy`.

If the file leaves nothing that gives a value (every share 0, nothing by name), units found by that value alone are
never found. The log warns about that at start-up.

### How a territory's naval and air values are made

The game's own formula for the regular value, with the naval (or air) numbers in it, and infrastructure added:

    (best army + best unit on air patrol + best district + the city's infrastructure) x the empire's detection bonus

- an army's value is its best unit's;
- a district counts only while it is working (not inactive, not damaged), as in the game;
- infrastructure counts for the empire that has the city now: a city that is taken takes it along. A territory that
  belongs to no city has none;
- the detection bonus is the same one the regular value gets (empire, territory and city bonuses).

A hidden army loses, each turn, the highest value among the empires that are hostile to it there. That is the
game's own rule too, including agreements that switch detection off between partners. The naval and the air value are
looked up over the same empires, so the empire with the best naval detection need not be the one with the best land
detection.

### Where hidden aircraft are looked at

Hidden aircraft can be found in two places: once a turn where they are based, and each time they strike.

**Where they are based.** Once a turn the game looks at a squadron in the territory of its airfield, against the
hostile detection there. That is the game's own rule. Anti-air units, missile ships and aircraft on patrol that you
bring into that territory wear the squadron down. Aircraft aboard a ship are found the way the ship is (above), so by
naval detection.

#### An air strike

**Where they strike.** In the unmodded game no detection at the target counts. A squadron that is hidden at its base
makes a hidden strike, and the victim's report says "Anonymous" for who did it, unless anti-air or a patrol fired at
the aircraft (below). With the file, hidden aircraft that the air value finds are
looked at when they strike:

1. The best hostile air detection in the target's territory is taken off the stealth of each participating aircraft
   whose configured detection values include air.
   Hostile is meant as in the rest of the rule: any empire whose detection counts against the striker there.
2. If a squadron has nothing left, it is found, and the strike is **seen**: the victim reads which empire struck, and
   the strike counts against that empire wherever the game holds a known striker to account (a grievance when units are
   hit in peacetime or an alliance, for example, or its standing with an independent people). If it has some left, the
   strike stays hidden.

**It takes more than the aircraft regain.** Between strikes a squadron regains stealth at its base, as always. ENC's
stealth bomber has 25 and regains 5 a turn. Against a radar station of 10 one strike a turn leaves it 15, 10 and 5,
all unseen, and the fourth is seen. Against an air detection of 5 or less it can go on for ever. The best army, the best
aircraft on patrol, the best district and the city's infrastructure add up, so a radar station with anti-air units and
fighters around it finds a bomber sooner than the station alone.

- The strike itself goes on as before. Who can shoot at it, and what it does, never depended on stealth.
- **Anti-air that fires gives the striker's name away, as in the unmodded game.** When an anti-air unit or district or a
  patrol engages the aircraft, the report names their empire even if the strike is hidden; the game then still blames
  nobody for it. So where you have anti-air you know the name already, and what a radar adds there is the blame and the
  found squadron. Missiles are not engaged this way: against them, and where you have no anti-air, the radar is what
  tells you who it was.
- It holds for bombers and missiles, also when they strike into a battle, though a battle's report names the empires in
  it anyway. **Nuclear strikes** are left alone: the game announces them, with the sender, to every empire.
- Aircraft with `"land"` or `"naval"` only are not looked at when they strike.
- **Missiles and aircraft aboard a ship that is hidden itself** lose nothing, and neither does the ship. The game takes
  all stealth from a ship whose squadron is found, and a radar that sees missiles arrive should not show you the
  submarine. The strike is seen when air detection reaches the lowest stealth among the participating aircraft that
  can be found by air detection. The report then names the attacker while the submarine stays hidden. (By the code, the
  missile's launch is drawn at the submarine in the unmodded game too: who is looking at that spot may see it rise.)
  Each strike is judged afresh.

The log has a line for every strike that air detection had a say in:

    [NavalStealth] hidden aircraft strike territory 41: air detection 10 there against 25 stealth - still hidden, 15 left
    [NavalStealth] hidden aircraft strike territory 41: air detection 10 there against 5 stealth - the strike by empire 2 is seen

(Run on the game's own code for the start of a strike, 2026-12-30; not yet seen in the game.)

### Names

A name is the definition's name in the mod's data (for the ENC mod: `NavalUnit_Era6_Common_Destroyer`,
`Extension_Base_SonarBuoy`, `Infrastructure_CellularNetwork`), matched exactly, capitals included. A name that is no
unit, district or infrastructure of the running game is said in the log, once per launch, when the first game session starts:

    [NavalStealth] 1 unit name(s) in haf_naval_stealth.json are not units of this game (no effect): NavalUnit_Typo

(Drilled on the game's own database class holding the drill's few definitions, not yet seen with a real mod's.)

### Mistakes in the file

One mistake switches the **whole file** off, and the log names the setting. The game then runs its own rule, which
is easy to see; a file that was half read would run a rule nobody wrote.

- A name that is no setting: `"revealdBy"`, or `"Sea"` with a capital. Setting names are lower case, exactly as
  shown (`shareOfRegular` has its two capitals). The words `"land"`, `"naval"` and `"air"` may be in any case.
- A wrong value: `"sea": "sonar"`, `"land": "regular"` (the game's own value is called `"land"`), a negative number, a number in quotes (`"5"`).
- A share above 100 or a value above 10000.

Good to know:

- `"comment": "..."` may stand in any object of the file, and is read past.
- A setting written twice counts as its last. A second `revealedBy` block replaces the first; it is not added to it.
- Numbers are read to three decimals.

## What you see

On the Intelligence screen (the detection layer), wherever a territory's detection is shown, the naval value (blue) and
the air value (gold) stand with the game's own:

- the round pin on a territory, on a second line, naval first and then air: your own detection, or the hostile one, as the screen's switch
  says. The game draws a pin only where a territory has a city, an outpost or a village: **open sea has no pin**, for
  any value. Where both are 0 the pin is as the game draws it;
- the pin's popup: the hostile values and yours, zeros too, and under the last heading what the three numbers are:
  where each comes from and which hidden units it finds, made from your settings file;
- the selected territory's line in the forces list, zeros too.

They change together with the game's own number. In the popup and the selected line they are called "Land", "Naval" and
"Air". Those words and the text under them are English in every language.

Two things beside the numbers still speak of the regular value only: the colour of the pin's rim (the empire with
the best regular detection), and the sentence in the popup ("Provided by ...", or "No hostile detection on this
territory", which can then stand beside a naval or air value).

The pin and the popup have been seen in the game with the naval value alone (2026-12-30), not yet with both. The
selected line was checked on the game's own code only.

The look is two lines of the config in `BepInEx/config/` (the plugin's `.cfg`), section `[Stealth]`. `{0}` is the
game's own text, `{1}` the naval value, `{2}` the air value, `\n` a new line; the rest is the game's own text markup, so the symbol, the
word and the colour can be changed without a rebuild:

    NavalStealthPinText = {0}\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>
    NavalStealthLabelText = Land {0}  <c=6EC6FF>Naval {1}</c>  <c=F2C14E>Air {2}</c>

The first is the pin, the second the popup and the selected line. The pin is small: a line that does not fit in the
circle is cut by the game and ends in a dot. The game has no ship or anchor symbol; `[DetectionRange]` and
`[StealthDetection]` are two it does have. An empty value hides both values there (the rule itself is not
affected); for the popup it hides the explanation too.

The numbers a hidden army's own panel shows (stealth lost or gained per turn, turns until it is found) come from the
rule itself, so by the code they are right for every kind.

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
- **The AI** still plans where its hidden ships and aircraft go by the regular value, and does not build a radar
  station for its detection. Its ships and aircraft are found by the naval and air values all the same.
- **The breakdown lines** inside the stealth tooltip (which unit or district the detection comes from) list the
  regular value's sources. By the code, the total beside them is right.
- **The panel in which you order a strike** does not say how much stealth the target's air detection will cost.
- **The preview of what one of your own units would add** to a territory's detection when you move it there counts
  its regular detection only.
- **A bonus to naval or air detection alone** (a technology that improves only radar) cannot be written in the mod's
  data: the two values are not properties the game's data can name. They follow the regular value through
  `shareOfRegular`, or are fixed per name. An infrastructure or district that the technology unlocks can carry the bonus.
- **The game's own descriptions** of a unit, district or infrastructure do not mention what the file gives it.
- **Detection inside a battle** (a unit's detection *range* against camouflaged units) is another rule of the game
  and is untouched.

## How it works

Nothing is added to the game's data or to a save. The naval and air values are computed when they are asked for, from what the
simulation holds at that moment and the file.

The game reads "the best hostile detection in this territory" for a hidden army in eleven places (the turn's stealth
loss, the under-detection test, the turns-left counts, two warnings, infiltration experience). HAF puts a branch in
front of each read. While the feature is not in use the branch falls through to the game's own two instructions.
When it is in use the value comes from HAF: the regular value, the naval one, the air one, or the highest of those that
find the army's units.

An air strike has one more hook, behind the step of the game that notes whether the striking squadron is hidden
(`AirStrike.IncludeAttackerParticipant`). It lowers the units through the game's own setter, refreshes the property
engine and calls the game's own `UpdateStealthStatus`, the same three steps the game takes in its turn. If a game update
changes what this hook needs, strikes go by the game's own rule and the rest of the feature goes on, with one warning in the log.

All or none, for the eleven reads: before anything is patched every one of those methods is checked for exactly the reads expected, and a
game that changed one of them switches the whole feature off with one warning in the log. A game update never gets
half a rule.

The same holds later: if another mod patches one of those methods so that HAF's rewrite no longer fits, the whole
feature switches off for that launch, with one warning (`switched OFF for this launch`).

Cost: while the file is not in use, one extra call per read. In use, a read for a ship or an aircraft walks every hostile army,
patrol unit and district in the territory, and the infrastructure of its city if the file names any: about 3 microseconds in the drill's small territory (measured once,
2026-12-30); nothing was measured in the game. The values for the screen are computed only while it is open or an
army is selected, and only when something happened in the simulation: 10.9 microseconds for the drill's twelve
empire-and-territory pairs.

Adding a real simulation property was tried first, and works: the engine finds properties by name in tables a
plugin can extend. It was dropped because a data asset that *names* a property the engine does not know stops the
game's data compile with an exception, so a mod's data could never have used it without this plugin installed.

The rules and the file's format are in `Patches/NavalStealthRules.cs` (no game types; `Tests/NavalStealthRulesTests.cs`),
the hooks in `Patches/NavalStealthPatch.cs`.
