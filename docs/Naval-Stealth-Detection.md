# Naval, air and security detection

A detection value of their own for hidden **ships**, for hidden **aircraft** and for **spies**. In Humankind every hidden army
loses stealth to one and the same detection value, whatever it is: a submarine and a stealth bomber are found by a spy
catcher exactly as fast as by a destroyer. With HAF and one settings file there are more values, and each finds its own kind:

| Value | Finds, in the example file | Given by, in the example file |
|---|---|---|
| **land** (the game's own stealth detection) | hidden land units | every unit and district, as in the game |
| **naval** | submarines and stealth ships | ships, sonar buoys |
| **air** | stealth aircraft | aircraft, radar stations, airfields, anti-air units, missile ships |
| **security** ([below](#securitydetection-spies-and-police)) | spies, commandos, special forces, partisans | the City Watch, the Police Force, the Secret Police and their like; spies; a little by scouts |

The file says which value finds which units, and which units, districts and infrastructure give the last three. A radar
station can then give air detection and nothing else, and it [can see who made an air strike](#an-air-strike).

**Status:** partly seen in the game. The pin and its popup were seen there with the naval value (2026-12-30), before the
air value was added, and with land, naval and air later that day. Security and the number of units were seen on the same two
screens on 2026-12-31. The rule itself (a submarine or a stealth bomber losing stealth over a few turns, or in an air strike) has not been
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
   - spies (the Spy, the Spy Masters, ENC's Spies and the Evidenzbureau Agents), Commandos, Special Forces and Partisans are
     found by the security value only. City infrastructure gives it: City Watch 1, Police Force 2, Secret Police 3,
     Neighborhood Watch 1, Customs Agency 1; also the American Defense Agency (a district) 3, the Spy 1, Spy Masters and
     Evidenzbureau Agents 2, ENC's Spies 1, and every scout 1 (Scouts, Scout Riders, Armoured Cars, the recon vehicles, helicopter, drone and
     zeppelin, and the Runners, Raiders and Pioneers of three cultures);
   - what changes at once: ordinary armies no longer find any of those seven units, and scouts find them slowly; land units (embarked ones too) and every other district no longer find hidden ships or
     aircraft, ships no longer find aircraft (but for those two), and aircraft no longer find ships. The districts are the
     harbours and military districts that ENC's Computer Modem bonus gives 1 detection;
   - more units detect more, with `diminishingFactor` 0.5 ([below](#unitquantity-do-more-units-detect-more)). That
     holds for land detection too;
   - every detector can fail for a turn, or detect double, 10% each ([below](#criticaldetection-can-a-detector-fail)).

   The numbers for air and security are first guesses, not balanced in play. For another mod, put in that mod's own names.
3. Start the game. `BepInEx/LogOutput.log` has one `[NavalStealth]` line about the file, and after it the line
   `hooked 11 detection reads in 9 methods`. For the example the first one reads:
   `[NavalStealth] haf_naval_stealth.json: revealed by - land land, sea naval, air air, 7 unit line(s); own values - naval 0 unit(s), 1 district(s), 0 infrastructure(s), air 4 unit(s), 3 district(s), 0 infrastructure(s), security 16 unit(s), 1 district(s), 5 infrastructure(s); the rest a share of the regular detection; every further unit counts for this much of the one before it: 0.5; each detector rolls every turn - failure 0.1 (x0), success 0.1 (x2). ...`

   | The line about the file says | Meaning |
   |---|---|
   | `revealed by - land ..., sea ..., air ...` | The file is in use, read as shown. |
   | `no haf_naval_stealth.json in BepInEx/config` | No file at that place (a hidden `.txt` ending counts): the game's own rule runs. |
   | `is not used and the game's own stealth rule runs: ...` | A mistake in the file; the rest of the line names the setting. |
   | `NavalStealthDetection is false` | The config switch is off. |
   | `every unit is revealed by the regular detection` | The file asks for nothing the game does not do already. |

The file is read once, when the game starts. A change needs a restart.

## The file

`revealedBy` says which value finds a hidden unit; `navalDetection`, `airDetection` and `securityDetection` say who gives those values.
Each has two levels: a **class** (land, sea, air) and a **single** unit, district or infrastructure by name. A line by
name always beats the class.

```json
{
  "revealedBy": {
    "land": "land",
    "sea": "naval",
    "air": "air",
    "units": { "NavalUnit_Era6_Common_StealthCorvettes": ["land", "naval"],
               "LandUnit_Era3_Common_SecretAgents": "security" }
  },
  "navalDetection": {
    "shareOfRegular": { "land": 0, "sea": 1, "air": 0, "districts": 0 },
    "units":     { "NavalUnit_Era6_Common_Destroyer": 10 },
    "districts": { "Extension_Base_SonarBuoy": 2 }
  },
  "airDetection": {
    "shareOfRegular": { "land": 0, "sea": 0, "air": 1, "districts": 0 },
    "units":     { "LandUnit_Era6_Common_AntiAirDefence": 2 },
    "districts": { "Extension_Base_MountainTopRadarStation": 10 },
    "infrastructure": { "Infrastructure_CellularNetwork": 1 }
  },
  "securityDetection": {
    "infrastructure": { "Infrastructure_PublicOrder_Family01_02": 2 }
  },
  "unitQuantity": { "diminishingFactor": 0.5 },
  "stealthThreshold": { "sea": 0, "units": { "NavalUnit_Era6_Common_NuclearSubmarines": 5 } },
  "criticalDetection": { "failureChance": 0.1, "failureMultiplier": 0, "successChance": 0.1, "successMultiplier": 2 }
}
```

### `revealedBy`: which value finds a hidden unit

| Value | Meaning |
|---|---|
| `"land"` | the game's own stealth detection (vanilla) |
| `"naval"` | naval detection only: the others do nothing to this unit |
| `"air"` | air detection only |
| `"security"` | security detection only |
| a list, such as `["land", "naval"]` | whichever of those is the highest in that territory |

`land`, `sea` and `air` set it for a whole class; `units` sets it for one unit by its definition name. The classes
are the game's own: a land unit carried over water is still a land unit, and a missile counts as air.

An army is as hidden as its least hidden unit. So when the units of one army differ (a submarine sailing with a
surface ship that is found by the land value), the army is found by the highest of their values.

**Aircraft and missiles aboard a ship** are found the way their ship is, whatever their own class or line says. The
game takes away all of a ship's stealth the moment the squadron it carries is found, so stealthy missiles that a
radar can find would give away the submarine that carries them. On an airfield they follow their own class
again.

### `navalDetection`, `airDetection` and `securityDetection`: who gives them

The blocks have the same settings. What is said here of naval detection holds for the others too.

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
never found. The log warns about that at start-up and names every such value. It also names units whose threshold is as high as
the highest fixed value that could find them, where no share is involved.

### `securityDetection`: spies and police

A spy in a city is not found by the tank battalion next door but by the police. For that there is a fourth value. It is not there
until the file uses it: no class gives it by default, no class is found by it by default, and as long as the file
does not mention it the screens show three values.

- **Who is found by it** is said per unit under `revealedBy.units`: `"LandUnit_Era3_Common_SecretAgents": "security"`. The class
  `land` holds spies and tanks alike, so there is no class for spies.
- **Who gives it** is mostly infrastructure. Its names in the game's data do not say what it is, so here are the likely ones:

| In the game | Name for the file |
|---|---|
| City Watch | `Infrastructure_PublicOrder_Family01_01` |
| Police Force | `Infrastructure_PublicOrder_Family01_02` |
| Secret Police | `Infrastructure_PublicOrder_Family05_01` |
| Neighborhood Watch | `Infrastructure_PublicOrder_Family05B_01` |
| Customs Agency | `Infrastructure_Money_Family05_02` |
| Defense Agency (the American district, under `districts`) | `Extension_Era6_USA` |

- A city's infrastructure adds up and counts in **every territory of the city**. With the example, City Watch and Police Force take 3
  a turn from a spy, and with the Secret Police 6: the Spy of ENC has 12 stealth, the Spy Masters 20.
- **Where there is no police there is no danger.** In an outpost, a territory without a city, or a city without this infrastructure, units found by security
  alone are found only by units that give security. In the example those are spies, and **scouts with 1 each**: an army with a scout in it
  finds commandos (20 stealth) in 20 turns and a Spy (12) in 12, and keeps them from regaining stealth meanwhile. An army without one finds none of them.
  With `unitQuantity` 0.5 more scouts help up to just under 2. To let every army find a unit, write `["land", "security"]` for it: whichever is higher there counts.
- An army with a spy *and* soldiers in it is found by the highest of the values that find its units, as [above](#revealedby-which-value-finds-a-hidden-unit).
- What an agent learns by infiltration is rated by the detection it risks. For a unit found by security that is now the security value.

### `unitQuantity`: do more units detect more?

In the game one unit detects as much as twenty: only the best one counts. With `diminishingFactor` the others count
too, each for less than the one before. The units are sorted by what they give, the strongest first:

    detection = strongest + second x factor + third x factor x factor + ...

| `diminishingFactor` | 1 destroyer (3) | 2 | 3 | 4 | 10 | never more than |
|---|---|---|---|---|---|---|
| `0` (or no `unitQuantity` in the file): the game's rule | 3 | 3 | 3 | 3 | 3 | 3 |
| `0.5`, as in the example | 3 | 4.5 | 5.25 | 5.625 | 5.994 | 6 (twice the strongest) |
| `0.8` | 3 | 5.4 | 7.32 | 8.856 | 13.389 | 15 (five times the strongest) |
| `1`: every unit in full | 3 | 6 | 9 | 12 | 30 | no limit |

- **One number is for all the values, or each has its own:** `"diminishingFactor": { "land": 0.5, "naval": 0.8, "air": 0.5, "security": 0 }`.
  A name you leave out there is 0, the game's rule: with only `"naval": 0.8` the number of ships counts and nothing else changes.
- It holds for land detection too, and for every empire, the AI's units included.
- What counts is every unit, not every army: four destroyers in one army give the same as four armies of one.
- **Two groups are counted apart:** the units of all the empire's armies in the territory, and its aircraft on patrol
  there. The strongest of each group counts in full, and the two are added, as the game does with the best of each.
  An aircraft on patrol counts in the territory of its base and in every territory next to it: that is the game's own rule.
- **Districts** keep the game's rule, the best one alone. Infrastructure adds up as before.
- A unit that gives nothing of a value takes no place in its row: a scout among the destroyers changes nothing for
  the naval value.
- The strongest is found for each value apart, so a unit's naval detection and its land detection each have their own place.

**A blockade.** In ENC a nuclear submarine has 24 stealth and a destroyer gives 3 naval detection. With 0.5, one destroyer
finds it in 8 turns, two in 6 and four in 5: destroyers alone never do it in fewer than 5 (without
[critical rolls](#criticaldetection-can-a-detector-fail), which make it sooner or later). A sonar buoy (2) and
aircraft with a naval value of their own come on top in full. With 0.8, four destroyers need 3 turns and ten need 2. The
game takes the stealth **once a turn, where the submarine stands when the new turn begins**: one that is through the
territory within its own turn has lost nothing there. To close a strait, hold the territories on both sides as well.

### `stealthThreshold`: outdated detectors

What was good enough to find a submarine in the Second World War should not find a nuclear one. A threshold is how much
detection a hidden unit shrugs off. It is taken off **every single detector** (each unit, district and infrastructure)
before anything is added up:

    a detector counts for = its detection - the hidden unit's threshold, and not at all when that is 0 or less

Against a nuclear submarine with a threshold of 5, with `unitQuantity` 0.5:

| Who looks for it | Each counts for | Together |
|---|---|---|
| 1 destroyer of 10 | 5 | 5 |
| 2 destroyers of 10 | 5 | 7.5 |
| 10 destroyers of 5 | nothing | 0 |

- **`land`, `sea` and `air`** set it for a class, **`units`** for one unit by name; a line by name beats the class, also
  when it says 0. Without `stealthThreshold` in the file every threshold is 0, and in the example file they all are.
- One number per hidden unit, for whichever value finds it: naval for a submarine, security for a spy, land too.
- **When no detector has anything left**, nobody is watching as far as that unit goes: it regains its stealth.
- **An army is as easy to find as its easiest unit.** An old submarine gives away the modern one beside it.
- The empire's detection bonus multiplies what is left, so a bonus does not help an outdated detector. A bonus on the detector's
  own detection (veterancy) does.
- Infrastructure is looked at one by one as well: against a threshold of 2, a City Watch of 1 and a Police Force of 2 count for
  nothing, although a city with both gives 3.
- Which hostile empire is best can differ per hidden unit: many old ships lead against an old submarine, a few modern ones against a modern one.
- An **air strike** goes by the threshold of each aircraft in it.

**Raise the detectors first.** In ENC a destroyer gives 3 naval detection and no ship more than 5. With 5 for the nuclear
submarine and nothing else changed, no ship finds it any more, but for one with a bonus on its own detection. Give the modern ships a value of their own under
`navalDetection.units` that is above the threshold.

The numbers on the Intelligence screen are the ones **before** any threshold, because it differs per hidden unit; its popup names the units that
have one. What a hidden army's own panel shows and the hint under the cursor go by what is left.

### `criticalDetection`: can a detector fail?

In the game a detector does the same every turn. With `criticalDetection` each one rolls. As the example has it:

| Roll | Chance | The detector gives | Settings |
|---|---|---|---|
| critical failure | 10% | nothing | `failureChance` 0.1, `failureMultiplier` 0 |
| normal | 80% (what is left) | its detection | |
| critical success | 10% | double | `successChance` 0.1, `successMultiplier` 2 |

- **All four numbers are yours.** The chances go from 0 to 1, together 1 at most. The multipliers go from 0 to 100, with
  decimals (`"failureMultiplier": 0.5` = half). A name you leave out has: chances 0, `failureMultiplier` 0, `successMultiplier` 2.
  With both chances 0, or no `criticalDetection` in the file, nobody rolls: the game's rule.
- **Who rolls:** every unit, every aircraft on patrol and every working district (a radar station or a sonar buoy too), each for
  itself. Infrastructure does not roll: it is the reliable part.
- **When:** once a turn, when the game takes the stealth. One roll holds for everything the detector looks at that turn,
  land, naval, air and security. At an [air strike](#an-air-strike) the detectors roll again, for every strike apart: what
  happened to the first missile of a turn says nothing about the second.
- **The threshold first, then the roll, then the sum.** What is multiplied is what the [threshold](#stealththreshold-outdated-detectors)
  left: an outdated detector has nothing to double. Then, with [`unitQuantity`](#unitquantity-do-more-units-detect-more), the
  units are sorted by what they rolled. If the strongest fails, the next takes its place. So a group covers a failure, and a lone detector does not.
- **A hidden unit that every detector failed to find loses nothing that turn, and regains nothing either:** it is still being looked for.
- **The screens show the values without the roll.** The game's counts of turns ("4 turns left") are therefore no
  promise. Under one detector they are right on average; under several that add up, a hidden unit is found a little sooner (the table below). When a roll changes what a hidden unit loses, `BepInEx/LogOutput.log` says so with the two
  numbers, not whose unit it is or where, for the first two hundred times.
- **Loading a save does not roll again.** The rolls follow from the map, the turn and the detector, like the game's own chance events: a
  loaded save rolls the same, and in multiplayer every player's game does. An air strike rolls by its own number in the game, so after
  loading the same orders in the same order give the same result.

What it does to destroyers of 3 with factor 0.5 and the table above, on average over many turns:

| Destroyers | Without rolls | With rolls, on average | A turn in which all of them fail |
|---|---|---|---|
| 1 | 3 | 3 | 1 in 10 |
| 2 | 4.5 | 4.77 | 1 in 100 |
| 4 | 5.625 | 6.56 | 1 in 10,000 |

More units gain more from it, because one of many that doubles goes to the front of the row. For less of that, lower `successChance`.

### How a territory's added values are made

The game's own formula for the regular value, with the naval (or air, or security) numbers in it, and infrastructure added:

    (armies + aircraft on patrol + best district + the city's infrastructure) x the empire's detection bonus

- armies and aircraft on patrol: the best unit of each, or more with [`unitQuantity`](#unitquantity-do-more-units-detect-more);
- a district counts only while it is working (not inactive, not damaged), as in the game;
- against a unit with a [`stealthThreshold`](#stealththreshold-outdated-detectors) every one of them has that taken off first;
- with [`criticalDetection`](#criticaldetection-can-a-detector-fail) what is left of each unit and district is multiplied by its roll;
- infrastructure counts for the empire that has the city now: a city that is taken takes it along. A territory that
  belongs to no city has none;
- the detection bonus is the same one the regular value gets (empire, territory and city bonuses).

A hidden army loses, each turn, the highest value among the empires that are hostile to it there. That is the
game's own rule too, including agreements that switch detection off between partners. The added values are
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
the aircraft. With the file, hidden aircraft are looked at where they strike:

1. For every participating aircraft whose configured detection values include air, the best hostile air detection in the
   target's territory is looked up, with the aircraft's own [threshold](#stealththreshold-outdated-detectors) taken off each detector.
   Hostile is meant as in the rest of the rule: any empire whose detection counts against the striker there.
2. **Anonymous is a yes or no.** If that finds one of the aircraft, the strike is **seen**: the victim reads which empire struck, and
   the strike counts against that empire wherever the game holds a known striker to account (a grievance when units are
   hit in peacetime or an alliance, for example, or its standing with an independent people). If it finds none, the strike is
   **anonymous**. How much stealth the aircraft have left makes no difference.

With [`criticalDetection`](#criticaldetection-can-a-detector-fail) the detectors at the target roll for the strike. One that fails has
not found the aircraft (as long as `failureMultiplier` is 0): with a single radar station and a failure chance of 10%, one strike in ten that it would have seen stays anonymous.

**Being found also costs stealth.** The detection that found an aircraft is taken off its stealth, as everywhere. A squadron that has
none left is found at its base too, and strikes in the open everywhere until it has regained some. ENC's
stealth bomber has 25 and regains 5 a turn. One strike a turn against a radar station of 10 leaves it 15, 10, 5 and nothing.

**To let a stealth bomber strike unseen where there is a radar**, give it a threshold: with 10 for the bomber, a radar station
of 10 does not find it, and one of 12 does. Without a threshold any air detection above 0 at the target finds it, unless the detectors [fail](#criticaldetection-can-a-detector-fail).

- The strike itself goes on as before. Who can shoot at it, and what it does, never depended on stealth.
- **Anti-air that fires gives no name away.** In the unmodded game, when an anti-air unit or district or a
  patrol engages the aircraft, the report names their empire even if the strike is hidden. With the file the
  report goes by the same yes or no: nobody found them, so it says "Anonymous". For the name, the anti-air
  has to give air detection.
- **Shot down before the bombs fall:** when no aircraft is left the game makes no report at all, seen or not.
- **More strikes on the same place in one turn:** the report window answers for each strike apart. The game's notification and the
  sign on the map show the first one's answer.
- **A killed unit still tells.** The war support that a killed unit (or a shot-down aircraft) moves goes to the real striker, and at peace,
  in an alliance or at war the diplomacy screen's history of the two empires gets a line for it. That is the unmodded game's way for hidden strikes too, and it is left alone.
- It holds for bombers and missiles, also when they strike into a battle, though a battle's report names the empires in
  it anyway. **Nuclear strikes** are left alone: the game announces them, with the sender, to every empire.
- Aircraft without `"air"` in their line are not looked at when they strike: such a strike is anonymous while the squadron is hidden.
- **Missiles and aircraft aboard a ship that is hidden itself** lose nothing, and neither does the ship. The game takes
  all stealth from a ship whose squadron is found, and a radar that sees missiles arrive should not show you the
  submarine. The strike is seen or anonymous like any other; the report can name the attacker while the submarine stays hidden. (By the code, the
  missile's launch is drawn at the submarine in the unmodded game too: who is looking at that spot may see it rise.)

The log has a line for every strike that was seen because of air detection:

    [NavalStealth] hidden aircraft strike territory 41: air detection 10 there - the strike by empire 2 is seen; its stealth goes from 25 to 15

After a critical roll it has both numbers: `air detection 20 there (critical roll, normally 10)`.

(Run on the game's own code for the start of a strike and for the report that anti-air starts, 2026-12-31; not yet seen in the game.)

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
  shown (`shareOfRegular` has its two capitals). The words `"land"`, `"naval"`, `"air"` and `"security"` may be in any case.
- A wrong value: `"sea": "sonar"`, `"land": "regular"` (the game's own value is called `"land"`), a negative number, a number in quotes (`"5"`).
- A share or a multiplier above 100, a value above 10000, a `diminishingFactor` or a chance above 1, or two chances that are more than 1 together.

Good to know:

- `"comment": "..."` may stand in any object of the file, and is read past.
- A setting written twice counts as its last. A second `revealedBy` block replaces the first; it is not added to it.
- Numbers are read to three decimals.

## What you see

On the Intelligence screen (the detection layer), wherever a territory's detection is shown, the naval value (blue) and
the air value (gold) stand with the game's own (light brown), and the security value (violet) while the file uses it:

- the round pin on a territory, on a second line, naval first and then air: your own detection, or the hostile one, as the screen's switch
  says. The game draws a pin only where a territory has a city, an outpost or a village: **open sea has no pin**, for
  any value. Where all of them are 0 the pin is as the game draws it; else the detection sign behind the game's number is left out,
  for room. With security the pin has two rows of two: land and security
  above, naval and air below;
- the pin's popup: the hostile values and yours, zeros too, and under the last heading what the numbers are:
  where each comes from and which hidden units it finds, made from your settings file. Units with a line of their own under
  `revealedBy.units` are named there by the last part of their name in the file ("Special Forces"), eight at most. The two lines of values have no
  detection sign, and get smaller letters when they are too wide for the popup;
- the selected territory's line in the forces list, zeros too.

With [`unitQuantity`](#unitquantity-do-more-units-detect-more) for land, the land value on the screen has the number of units in it too, and the popup
has a line that says so. The screen rounds up, as the game does: 5.25 is shown as 6.
Only the popup's list of the other empires rounds down (the game's own list): there the same 5.25 reads 5.

They change together with the game's own number. In the popup and the selected line they are called "Land", "Naval",
"Air" and "Security". Those words and the text under them are English in every language.

Three things beside the numbers still speak of the land value only: the colour of the pin's rim (the empire with
the best land detection), the tooltip of a map tile where it quotes detection for and against your empire, and the sentence in the popup ("Provided by ...", or "No hostile detection on this
territory", which can then stand beside a naval or air value).

The pin and the popup have been seen in the game with the naval value alone (2026-12-30), and with naval and air later
that day. With security on 2026-12-31: the four numbers fitted in the pin, and the popup's line was too wide. Both are
without the detection sign since, and the line then fitted, with numbers of one digit; the smaller letters for larger
numbers have not been seen. The selected line was checked on the game's own code only.

The look is two lines of the config in `BepInEx/config/` (the plugin's `.cfg`), section `[Stealth]`. `{0}` is the
regular value as the game writes it (without its detection sign), `{1}` the naval value, `{2}` the air value, `{3}` the security value, `\n` a new line; the rest is the game's own text markup, so the symbol, the
word and the colour can be changed without a rebuild:

    NavalStealthPinText = <c=D08F70>{0}</c>\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>
    NavalStealthLabelText = <c=D08F70>Land {0}</c> <c=6EC6FF>Naval {1}</c> <c=F2C14E>Air {2}</c>

While the file uses security detection, those two texts, left as they are, get their fourth value by themselves:

    <c=D08F70>{0}</c>  <c=C9A0FF>{3}</c>\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>
    <c=D08F70>Land {0}</c> <c=6EC6FF>Naval {1}</c> <c=F2C14E>Air {2}</c> <c=C9A0FF>Security {3}</c>

A label text saved by an earlier build, with `Land` in white or with two spaces between the values, is read as today's unless you changed it. So is the pin's, with the first
number in white. A text of your own without `{3}` gets the security value behind it.

The first is the pin, the second the popup and the selected line. The pin is small: a line that does not fit in the
circle is cut by the game and ends in a dot. The game has no ship or anchor symbol; `[DetectionRange]` and
`[StealthDetection]` are two it does have. An empty value hides the added values there (the rule itself is not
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
- **The AI** still plans where its hidden ships and aircraft go by the regular value, without the number of units, and does not build a radar
  station for its detection. Its ships, aircraft and spies are found by the added values all the same, and it does not build police to catch yours.
- **The breakdown lines** inside the stealth tooltip (which unit or district the detection comes from) list the
  regular value's sources, for the empire with the best single units: without what further units add, and before any
  threshold, so they can list a unit that does not count. By the code, the total beside them is right.
  The lines on the map from a selected territory to its best army, patrol and district give those units' own numbers, which add up to less than the pin.
- **The panel in which you order a strike** does not say whether the target's air detection will find the aircraft.
- **A bonus to one added value alone** (a technology that improves only radar) cannot be written in the mod's
  data: they are not properties the game's data can name. They follow the regular value through
  `shareOfRegular`, or are fixed per name. An infrastructure or district that the technology unlocks can carry the bonus.
- **The game's own descriptions** of a unit, district or infrastructure do not mention what the file gives it.
- **Detection inside a battle** (a unit's detection *range* against camouflaged units) is another rule of the game
  and is untouched.

## How it works

Nothing is added to the game's data or to a save. The added values are computed when they are asked for, from what the
simulation holds at that moment and the file.

The game reads "the best hostile detection in this territory" for a hidden army in eleven places (the turn's stealth
loss, the under-detection test, the turns-left counts, two warnings, infiltration experience). HAF puts a branch in
front of each read. While the feature is not in use the branch falls through to the game's own two instructions.
When it is in use the value comes from HAF: the regular value, one of the added ones, or the highest of those that
find the army's units.

With `unitQuantity` the land value is the game's own, which the property engine keeps up, plus what the units behind the
best one add, under the same detection bonus. For the screens HAF makes the game's pick of the best hostile empire again
by that value, and puts pick and value in the four methods that copy the land value for a screen: in all of them or in none. If a game
update changes one of them, every screen shows the game's own empire and number, with a warning in the log; the rule itself does not depend on them.

With `criticalDetection` the two reads by which the game's turn takes the stealth ask for the rolled value, and all the
others for the one without a roll. A roll is worked out from the map's seed, the turn and the detector's own id (for a strike the
strike's id too), in whole numbers. Nothing is kept, so nothing is saved.

An air strike has one more hook, behind the step of the game that notes whether the striking squadron is hidden
(`AirStrike.IncludeAttackerParticipant`). It lowers the units through the game's own setter, refreshes the property
engine and calls the game's own `UpdateStealthStatus`, the same three steps the game takes in its turn. If a game update
changes what this hook needs, strikes go by the game's own rule and the rest of the feature goes on, with one warning in the log.
A second one, behind `AirStrike.Begin`, is for the report that anti-air or a patrol starts by firing: the game does not note there whether the strike is
hidden, and this does. It fails alone too: such a report then names the striker, as in the unmodded game.

All or none, for the eleven reads: before anything is patched every one of those methods is checked for exactly the reads expected, and a
game that changed one of them switches the whole feature off with one warning in the log. A game update never gets
half a rule.

The same holds later: if another mod patches one of those methods so that HAF's rewrite no longer fits, the whole
feature switches off for that launch, with one warning (`switched OFF for this launch`).

Cost: while the file is not in use, one extra call per read. In use, a read for a ship, an aircraft or a spy walks every hostile army,
patrol unit and district in the territory, and the infrastructure of its city if the file names any; with `unitQuantity` a read for
any other hidden army walks the armies and patrol units too, and with a `stealthThreshold` for it the districts as well. The game also asks for armies that cannot hide, whenever it copies them for
the screen: those cost one more look at the army and no walk. The full walk takes about 3 microseconds in the drill's small territory (measured once,
2026-12-30); nothing was measured in the game. The values for the screen are computed only while it is open or an
army is selected, and only when something happened in the simulation: about 12 microseconds for the drill's twelve
empire-and-territory pairs. Every kind of threshold among **your own** hidden armies adds one more look at every territory
where something could find them; other players' armies add nothing. With a factor for land the game's own copies for that screen walk the units once more for each territory.

Adding a real simulation property was tried first, and works: the engine finds properties by name in tables a
plugin can extend. It was dropped because a data asset that *names* a property the engine does not know stops the
game's data compile with an exception, so a mod's data could never have used it without this plugin installed.

The rules and the file's format are in `Patches/NavalStealthRules.cs` (no game types; `Tests/NavalStealthRulesTests.cs`),
the hooks in `Patches/NavalStealthPatch.cs`.
