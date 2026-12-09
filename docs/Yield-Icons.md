# Yield icons

Restyle the icons the map shows on each tile for food, industry, money, science, influence, faith and stability:
your own pictures in place of the game's flat glyphs, and your own size and colours for the disc behind each icon
and the number beside it. No bake and no Unity project: PNG files in a folder, and a dialog in the game.

> **Status (2026-12-09): built from the game's files, not yet seen in the game.** The layer, the sheet, the
> material properties and what the shader does with them were read from the game's code, bundles and disassembled
> shaders. The pixel work is tested. Whether the pictures and values show on the map as intended has to be seen in
> the game; this note goes when that is done. The dialog reports each step, so a step that fails says so.

## What you get

| | The game | With this |
|---|---|---|
| Icon picture | a flat one-colour glyph per yield | any picture you paint: shaded, several colours |
| Disc behind the icon | dark grey | your colour, radius and border, or none |
| Number beside the icon | dark on a white disc | your size, position and colours, or hidden |
| How many icons a tile shows | one per yield | one per yield (unchanged) |

Showing "three wheat" as three icons, the way Civilization VI does, is not part of this. The game draws one icon per
yield from a shader on the graphics card; see [what this does not change](#what-this-does-not-change).

## Use it

1. Start the game and load a game. Press **F8**, then **Yield icons**.
2. Tick **Restyle the tile yield icons**. Until you do, nothing of HAF touches the game's icons.
3. Move the sliders under **Disc and number**. The map follows at once. A row in grey still has the game's own value;
   **game** at the end of a row puts that value back.
4. For your own pictures, press **Export the game's icons**. It writes the game's icons to the `game` subfolder of
   the icon folder, as files to paint over. Save your pictures in the icon folder itself (next section) and press
   **Read the files again**.
5. Press **Save**. The settings go to `BepInEx/config/haf_yield_icons.json` and are read at every launch. Without
   Save, what you changed is gone when the game closes. **Back to saved** drops what you changed since the last Save.

The **Game** line at the top of the dialog says what was found: the layer, how many of its materials are loaded,
and whether a property is missing from the shader after a game update. The **Sheet** line says how many of your
pictures are in use and at what size.

## The pictures

The icon folder is `BepInEx/config/haf_yield_icons` unless the file names another (`iconFolder`).

| File | Yield |
|---|---|
| `Food.png` | Food |
| `Industry.png` | Industry |
| `Money.png` | Money |
| `Science.png` | Science |
| `Influence.png` | Influence |
| `Faith.png` | Faith |
| `PublicOrder.png` | Stability |

- **PNG, square, 128 px or larger**, with a transparent background. A larger picture is reduced to the cell by
  averaging; a smaller one is enlarged with its pixels as squares.
- A cell is 128 px in the game's sheet. **Detail 2x** in the dialog builds the sheet at twice the size, 256 px a
  cell, for pictures with fine detail.
- A yield without a file keeps the game's icon. One file is enough to start.
- The colour of your picture is used as painted. The game's own glyphs are one flat colour each; yours need not be.
- The disc behind the icon is not part of the picture. It is drawn by the shader: set **Disc radius** to 0 or its
  colour's alpha to 0 when your picture brings its own background.
- A file that names no yield is listed in the dialog as not used, with the reason. It is never used in silence.

The game's sheet holds more than the seven yields: the pictures of the district placement preview, an arrow and a
cross. **Export the game's icons** writes all of them under the sheet's own names (`Chevron.png`, `CloseFat.png`,
`FIMS_Food_2048.png`, …). A file with one of those names in the icon folder replaces that cell too. Two cells of
the sheet share one name; the second is `FIMS_NoFood_2048#2.png`.

## The file

`BepInEx/config/haf_yield_icons.json`, written by **Save**. It can be edited by hand and shipped with a mod.

```json
{
  "enabled": true,
  "sheetScale": 1,
  "iconFolder": "",
  "look": {
    "iconSize": 0.09,
    "discColour": [0.1, 0.1, 0.1, 0.8],
    "numberPosition": [2.27, 0.33]
  }
}
```

A look that is not in the file keeps the game's own value. An entry that is wrong (a word where a number belongs,
three numbers for a colour) is left out and named in the BepInEx log and in the dialog; the rest of the file is used.

| Key | Shader property | The game's value |
|---|---|---|
| `iconSize` | `_IconSize` | 0.076 |
| `iconAltitude` | `_IconAltitude` | 0.08 |
| `discRadius` | `_IconDiscRadius` | 0.048 |
| `discStroke` | `_DiscStroke` | 0.1 |
| `discColour` | `_DiscInteriorColor` | 0.196, 0.196, 0.196, 1 |
| `discBorderColour` | `_DiscBorderColor` | 0.196, 0.196, 0.196, 0.451 |
| `numberSize` | `_NumberSize` | 1.2 |
| `numberPosition` | `_NumberPosition` | 2.27, 0.33 |
| `numberThickness` | `_NumberThickness` | 0.495 |
| `numberStroke` | `_NumberStroke` | 0.2 |
| `numberColour` | `_NumberStandardColor` | 0.196, 0.196, 0.196, 0.949 |
| `numberDiscRadius` | `_NumberDiscRadius` | -1 |
| `numberDiscColour` | `_NumberDiscColor` | 1, 1, 1, 0.824 |

Colours are red, green, blue, alpha from 0 to 1. The values in the last column are the game's on 2026-12-09; the
dialog shows what the running game holds. The slider ranges are a working span round those values. The shader's
source is not available, so what each number does at its extremes is found by moving the slider.

`[YieldIcons] YieldIconStyle = false` in `BepInEx/config/community.humankind.haf.cfg` switches the whole
feature off: no button, and the icons are never touched.

## What this does not change

- **One icon per yield.** A compute shader on the graphics card places exactly one icon for each yield a tile has,
  and sizes it by the amount (it stops growing at about 5). Several icons for one yield need a change of that
  placement, which this page's feature does not make.
- **The icons lie flat on the ground.** A picture can be shaded to look raised; it is still drawn flat.
- **The number is on for every icon or for none.** The shader draws it whenever the amount is not 0.
- **The district placement preview uses the same layer.** Its icons, disc and numbers follow your settings as well.
  A hidden number is hidden there too, and the preview's "+2" is a number.
- **Yield icons in the interface** (the city screen, tooltips) are other pictures. This is the map only.

## How it works

The map's tile yields are drawn through the game's output layer `FeedbacksMeshOutput`, in two passes: the disc and
number, then the icon. Both passes use one material, and the game makes working copies of it.

- Every few frames HAF walks those copies. The first time it meets one it keeps that copy's own values and its own
  sheet. Switched on, it writes your values and binds its own sheet; switched off, it puts back what it kept. The
  game rebuilds the copies when textures stream in or the detail setting changes, and a rebuilt copy is the game's
  own look until the next walk, 15 frames at most.
- HAF's sheet is a copy of the game's with your pictures written over their cells. The cells are read from the
  game's own table of the sheet, not from numbers in HAF, so a sheet that is laid out differently after a game
  update is still cut where the game says. It gets smaller levels (mipmaps) when the game's sheet has them, so the
  icons do not shimmer from high above the map.
- Transparent pixels of your picture get the colour of the picture beside them, and so do pixels that are nearly
  transparent (alpha under 8 of 255). The game samples the sheet between pixels and multiplies colour by alpha
  afterwards, so black under the transparent part would show as a dark rim.

The rules (the file, which file goes in which cell, the pixel work) are in `Patches/YieldIconRules.cs` and tested
in `Tests/YieldIconRulesTests.cs`. `Patches/YieldIconStyle.cs` is the game side and `Patches/YieldIconWindow.cs`
the dialog. No Harmony hook is involved.

## When something is wrong

| You see | Look at |
|---|---|
| No **Yield icons** button in the F8 window | `[YieldIcons] YieldIconStyle` is `false` in the config file |
| **Game:** "no game loaded" | Load a game; the layer exists only then |
| **Game:** "the layer … is not loaded yet" for more than a few seconds | The BepInEx log's `[YieldIcons]` lines; the layer's name may have changed in a game update |
| **Game:** "… look properties are not on the shader" | A game update renamed a property; those sliders do nothing |
| **Sheet:** "waiting for the game's full sheet" | The game is still loading the sheet; after 20 seconds the low-detail one is used |
| A picture is listed under "not used" | The reason is on the same line: the name, or the file is not a PNG |
| A dark rim round your icon | The picture's edge is semi-transparent (alpha 8 or more) and painted dark; give the edge the icon's colour |
| The icons are the game's again for a moment | The game rebuilt its materials; HAF writes them again within 15 frames |
