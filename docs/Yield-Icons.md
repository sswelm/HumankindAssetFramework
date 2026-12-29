# Yield icons

Restyle the icons the map shows on each tile for food, industry, money, science, influence, faith and stability:
your own pictures in place of the game's flat glyphs, and your own size and colours for the disc behind each icon
and the number beside it. No bake and no Unity project: PNG files in a folder, and a dialog in the game. The same
settings can be made [in the Unity editor](#in-the-unity-editor) without the game running.

> **Status: first run in the game on 2026-12-10**, in one session on one map: the layer was found, a sheet with
> seven pictures from the icon folder was made and bound with the restyle box ticked, and the map drew its yields
> from it without an error in the log. The rows under **Disc and number** were not gone through one by one in that
> session: what each does is still read from the disassembled shader (see [the file](#the-file)). Not looked at
> yet: the settings after a relaunch, and the district placement preview.

## What you get

| | The game | With this |
|---|---|---|
| Icon picture | a flat one-colour glyph per yield | any picture you paint: shaded, several colours |
| Disc behind the icon | dark grey | your colour, radius and border, or none |
| Number beside the icon | dark on a white disc | your size, position and colours |
| A small amount | one icon and the number | that many icons and no number, if you tick it: [small amounts as icons](#small-amounts-as-icons) |
| How the icons stand | flat on the ground | standing, facing the camera, if you tick it: [HAF's own shader](#hafs-own-shader) |
| On a map turned round | facing north: upside down from behind | upright on the screen at any heading, with [free map rotation](Camera-Rotation.md#the-yield-icons) (on by default; not yet seen in the game) |
| Knowing where vanilla is | nothing to compare with | editor percentages where comparable ("118 % of vanilla"), reset controls, and help on every editor setting: [tweak Humankind's own display](#tweak-humankinds-own-display-and-get-back) |

## Use it

1. Start the game and load a game. **Show the yields on the map.** The game loads its full icon sheet only while
   yield icons are drawn; until then HAF has nothing to copy and the dialog says it is waiting.
2. Press **F8**, then **Yield icons**. Tick **Restyle the tile yield icons**. Until you do, nothing of HAF touches
   the game's icons.
3. Move the sliders under **Disc and number**. The map follows at once. A row in grey still has the game's own value;
   **game** at the end of a row puts that value back, and **Game's look** at the bottom does so for every row. Rest
   the mouse on a row's name to read what it does.
4. For your own pictures, press **Export the game's icons**. It writes the game's icons, and the whole sheet as
   `_sheet.png`, to the `game` subfolder of the icon folder, as files to paint over. Save your pictures in the icon
   folder itself (next section) and press **Read the files again**.
5. Press **Save**. The settings go to `BepInEx/config/haf_yield_icons.json` and are read at every launch. Without
   Save, what you changed is gone when the game closes. **Back to saved** drops what you changed since the last Save.

The **Game** line at the top of the dialog says what was found: the layer, how many of its materials are loaded,
and which properties are missing from the shader after a game update. The **Sheet** line says how many of your
pictures are in use and at what size.

## In the Unity editor

**Tools ▸ HAF ▸ Yield Icons** makes the same settings without the game running. It is part of the HAF authoring
package ([Editor tools](Editor-Tools.md#yield-icons--tools--haf--yield-icons)); it needs no bake and nothing of the
Unity project it is opened in.

- **One file, two dialogs.** The window reads and writes the game's own `BepInEx/config/haf_yield_icons.json`, the
  file the game's dialog saves. There is no copy in the Unity project. The game reads the file at launch; in a
  running game, **Back to saved** in F8 ▸ Yield icons takes over what the editor saved.
- **The pictures.** One row a yield, with the picture it will use: your file from the icon folder, the game's own
  icon where you exported it (step 4 above), or nothing to show. **Choose…** copies a PNG into the icon folder under
  the yield's name. That happens at once: the pictures are files of their own, not part of **Save**. In a running
  game press **Read the files again** afterwards.
- **"% of vanilla" beside a value**, wherever the game has one value of its own to compare with: 100 % is as
  Humankind draws it. Single-number rows under **Disc and number** with a positive vanilla value have one
  (an unticked comparable row reads 100 %).
  The two icon sizes are said against the game's own icon **for the same amount**:
  - **Single icon size** is one figure, 132 % at HAF's default: the single icon and the game's icon are both
    drawn in a square the game sizes by the amount, so the figure holds for every amount. It is the icon as
    painted: where the dark rim holds the icon back, the figure stops rising.
  - **Icon size** is a span, "71 to 135 % of vanilla" at HAF's defaults. The game draws a larger icon for a
    larger amount and a cluster icon is the same size on every tile, so it is 71 % of the game's icon for an
    amount of 5 and 135 % of its icon for an amount of 1. Both icon comparisons use the width actually painted,
    rounded to whole pixels on HAF's sheet.
  - The game's icon in both is the one Humankind draws; a changed **Icon size** under **Disc and number** is not
    counted.

  No percentage: positions and colours (more than one number), the number disc's radius (the game sizes it
  itself), spacing, the dark rim, **Up to**, **Stand up** and HAF's number size (nothing of the game's to stand
  beside).
- **Defaults** under the cluster and shader sliders puts all seven back to HAF's starting values and leaves the
  two boxes alone. Under **Disc and number**, unticking a row is its reset, and **Game's look** resets them all.
- **Help on every setting.** Rest the mouse on a name, a box, a button or a part's heading: the help says what the
  setting does, what it runs from and to, where it starts (HAF's own value, or the game's where the game has
  one), and what to expect of it.
- **Three parts that fold**: the pictures, the small amounts with HAF's shader, and the disc and number. Fold the
  pictures away to have the sliders beside their preview.
- **A preview** of the clusters and of the single icon with its number, for the yield and the ground colour you
  pick. Each square is one cell of the sheet the game paints for these settings and pictures, painted here by the
  same code, face on. It answers "do three of my icons read at this size, with this rim, on snow". It does not
  show the map: where a cell lands on a tile, how large it comes out there, and icons standing or lying are the
  game's to show. The number is laid over the single icon where HAF's shader writes it.
- **Disc and number** have no preview: the game's own shader draws them. A row is ticked to set its value and
  unticked to keep the game's. The value beside an unticked row is the game's as read from its files in December
  2026; the game's dialog reads it from the running game.
- **When the other dialog saved in between.** Both dialogs can be open, and neither loses the other's Save.
  Coming back to the editor window after a Save in the game shows the new file. If the window has unsaved changes
  of its own it says so, **Save** asks before writing over the game's Save, and the file it writes over is kept as
  `haf_yield_icons.json.bak`. The game's dialog has no question to ask in the middle of a game: when the editor
  saved since the game's dialog read the file, a **Save** in the game writes over it, keeps the editor's file as
  `.bak` and says so in its **File** line. To take over the editor's file in the game, press **Back to saved**
  there first. There is one `.bak`: a newer one takes the place of an older one.
- **Unsaved changes are not dropped behind your back.** They are still there after the editor compiled scripts
  or entered Play mode, and closing the window with unsaved changes asks.
- **No folder is made where the game's config folder should be.** When that folder is not found the window says
  so, and neither **Save** nor **Choose…** nor **Show** makes one: a folder made here would be saved into as if
  it were the game's. The Model Factory has the field that says where it is. When that field is changed while
  the window has unsaved changes, they still belong to the file they were made for: **Save** asks before writing
  them to the file in the new folder.

What the window holds a value to, what it writes and how it reads a file with a wrong entry are the game's rules
to the letter: `YieldIconRules.cs`, `YieldClusterRules.cs` and `YieldIconFile.cs` are one source, compiled into the
plugin and into the editor package.

### Tweak Humankind's own display, and get back

For when you want the game's own icons, only a little different, and a sure way back.

1. Open **Tools ▸ HAF ▸ Yield Icons**. If the game's config folder is not found, set it in **Tools ▸ HAF ▸
   Model Factory** first. Tick **Restyle the tile yield icons**. Editor changes reach the game only after step 5.
2. Under **Small amounts as icons**, untick **Show an amount of 1 to … as that many icons** if it is ticked:
   every amount keeps the game's one icon and its number. The limit in the label follows the saved **Up to** value.
3. Keep the game's own pictures: the icon folder must hold no PNG of yours. Typing a folder name that does not
   exist into **Icon folder** (for example `none`) is enough.
4. Unfold **Disc and number**. An unticked row shows Humankind's own value; previously saved overrides stay
   ticked. To start from the game's values, press **Game's look**. Tick a row and adjust it. Single-number rows
   with a positive vanilla value show **100 % of vanilla** when unchanged, and a percentage when adjusted.
   Colours, the X/Y position and the automatically sized **Number disc radius** have no percentage.
5. Press **Save**. The game reads the file at launch; in a running game press **Back to saved** in F8 ▸ Yield
   icons.

Resting the mouse on any name, box or button says what the setting does, what it runs from and to, and where it
starts.

In the game, resets affect the map immediately; press **Save** to keep them after a relaunch. In the Unity
editor, resets change only the window: press **Save**, then **Back to saved** in F8 ▸ Yield icons in a running
game, or launch the game. This also applies when unticking **Restyle the tile yield icons** to restore vanilla.

| To put back | Do this | It goes back to |
|---|---|---|
| One value under **Disc and number** | untick its row (in the game's dialog: its **game** button) | Humankind's own value |
| All of **Disc and number** | **Game's look** | Humankind's own values |
| The seven cluster and shader sliders | **Defaults**, in either dialog | HAF's starting values: Humankind draws no clusters, so it has none for them |
| Everything, for now | untick **Restyle the tile yield icons** | Humankind's own display; your settings and pictures are kept for the next time |
| What you changed since the last Save | **Reload** (in the game's dialog: **Back to saved**) | the saved file |

The values shown as Humankind's are the ones read from the game's files in December 2026. The game's own dialog
reads them from the running game, so after a game update that dialog is the authority.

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
- A yield without a file keeps the game's icon. One file is enough to start.
- **Opaque parts are drawn as painted.** The game's own glyphs are one flat colour each; yours need not be.
- **Semi-transparent parts come out darker than painted.** Before the picture, the shader draws the picture's shape
  once more in the disc's colour, and in black where the picture reaches outside the disc. Under an opaque pixel
  that does not show; under a soft edge, a shadow or a glow it does. Keep edges crisp, keep the picture inside the
  disc, and give the disc a colour close to your picture's edge.
- **A picture that brings its own background:** set the disc colour's alpha to 0 and its red, green and blue to the
  colour of your picture's edge. Leave the disc radius as it is: with radius 0 the shape under the picture is black.
- A cell is 128 px in the game's sheet. **Detail 2x** in the dialog builds the sheet at twice the size, 256 px a
  cell. It shows only with the camera close to the ground, where an icon is wider than about 128 px on screen. The
  shader always reads the sheet at its full size, so from higher up 2x is no sharper than 1x.
- A PNG that names neither a yield nor a cell of the sheet is listed in the dialog as not used, with the reason.
  Files that are not `.png` are not looked at.
- In settlement and district views the game draws the yield icons at 70 % brightness. Yours are dimmed the same way.

**Export the game's icons** writes all 32 cells of the sheet under the sheet's own names (`Chevron.png`,
`CloseFat.png`, `FIMS_Food_2048.png`, …), and a file with one of those names in the icon folder replaces that cell.
What the game's code shows about them:

| Cells | Drawn by this layer |
|---|---|
| The seven in the table above | yes, on the map and in the district placement preview |
| `Chevron`, `CloseFat` (the preview's arrow and cross) | their shape only; the colour comes from the material |
| `FIMS_Number0…9_2_2048` | no: the digits come from another texture |
| The others (`FIMS_Food_2048`, `FIMS_NoFood_2048`, …) | not found in use by the map or the preview |

Two names occur twice in the sheet. The second cells are `FIMS_NoFood_2048#2.png` and `FIMS_Science_2048#2.png`.

## Small amounts as icons

Tick **Show an amount of 1 to 5 as that many icons, without a number** and a tile with 3 food shows three food
icons, the way Civilization VI shows its yields. An amount above the limit keeps the game's one icon with its number,
and so does a loss (a negative amount). With [HAF's own shader](#hafs-own-shader) ticked as well, the amounts above
the limit are drawn in the clusters' style too, and all of them can stand up.

> **Status: first seen in the game on 2026-12-10**, in one session on one map. The second layer registered with
> the game's renderer (layer 842, the table of types grown from 14 rows to 56), 267 yields on the map were drawn
> as clusters, and moving **Up to** from 5 to 2 and back sent the tiles again each time (172, 230, 253, 267). No
> error in the log. Not looked at yet: the clusters after an end of turn or a placed district (the check below),
> and after a relaunch. The default sizes are still the ones derived from the shader's arithmetic: move the sliders
> to taste.
>
> **The first thing to check in the game:** tick the box, then end a turn or place a district. The clusters must
> stay, and the number in the **Icons** line must follow. If they turn back into numbers at the first yield update,
> the game's own call is not reaching HAF's hook.

| Setting | In the file | Default | What it does |
|---|---|---|---|
| The tick box | `clusters.enabled` | off | Works only while **Restyle the tile yield icons** is ticked |
| **Up to** | `clusters.max` | 5 | The largest amount drawn as icons, 1 to 5 |
| **Icon size** | `clusters.iconSize` | 0.42 | Width of one icon, as a share of the cluster's own square. The file takes 0.15 to 1; the slider stops at 0.7 |
| **Spacing** | `clusters.spread` | 0.85 | Distance between two neighbours, in icon widths, 0.3 to 1.5. Under 1 they overlap |
| **Dark rim** | `clusters.outline` | 0.02 | A dark line round each icon, as a share of the square, 0 to 0.08. 0 = none |

A value outside its span is held to it, used, and named in the **File** line, as for the looks.

**Defaults**, under the sliders in both dialogs, puts these four and the three of
[HAF's own shader](#hafs-own-shader) back to the values in the Default column. The two tick boxes stay as they
are. They are HAF's values: the game draws no clusters, so it has none for them. (For the game's own disc and
number, a row's own **game** button, or its tick box in the editor, puts the game's value back.)

- **The icons are your pictures and the game's glyphs.** For each yield, the PNG in the icon folder when there is
  one (read from the file, at its own size), else the game's glyph. Change a PNG and press **Read the files
  again**: the clusters are painted anew from the files, whether or not the game has its own sheet loaded.
- **The sliders repaint the clusters when they rest**, about a quarter of a second after the last move: painting
  the sheet takes 20 to 140 ms (measured on Unity's runtime; about 40 ms more while HAF's shader is ticked, for its
  large icons), too long for every frame of a drag.
- **No disc and no number.** The disc and number sliders do not reach the clusters. The dark rim is there so an
  icon reads on bright ground without the disc.
- **Two icons: side by side. Three: two in front, one behind. Four: a square. Five: the five of a die.** Icons that
  would leave their square are drawn closer together.
- **Every cluster has the same square, whatever the amount**, so one icon of a cluster is the same size on every
  tile. Read from the shaders: the square is 1.6 units wide, where the game's own icon picture is 0.50 for an
  amount of 1 and 0.97 at its largest, and a tile is about 6.9 wide. At the default 0.42 one cluster icon is 0.67,
  a third wider than the game's icon for an amount of 1.
  The game spaces a tile's yields at least 1.86 apart, so two squares do not meet.
- **A tile can mix both:** 3 food as three icons beside 8 industry as one icon with its number.
- **While a district is being placed**, the tile under the cursor and the tiles it would work are drawn by the
  game's placement preview, which is not changed: one icon and its numbers. The other tiles on screen keep their
  clusters.
- **The yields must have shown once, unless all seven icons are yours.** The game's glyphs are cut from the game's
  full icon sheet, which the game loads only while yield icons are drawn. Until then the **Icons** line says it is
  waiting. They are cut once and kept.
- In settlement and district views the game dims yield icons to 70 %. The kernel dims by a tile's slot, not by the
  icon's type, so clusters should be dimmed the same way.
- **Switching it off** sends the game's own tiles again at once. HAF's second layer and its longer type table stay
  in the game until the session ends, with nothing sent to them.
- **Expect, once most amounts on screen are clusters:** the game's own layer has nothing to draw and, after 10,000
  frames of that, the game unloads its full icon sheet. The next amount above the limit that comes on screen is
  then drawn from the game's small stand-in for a few frames, where the game alone shows that once a session.

## HAF's own shader

Tick **Draw them with HAF's own shader** under the cluster settings and the icons of HAF's layer are drawn by a
shader of HAF's own in place of the game's. Three things change:

- **The icons can stand up.** **Stand up** at 0 leaves them flat on the ground, as the game draws them. At 1 they
  stand and face the camera, and turn with it when you turn the map. In between they lean back. Flat icons turn
  with a turned map as well, through [free map rotation](Camera-Rotation.md#the-yield-icons). With that switched
  off (`TurnYieldIconsWithMap = false`) the icons at exactly 0 are fixed to the map, facing north, and anywhere
  above 0 they are turned to the camera, so on a turned map the first step off 0 swings them round.
- **A larger amount is drawn in the same style.** An amount above **Up to** becomes one large icon with the number
  written over its lower edge, on HAF's layer, so it stands with the clusters. Without this shader such an amount
  stays the game's own icon, disc and number, flat on the ground.
- **Soft edges are not darkened.** The game's icon program darkens every partly transparent pixel (it multiplies
  an averaged colour by an averaged alpha). HAF's multiplies each sample by its own alpha.

> **Status: first seen in the game on 2026-12-10**, in one session on one map. The plugin loaded the shader from
> its own DLL, the game's renderer drew HAF's layer with it, the icons stood and faced the camera, and the larger
> amounts were one icon with their number: 382 yields on HAF's layer against 267 with the box unticked. The box
> was ticked and unticked five times; each time the sheet was painted at once (74 to 82 ms with the large icons)
> and the tiles sent again. So the game does hand HAF's shader what it hands its own. Not looked at yet: the check
> below (in place at **Stand up** 0), an end of turn, the district placement preview with the shader on, and the
> bottom edge of the screen. Before that session the shader had only been drawn with in a Unity editor, beside the
> game's own: see [how it works](#hafs-own-shader-1).
>
> **The first thing to check in the game:** set **Stand up** to 0, then tick and untick the box while looking at a
> cluster. It must stay where it is and keep its size: at 0 HAF's shader places an icon exactly as the game's does.
> If the clusters vanish or jump while the **Shader** line says "on", an input of the game's renderer is not
> reaching HAF's shader: untick the box and report it with the BepInEx log. Then move **Stand up** to 1 and turn
> the camera. A **Shader** line that says anything but "on" gives the reason, and the game's shader goes on
> drawing the icons.

| Setting | In the file | Default | What it does |
|---|---|---|---|
| The tick box | `clusters.shader` | off | Works only while the cluster box above it is ticked |
| **Stand up** | `clusters.stand` | 1 | 0 = flat on the ground, 1 = facing the camera |
| **Single icon size** | `clusters.bigSize` | 0.8 | Width of a larger amount's one icon, as a share of its square, 0.3 to 1. The game sizes that square by the amount: full from 9 up, 1 % smaller at 6, and with **Up to** at 1 an amount of 2 is three quarters of it |
| **Number size** | `clusters.numberSize` | 0.4 | Height of the digits, as a share of the square, 0.15 to 0.7 |

- **Losses and the district placement preview stay the game's.** A negative amount keeps the game's icon, disc and
  number, flat on the ground. While a district is being placed, so do the tile under the cursor and the tiles it
  would work; the other tiles on screen keep HAF's icons, so the two styles are side by side for that moment.
- **Not seen yet, possible:** the game drops an icon when its middle leaves the view, so a standing icon at the
  bottom edge of the screen may vanish while its top would still show.
- **The digits are HAF's own**, white with the clusters' dark rim, drawn from strokes in code: no font file is
  shipped and the game's digit texture is not used. The disc and number sliders of the game's look do not reach them.
- **Standing icons overlap more with the camera low.** An icon lying on the ground gets shorter on screen as the
  camera comes down; a standing one does not. On a tile with many yields, seen from low down, the icons at the back
  of the ring reach over the ones in front. Lower **Stand up**, **Icon size** or **Single icon size**.
- **A standing icon turns about its own middle**, which stays on the spot the game gave it. It is drawn over
  everything, as the game's icons are, so its lower half is not hidden by the ground.
- **Direct3D 11 only.** The shader is compiled for the graphics interface the game uses under Windows. On any other
  the **Shader** line says so and the game's shader draws the icons.
- **Unticking this box** first sends the larger amounts back to the game's layer and then puts the game's shader
  back on HAF's layer. Unticking the cluster box above it leaves HAF's shader where it is, on a layer that then
  draws nothing; it comes off the next time the clusters are on with this box unticked.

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
  },
  "clusters": {
    "enabled": true,
    "max": 5,
    "iconSize": 0.42,
    "spread": 0.85,
    "outline": 0.02,
    "shader": true,
    "stand": 1,
    "bigSize": 0.8,
    "numberSize": 0.4
  }
}
```

A look that is not in the file keeps the game's own value. An entry that is wrong (a word where a number belongs,
three numbers for a colour) is left out; a number outside what the file may hold is held to the limit and used.
Both are named in the BepInEx log and in the dialog's **File** line, and the rest of the file is used. **Save**
writes only what was understood, so after such a read it first keeps the file as it was as
`haf_yield_icons.json.bak`. It keeps the file the same way when somebody else saved it since the dialog read it
([the editor's window](#in-the-unity-editor), or an edit by hand).

Save finishes writing a temporary file before replacing the settings. A failed write leaves the saved settings and
any earlier backup intact. Unmarked files must be valid UTF-8; invalid encoding is reported instead of silently
changing folder names. UTF-8, UTF-16 and UTF-32 files with a BOM remain readable and are checked strictly too. Saving after a read error
keeps the original bytes in the backup.

| Key | Shader property | The game's value | What it does |
|---|---|---|---|
| `iconSize` | `_IconSize` | 0.076 | Width of the picture, as a share of the sheet. Above 0.125 (one cell) the picture is cut to its middle. The disc does not follow |
| `iconAltitude` | `_IconAltitude` | 0.08 | Moves the picture only; its disc and number stay. A shift along the map, not a lift |
| `discRadius` | `_IconDiscRadius` | 0.048 | In the unit of `iconSize`. Above 0.1 the disc is cut flat left and right. 0 = no disc |
| `discStroke` | `_DiscStroke` | 0.1 | Width of the ring round the disc **and** round the number's disc |
| `discColour` | `_DiscInteriorColor` | 0.196, 0.196, 0.196, 1 | The disc. Its red, green and blue are also drawn under the picture's soft edges, whatever its alpha |
| `discBorderColour` | `_DiscBorderColor` | 0.196, 0.196, 0.196, 0.451 | Colour of that ring, for both discs |
| `numberSize` | `_NumberSize` | 1.2 | Size of the digits. 0 takes them away; their disc stays |
| `numberPosition` | `_NumberPosition` | 2.27, 0.33 | Where the number sits. The icon's middle is 1.5, 1.5 and the icon is 3 wide |
| `numberThickness` | `_NumberThickness` | 0.495 | How heavy the digits are drawn |
| `numberColour` | `_NumberStandardColor` | 0.196, 0.196, 0.196, 0.949 | The digits on the map |
| `numberDiscRadius` | `_NumberDiscRadius` | -1 | Under 0 = sized to the number by the game (about 0.5 to 0.66). Above 0 = this radius; under `discStroke` the disc is gone |
| `numberDiscColour` | `_NumberDiscColor` | 1, 1, 1, 0.824 | The disc behind the digits |

The material carries one more property, `_NumberStroke` (a number outline). No program of the compiled shader reads
it, so it is not offered.

Colours are red, green, blue, alpha from 0 to 1. The values in the third column are the game's on 2026-12-09; the
game's dialog shows what the running game holds. The last column is read from the disassembled shader, not from its
source, and the rows have not been gone through one by one in the game: move the slider and look. The slider ranges are the span in which the
shader draws something sensible; the file may hold any number from -100 to 100.

`[YieldIcons] YieldIconStyle = false` in `BepInEx/config/community.humankind.haf.cfg` switches the whole
feature off: no button, and the icons keep the game's own look.

## What this does not change

- **One place per yield.** A compute shader on the graphics card places exactly one icon for each yield a tile has,
  and sizes it by the amount (it stops growing at about 5). [Small amounts as icons](#small-amounts-as-icons) does
  not change that placement: it gives that one place a picture of several icons. An amount above 5 stays a number.
- **The game's own icons lie flat on the ground.** A picture can be shaded to look raised; it is still drawn flat.
  Only the icons of HAF's layer can stand, with [HAF's own shader](#hafs-own-shader).
- **The number is on for every icon of the game's layer.** The shader draws it whenever the amount is not 0, and
  there is no single switch for it. **Number size** 0 takes the digits away; the white disc behind them goes with
  **Number disc radius** just above 0 (below the border width). The clusters have no number because they are drawn
  by a second layer that has no number pass.
- **The district placement preview uses the same layer and the same seven pictures.** Its icons, the disc, the
  number's size and the number's disc follow your settings. The number of a tile whose amount changes in the
  preview does not: its place and its green or red colour are the preview's own properties.
- **Yield icons in the interface** (the city screen, tooltips) are other pictures. This is the map only.

## How it works

The map's tile yields are drawn through the game's output layer `FeedbacksMeshOutput`, in two passes: the disc and
number, then the icon. Both passes use one material, and the game makes working copies of it.

- Every few frames HAF walks those copies. The first time it meets one it keeps that copy's own values and its own
  sheet. Switched on, it writes your values and binds its own sheet; switched off, it puts back what it kept. The
  game makes a full-detail copy when yields come on screen and destroys it after 10,000 frames without any. A new
  copy is the game's own look until the next walk, 15 frames at most.
- The layer holds a 64 px stand-in of its sheet and loads the full 1024 px one together with that full-detail
  copy. HAF's sheet is a copy of the full one with your pictures written over their cells. It is made once and
  kept while the game drops and reloads its own; it is made again for other pictures, another folder or another
  detail setting.
- The cells are read from the game's own table of the sheet, not from numbers in HAF, so a sheet that is laid out
  differently after a game update is still cut where the game says.
- Transparent pixels of your picture get the colour of the picture beside them, and so do pixels that are nearly
  transparent (alpha under 8 of 255). The game samples the sheet between pixels and multiplies colour by alpha
  afterwards, so black under the transparent part would show as a dark rim.

The rules (the file, which file goes in which cell, the pixel work, when the sheet is made again) are in
`editor/YieldIconRules.cs` and tested in `Tests/YieldIconRulesTests.cs`; reading and saving the file is
`editor/YieldIconFile.cs`. `Patches/YieldIconStyle.cs` is the game side and `Patches/YieldIconWindow.cs` the
game's dialog. The restyle itself uses no Harmony hook.

**Why rules of the plugin are in `editor/`.** The editor's window (`editor/YieldIconEditorWindow.cs`, its pure half
`editor/YieldIconEditorRules.cs`) has to read, limit and write the file exactly as the game does. Unity compiles
nothing outside a package, so the three rule files (`YieldIconRules.cs`, `YieldClusterRules.cs`,
`YieldIconFile.cs`) live in the package and the plugin's project links them: one source, compiled into both.
They are held to C# 9 and to what both sides have; the push compiles them the editor's way
(`tools/editor_compile_check.sh`) and the plugin's. `bash tools/yield_icons_editor_unity_drill.sh` drives the real
window in a temporary Unity project and has the plugin's build read back every file it saves.

### Small amounts as icons

The game packs a tile's seven yields into four numbers: seven slots of an icon type and an amount. A kernel on the
graphics card makes one particle per slot. The slot's **type** picks a row of a table: which layer draws the
particle and which cell of that layer's sheet is its picture. The **amount** sets the particle's size and is the
number the layer's first pass writes.

- **A sheet of clusters.** 35 cells of 256 px, one per yield and amount, each painted with that many copies of the
  yield's icon and its rim. The same sheet holds eight more cells for [HAF's own shader](#hafs-own-shader-1):
  one large icon per yield, and the ten digits.
- **A second layer.** A copy of `FeedbacksMeshOutput` with only its icon pass and with that sheet. It is added to
  the game's renderer through the renderer's own method for adding a layer, which also gives its 42 cells (the
  clusters and the large icons) their places in the game's shared table of cells.
- **42 more types.** HAF replaces the game's type table with a longer one: the game's own rows unchanged, then one
  row per cluster that names the second layer and its cell, then seven for the large icons. Nothing is sent to
  those seven while HAF's shader is off.
- **A recoded copy of the tiles.** One Harmony prefix sits where the game hands its packed tiles to the graphics
  card (`FxComponentFIMS.SetTileEncodedContent`). For a slot whose amount is 1 to the limit it sends the cluster's
  type in place of the yield's. The game's own array is never written: unticking the box sends that array as it is.
  On the largest map (13,200 tiles) the copy and recode take about 0.3 ms a call, measured on Unity's own runtime
  with the call to the graphics card replaced by a stub. The game calls it when yields change and on every cursor
  move while a district or a camp is being placed, not every frame.
- **Room to start with.** A layer starts with room for no particle and grows from a count the game reads back from
  the graphics card a frame later; what does not fit meanwhile is not drawn. HAF's layer starts with the room the
  game's own layer has at that moment.

Before it recodes anything HAF checks that the game's first seven types are the seven yields, each drawn from the
cell of its name. If a game update changed that, the **Icons** line says so and every amount keeps its number.
If the renderer or its atlas manager becomes unavailable, HAF stops recoding and sends the original tiles back.
A failure stays off for that renderer until the box is unticked and ticked; loading another renderer clears the
old failure automatically.
When a removed PNG needs a stock glyph that has not been cached, normal yields are restored while the game's
full sheet loads; clusters resume once the glyphs can be read.

The rules are in `editor/YieldClusterRules.cs` (`Tests/YieldClusterRulesTests.cs`); `Patches/YieldIconClusters.cs`
is the game side. `bash tools/yield_cluster_drill.sh` runs the hook and the table of cells against the installed
game's own assemblies, without launching the game.

### HAF's own shader

A game cannot compile a shader, so this one is compiled beforehand and carried inside the plugin's DLL.

- **The source** is `shaders/HafYieldIcons.shader` and `shaders/HafYieldIcons.hlsl`. The vertex program is the
  game's own (`Amplitude/ParticleRenderFeedback Implementation`, its icon variant), rebuilt from the compiled
  code: it reads a particle from the game's particle texture, puts it back into the world, and spans a quad along
  the two directions the particle carries. For a yield those are fixed along the map, which is why the game's icons
  lie flat. HAF's addition replaces them with the camera's own axes, taken from the camera matrix the game binds
  for the draw (its forward part removed, so a projection that is off its centre does not shear the icon).
- **Every input is bound by name.** The shader declares the names the game sets (`_VisualContent`,
  `_GlobalIndex`, `_AtlasTexCoords`, `_CameraWorldToClipMatrix`, the encoding camera), so the game's renderer
  feeds it as it feeds its own.
- **The bundle** is `Patches/Resources/haf_yield_icons.bundle`, built by a Unity 2021.3 editor (the game's own
  version) with `bash tools/yield_shader_build.sh --write`. A push checks that the bundle was built from the source
  as it is (`tools/check-yield-shader-stamp.sh`).
- **On the material.** HAF's layer draws with a copy the game makes of its own material. HAF puts its shader on
  that copy and keeps the game's to put back. The game's own layer and its materials are never given it.
- **The larger amounts.** With the shader on, the recode sends an amount above the limit to HAF's layer as well:
  seven more types, one per yield, each a cell with that yield's one large icon. The amount stays in the slot and
  the shader writes it. A cluster's slot carries 900 in place of an amount, whichever shader draws: HAF's writes
  nothing over an amount of 900 or more, and the game's icon program reads only "not 0".
- **The number** is written from ten digit pictures in one more cell of the sheet. The shader is given each
  digit's place.

`bash tools/yield_shader_build.sh` builds the shader and draws with it in a temporary Unity project, without the
game running (45 rows, about half a minute; seven are the icons turned with a turned map, see
[Camera-Rotation](Camera-Rotation.md#the-yield-icons)). Its exact variant (HAF's additions compiled out) must draw what the
game's own shader draws, read from the installed game's bundle, from the same made-up particles: not one of
196,608 pixels differs by one step, in three camera views, with a narrower icon window, and for particles a yield
never is (other depth steps, the placement preview's wider quad, directions of their own). The first run of that
comparison found a real error in the port, two swapped terms in how a particle's direction is unpacked, which laid
every flat icon on its edge. The other rows cover flat, standing and half way, a camera matrix with its rows the
other way up, a projection off its centre, the number (its digits, their order and their shape), the plugin's own
sheet, the plugin's own loader, and the plugin's own code putting the shader on the game's material and taking it
off.

## When something is wrong

| You see | Look at |
|---|---|
| No **Yield icons** button in the F8 window | `[YieldIcons] YieldIconStyle` is `false` in the config file |
| **Game:** "no game loaded" | Load a game; the layer exists only then |
| **Game:** "the layer … is not loaded yet" for more than a few seconds | The BepInEx log's `[YieldIcons]` lines; the layer's name may have changed in a game update |
| **Game:** "… not on the game's shader" and the names of properties | A game update renamed them; their rows are grey and do nothing |
| **Sheet:** "waiting for the game's full sheet" | Show the yields on the map; the game loads the sheet only then |
| **Export** wrote nothing: "only a … stand-in" | The same: show the yields, then export again |
| The sliders are grey | No game is loaded; the game's own values are read from a loaded game |
| A picture is listed under "not used" | The reason is on the same line |
| A dark rim round your icon | A soft edge over the disc's colour: see [the pictures](#the-pictures) |
| The icons are the game's again for a moment | The game made a new copy of its material; HAF writes it again within 15 frames |
| **Icons:** "waiting for the game's full icon sheet" | Show the yields on the map; the clusters are painted from that sheet |
| **Icons:** "off with the restyle" | Tick **Restyle the tile yield icons** at the top; the clusters work only with it |
| **Icons:** "… (a game update?) … Every amount keeps its number" | The game's yield renderer is not laid out as HAF knows it. The line and the BepInEx log's `[YieldIcons] clusters:` lines name what; untick and tick the box to try again |
| **Icons:** "the recode hook is not in place" | The plugin's start-up lines in the BepInEx log name a hook that patched nothing: a game update moved `SetTileEncodedContent` |
| **Icons:** "its place in the game's renderer does not hold" | HAF's layer or table was replaced four times in 30 seconds and HAF stopped trying. The `[YieldIcons]` log lines show each time |
| Small amounts still show a number | The **Icons** line says why. "on: … (0 on the whole map now)" means the game has sent no tile with an amount in range, or shows no yields now |
| The clusters appear and turn back into numbers at the next yield update | The game's own call does not reach HAF's hook: see the first check in [small amounts as icons](#small-amounts-as-icons). Report it with the BepInEx log |
| The cluster icons are too small, too large or too far apart | **Icon size**, **Spacing** and **Dark rim**: the map follows when the slider rests |
| **Shader:** "not in use: it is built for Direct3D 11 …" | The game runs on another graphics interface; the game's shader draws the icons |
| **Shader:** "not in use: it is not in this build of the plugin" | The DLL was built without `Patches/Resources/haf_yield_icons.bundle` |
| **Shader:** "not in use: the game's material did not take HAF's shader" | Report it with the BepInEx log; the game's shader draws the icons meanwhile |
| Standing icons hide one another | The camera is low: see [HAF's own shader](#hafs-own-shader) |
| A changed PNG does not show in the clusters | Press **Read the files again**. A file the **Icons** line calls "not readable" is replaced by the game's glyph |
