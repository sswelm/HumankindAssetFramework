using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace HumankindAssetFramework
{
    // THE EMPIRE TINT TEST (F8 window): one question, asked in the game.
    //
    //   "If an injected model's part-id texture names a palette row, its colour mask is full, and that row of the
    //    unit's palette says FIRST EMPIRE - does the model take the owner's first colour?"
    //
    // The rule being checked is written out in EmpireTintRules.cs; it was read from the game's shader and has never
    // been seen working on an injected model. If the answer is yes, a baked per-texel part-id map and mask can colour
    // a ship's flag by its owner; if no, the F8 status lines and the log say how far the test got.
    //
    // While the switch is ON, for every injected model (and its hand prop):
    //   * `_PartId`      <- a 1x1 whose alpha names the chosen row (off again: the texture that names no row, below)
    //   * `_ColorMask`   <- a 1x1 that is full red: the row's FIRST column, nothing of its second
    //   * `_UseColorMask` <- 1 (remembered and put back)
    //   * the palette texture's pixel for (the unit's own palette, the chosen row, first column) <- "first empire,
    //     white swatch". Written into the game's texture, NOT into the pawn definition: nothing an asset holds
    //     changes, and the old pixel is put back when the switch goes off, the row changes or the session ends.
    // The whole model is multiplied by the colour. That is the point of a test and not how the feature would look.
    //
    // NO PALETTE ROW IS THE STANDING STATE (2026-12-13, the brown SailFrigate). Most vanilla unit materials have the
    // palette tint switched ON (1,905 of the units bundle's materials hold `_UseColorMask` 1; ships and land vehicles
    // alike) and point at one of 165 shared part-id textures. The Privateers host's is `Unit_Body_ID`: alpha 16 on
    // EVERY texel, palette row 2, "body" - the row on which the shader takes the pawn's SKIN colour. HAF left that
    // texture in place and bound a full white mask, so the whole injected model was multiplied by a skin tone: a
    // light brown over hull and sails alike. So with the test off, every painted material gets a part-id texture
    // that names no row (alpha 0): the model shows what the bake produced. The slider's lowest stop is the same
    // state, kept for comparing. What a host material held is logged once, where it is replaced (ApplyTintBindings).
    //
    // The switch is not saved: it is off at every game start.
    internal static partial class UniversalInject
    {
        internal static bool TintTestOn { get; private set; }
        internal static int TintTestRow { get; private set; } = EmpireTintRules.DefaultRow;

        static bool tintEverOn;                                  // false = the F8 test was never switched on in this process (the no-row part-id is bound and held either way)
        static UnityEngine.Texture2D _tintPartId, _tintMask;     // the two 1x1 test textures of the CURRENT row; a new pair per change, like the neutral-map sliders
        static UnityEngine.Texture2D _noRowPartId;               // "names no palette row": what every injected model carries while the test is off. NOT a test texture: it is meant to stay
        static UnityEngine.Texture2D _flagPartId;                // names the FLAG row: what a model with a baked flag mask carries while the test is off. Not a test texture either
        static UnityEngine.Texture2D tintPaletteTex;             // the palette texture the saved pixels belong to
        static bool flagPalettePending = true;                   // a flag definition's palette pixel is not written yet (palette not loaded, or just restored): look every tick until it is
        static int flagPaletteTick;
        static FieldInfo tintManagerField; static bool tintManagerLooked;

        sealed class TintSavedMaterial { public UnityEngine.Material material; public float useColorMask; public bool hasUse; public string held; }

        [ProcessLived("instance ids of the 1x1 textures the tint test made: how a material still holding one is recognised after the switch went off")]
        static readonly HashSet<int> tintOwnTextures = new HashSet<int>();
        [SessionScoped] static readonly Dictionary<int, TintSavedMaterial> tintSavedMaterials = new Dictionary<int, TintSavedMaterial>();   // material instance id -> what it held before the test
        [SessionScoped] static readonly List<object> tintDefinitions = new List<object>();                                                    // the pawn definitions our models were injected into (lock on it)
        [SessionScoped] static readonly List<object> tintFlagDefinitions = new List<object>();                                                // those of them whose model carries a baked flag mask (lock on tintDefinitions)
        [SessionScoped] static readonly Dictionary<long, UnityEngine.Color32> tintSavedPixels = new Dictionary<long, UnityEngine.Color32>();   // (y << 32 | x) -> the palette pixel before the test; restored BEFORE the registry clears it
        [ProcessLived("the F8 status lines of the tint test, rebuilt by its tick")]
        static readonly List<string> tintStatus = new List<string>();

        internal static IEnumerable<string> TintTestLines() => tintStatus;

        // The neutral mask, or the test's while it is on. The drift check and both paint sites read THIS, so the test's
        // mask is not "taken back" every five frames by the neutralisation.
        static UnityEngine.Texture2D ExpectedColorMask => ExpectedColorMaskFor(null);

        // FLAGS IN THE OWNER'S COLOUR (the Model Factory box; editor/EmpireFlagBake.cs writes the mask). A model with a
        // baked flag mask is the one exception to "no palette row": its part-id names the flag row everywhere, its
        // colour mask is the baked mask (red = flag texel), `_UseColorMask` is 1, and its definition's palette pixel
        // for that row is held at "first empire". Only the mask's texels are tinted; every other texel has weight 0.
        // `flagMask` is null for every other model and for hand props.
        static UnityEngine.Texture2D ExpectedColorMaskFor(UnityEngine.Texture2D flagMask) => TintTestOn ? _tintMask : flagMask != null ? flagMask : _cmask;

        static UnityEngine.Texture2D FlagPartId()
        {
            if (_flagPartId == null) { _flagPartId = TintSolid(0, 0, 0, EmpireTintRules.PartIdAlpha(EmpireTintRules.FlagRow), false); _flagPartId.name = "HAF_FlagPaletteRow"; }
            return _flagPartId;
        }

        // The part-id a painted material carries while the test is off.
        static UnityEngine.Texture2D StandingPartId(UnityEngine.Texture2D flagMask) => flagMask != null ? FlagPartId() : NoRowPartId();

        static UnityEngine.Texture2D TintSolid(byte r, byte g, byte b, byte a, bool testTexture)
        {
            // Linear, no mipmaps, RGBA32: the bytes written are the bytes sampled. The part-id alpha is a NUMBER.
            var t = new UnityEngine.Texture2D(1, 1, UnityEngine.TextureFormat.RGBA32, false, true);
            t.SetPixels32(new[] { new UnityEngine.Color32(r, g, b, a) });
            t.Apply(false);
            if (testTexture) tintOwnTextures.Add(t.GetInstanceID());
            return t;
        }

        static bool IsTintTexture(UnityEngine.Texture t) => t != null && tintOwnTextures.Contains(t.GetInstanceID());

        // The part-id texture that names no palette row: alpha 0, so the shader's tint block skips the texel whatever
        // the mask and `_UseColorMask` say. One for the process; never destroyed (a material may still hold it).
        static UnityEngine.Texture2D NoRowPartId()
        {
            if (_noRowPartId == null) { _noRowPartId = TintSolid(0, 0, 0, 0, false); _noRowPartId.name = "HAF_NoPaletteRow"; }
            return _noRowPartId;
        }

        internal static void SetTintTest(bool on, int row)
        {
            row = EmpireTintRules.ClampRow(row);
            if (on == TintTestOn && row == TintTestRow) return;
            RestoreTintPalette();   // the pixels of the row we are leaving go back first
            flagPalettePending = true;   // that took the flag models' pixels back too: they are held again on the next tick
            bool wasOn = TintTestOn;
            TintTestOn = on; TintTestRow = row;
            if (!on) RestoreTintMaterials();   // a layer can leave the texture tick's reach before OFF
            tintStatus.Clear();
            if (on)
            {
                tintEverOn = true;
                // New textures per change (never an edit in place): the drift check then sees another object and
                // repaints with SetTexture, the only change the pawn pipeline was seen to notice (2026-09-06).
                _tintPartId = TintSolid(0, 0, 0, EmpireTintRules.PartIdAlpha(row), true);
                _tintMask = TintSolid(255, 0, 0, 255, true);
                tintStatus.Add("  waiting: no injected model has been reached yet (none registered, or no game loaded)");   // stands until the first tick rebuilds the lines
            }
            if (!on && !wasOn) return;   // the row was moved with the switch off: nothing happened yet
            Plugin.Log.LogInfo(on
                ? $"[TintTest] ON: row {row} ({EmpireTintRules.RowName(row)}), part-id alpha {EmpireTintRules.PartIdAlpha(row)}, mask red 255"
                : "[TintTest] OFF: materials and palette pixels go back to what they held");
        }

        // The addon Load hook tells us which definitions our models were injected into: their palettes are the rows
        // to write. Called AFTER the swap, so a matched unit that fell back to its vanilla look is not touched.
        static void NoteTintDefinition(object def, bool carriesFlagMask = false)
        {
            if (def == null) return;
            lock (tintDefinitions)
            {
                if (!tintDefinitions.Contains(def)) tintDefinitions.Add(def);
                if (carriesFlagMask && !tintFlagDefinitions.Contains(def)) { tintFlagDefinitions.Add(def); flagPalettePending = true; }
            }
        }

        // Which of the palette bindings is not as expected? null = all as expected. Off: the part-id names no row.
        static string TintDrift(UnityEngine.Material mat, UnityEngine.Texture2D flagMask = null)
        {
            if (!mat.HasProperty("_PartId")) return null;
            var cur = mat.GetTexture("_PartId");
            if (TintTestOn)
            {
                if (!ReferenceEquals(cur, _tintPartId)) return "_PartId";
                if (mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") < 0.5f) return "_UseColorMask";
                return null;
            }
            if (!ReferenceEquals(cur, StandingPartId(flagMask))) return "_PartId";   // the host's own (first paint, or the game put it back), or a test texture left behind
            if (flagMask != null && mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") < 0.5f) return "_UseColorMask";   // a flag needs the tint switched on
            return null;
        }

        // Is this drift the test's own doing (the box was ticked, cleared or its row moved)? Then it is not "the game
        // took a binding back", and the repaint counters that watch for an every-frame rebinder must not count it.
        // While the test is on, a real rebind of the colour mask by the game is not counted either.
        static bool TintOwnsDrift(UnityEngine.Material mat, string drift)
        {
            if (!tintEverOn) return false;   // the test was never on: a part-id that is not ours is the GAME's doing, and counts
            if (drift == "_UseColorMask") return true;
            if (drift == "_PartId") return TintTestOn || IsTintTexture(mat.GetTexture("_PartId"));
            return drift == "_ColorMask" && (TintTestOn || IsTintTexture(mat.GetTexture("_ColorMask")));
        }

        // Called by both paint sites right after the colour mask is bound.
        static void ApplyTintBindings(UnityEngine.Material mat, UnityEngine.Texture2D flagMask = null)
        {
            if (!mat.HasProperty("_PartId")) return;
            int id = mat.GetInstanceID();
            var cur = mat.GetTexture("_PartId");
            tintSavedMaterials.TryGetValue(id, out var saved);
            if (saved != null && !ReferenceEquals(saved.material, mat)) saved = null;
            var step = EmpireTintRules.MaterialDecision(TintTestOn, IsTintTexture(cur));
            if (step == EmpireTintRules.MaterialStep.Standing)
            {
                if (saved != null)
                {
                    RestoreTintMaterial(saved);   // _UseColorMask may still be ours even when _PartId was reset
                    tintSavedMaterials.Remove(id);
                }
                var standing = StandingPartId(flagMask);
                var held = mat.GetTexture("_PartId");
                if (!ReferenceEquals(held, standing))
                {
                    // What the HOST had on it, once per material and texture: the evidence of what was colouring our
                    // models (a part-id texture with `_UseColorMask` 1), kept in the log now that it is taken off.
                    if (held != null && !IsTintTexture(held) && !ReferenceEquals(held, _noRowPartId) && !ReferenceEquals(held, _flagPartId))
                        Plugin.LogOnceInfo("hostpalette:" + mat.name + ":" + held.name,
                            $"[Uni] host palette: material '{mat.name}' held part-id texture '{held.name}'" +
                            (mat.HasProperty("_UseColorMask") ? $", _UseColorMask {mat.GetFloat("_UseColorMask"):0.##}" : ", no _UseColorMask property") +
                            (flagMask != null ? " - replaced by one that names the flag's palette row" : " - replaced by one that names no palette row"));
                    mat.SetTexture("_PartId", standing);
                }
                if (flagMask != null && mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") != 1f) mat.SetFloat("_UseColorMask", 1f);
                return;
            }
            if (saved != null && saved.hasUse && mat.GetFloat("_UseColorMask") != 1f)
                saved.useColorMask = mat.GetFloat("_UseColorMask");
            if (step == EmpireTintRules.MaterialStep.RememberAndBind && saved == null)
            {
                bool hasUse = mat.HasProperty("_UseColorMask");
                string held = $"{mat.name}: held _PartId '{(cur != null ? cur.name : "none")}', " + (hasUse ? $"_UseColorMask {mat.GetFloat("_UseColorMask"):0.##}" : "no _UseColorMask property");
                tintSavedMaterials[id] = new TintSavedMaterial { material = mat, hasUse = hasUse, useColorMask = hasUse ? mat.GetFloat("_UseColorMask") : 0f, held = held };
                Plugin.LogOnceInfo("tinttest:held:" + held, "[TintTest] before the test, material " + held);
            }
            mat.SetTexture("_PartId", _tintPartId);
            if (mat.HasProperty("_UseColorMask")) mat.SetFloat("_UseColorMask", 1f);
        }

        static void RestoreTintMaterial(TintSavedMaterial saved)
        {
            var mat = saved.material;
            if (!mat) return;
            if (IsTintTexture(mat.GetTexture("_PartId"))) mat.SetTexture("_PartId", NoRowPartId());   // never the host's own: that is what browned the ships
            // Restore bindings independently, leaving any newer values written by the game alone.
            if (saved.hasUse && mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") == 1f)
                mat.SetFloat("_UseColorMask", saved.useColorMask);
            if (IsTintTexture(mat.GetTexture("_ColorMask"))) mat.SetTexture("_ColorMask", _cmask);
        }

        static void RestoreTintMaterials()
        {
            foreach (var saved in tintSavedMaterials.Values)
                try { RestoreTintMaterial(saved); }
                catch (Exception ex) { Plugin.Log.LogWarning("[TintTest] material restore: " + ex.Message); }
            tintSavedMaterials.Clear();
        }

        // Main-thread re-arm, before the registry discards backups or the old layers are destroyed.
        static void ResetTintTest()
        {
            RestoreTintPalette();
            TintTestOn = false;
            RestoreTintMaterials();
            tintPaletteTex = null;
            flagPalettePending = true;   // the next session's flag definitions start unwritten
            tintStatus.Clear();
        }

        // The game's palette texture, without asking for the manager: its public Instance getter LOADS the asset when
        // it is not there yet, so the static field behind it is read instead (null until the game made it).
        static UnityEngine.Texture2D TintPaletteTexture()
        {
            if (!tintManagerLooked)
            {
                tintManagerLooked = true;
                var t = GameBinding.CharacterPaletteManagerAsset;
                tintManagerField = t != null ? AccessTools.Field(t, "instance") : null;
                if (tintManagerField == null)
                    Plugin.LogOnceWarning("tinttest:nomanager", "[TintTest] the game's CharacterPaletteManagerAsset could not be read (a game update?): the palette row cannot be set.");
            }
            var mgr = tintManagerField?.GetValue(null) as UnityEngine.Object;
            return mgr ? GetMember(mgr, "PaletteTexture") as UnityEngine.Texture2D : null;
        }

        // One definition's palette pixel for `row`, held at "first empire". Returns what happened, for the F8 lines;
        // `waiting` = not written and worth another look soon (the palette loads with the definition's first pawn).
        static string HoldPalettePixel(UnityEngine.Texture2D tex, object def, int row, ref bool dirty, out bool waiting)
        {
            waiting = true;
            var pal = GetMember(def, "characterPalette");
            if (pal == null) return "its palette could not be read";
            if (!MemberBool(pal, "Loaded", false)) return "palette not loaded yet (no pawn of it was shown)";
            if (!(GetMember(pal, "PixelIndex") is UnityEngine.Vector2Int at)) return "its place in the palette texture could not be read";
            waiting = false;
            if (!EmpireTintRules.PalettePixel(at.x, at.y, row, false, tex.width, tex.height, out int x, out int y))
                return $"palette at ({at.x},{at.y}): row {row} would be pixel ({x},{y}), OUTSIDE the texture - not written. This unit will read BLACK on this row: move the slider down";
            UnityEngine.Color32 cur = tex.GetPixel(x, y);
            long key = ((long)y << 32) | (uint)x;
            if (EmpireTintRules.PixelNeedsWrite(cur.r, cur.g, cur.b, cur.a))
            {
                tintSavedPixels[key] = cur;   // first time, or the game rewrote it since: what it holds NOW is what goes back
                tex.SetPixel(x, y, new UnityEngine.Color32(EmpireTintRules.FirstEmpireR, EmpireTintRules.FirstEmpireG, EmpireTintRules.FirstEmpireB, EmpireTintRules.FirstEmpireA));
                dirty = true;
            }
            string line = $"palette at ({at.x},{at.y}): pixel ({x},{y}) set to first empire";
            return tintSavedPixels.TryGetValue(key, out var was)
                ? line + $" (was {EmpireTintRules.ModeName(was.a)}, swatch {was.r},{was.g},{was.b})"
                : line + " (it already was)";
        }

        // The flag models' palette pixels, with the test off. Nothing in the game was found to rewrite a loaded palette,
        // so once every flag definition is written this looks again only every 60th tick (300 frames); while one is
        // still waiting for its palette, every tick.
        static void HoldFlagPalette()
        {
            if (tintFlagDefinitions.Count == 0) return;
            if (!flagPalettePending && (++flagPaletteTick % 60) != 0) return;
            UnityEngine.Texture2D tex = null; bool dirty = false;
            try
            {
                tex = TintPaletteTexture();
                if (!tex) { tex = null; return; }   // no game loaded yet: still pending
                if (!ReferenceEquals(tex, tintPaletteTex)) { RestoreTintPalette(); tintPaletteTex = tex; }
                bool pending = false;
                lock (tintDefinitions)
                    foreach (var def in tintFlagDefinitions)
                    {
                        if (!(def as UnityEngine.Object)) continue;
                        HoldPalettePixel(tex, def, EmpireTintRules.FlagRow, ref dirty, out bool waiting);
                        if (waiting) pending = true;
                    }
                flagPalettePending = pending;
            }
            catch (Exception ex) { Plugin.LogOnceWarning("flagtint:palette:" + ex.GetType().Name, "[FlagTint] palette step: " + ex); }
            finally
            {
                if (dirty && tex) { try { tex.Apply(false); } catch (Exception ex) { Plugin.LogOnceWarning("flagtint:apply", "[FlagTint] palette upload: " + ex.Message); } }
            }
        }

        // Every 5th frame while the test is on (TickTexture): hold the palette pixel of each of our definitions at
        // "first empire", and rebuild the F8 status. Nothing in the game was found to rewrite a loaded palette, so
        // the hold is a net, not a fight: a pixel that is found changed is remembered again and written again.
        static void TintPaletteTick()
        {
            if (!TintTestOn) { HoldFlagPalette(); return; }
            tintStatus.Clear();
            UnityEngine.Texture2D tex = null; bool dirty = false;
            try
            {
                int row = TintTestRow;
                // What the materials held when the test first bound them. A material painted before the box was ticked
                // already carries HAF's no-row part-id; what the HOST had on it is in the log (`[Uni] host palette`).
                int heldShown = 0; string lastHeld = null;
                foreach (var m in tintSavedMaterials.Values)
                {
                    if (m.held == lastHeld) continue;   // LOD copies of one material follow each other
                    lastHeld = m.held;
                    if (heldShown < 3) { tintStatus.Add("  before the test, " + m.held); heldShown++; }
                }
                tintStatus.Add($"  {tintSavedMaterials.Count} material(s) given the test textures since this session began (one the game made again counts again)");
                if (row == EmpireTintRules.NoRow)
                {
                    tintStatus.Add("  no row named: the models show their own texture with no palette colour at all - the same as the box cleared.");
                    return;
                }
                tex = TintPaletteTexture();
                if (!tex) { tex = null; tintStatus.Add("  palette texture: not there yet (no game loaded)"); return; }
                if (!ReferenceEquals(tex, tintPaletteTex)) { RestoreTintPalette(); tintPaletteTex = tex; }
                tintStatus.Add($"  palette texture {tex.width}x{tex.height}");
                int shown = 0, more = 0;
                lock (tintDefinitions)
                {
                    if (tintDefinitions.Count == 0) tintStatus.Add("  no injected unit's definition has loaded yet");
                    foreach (var def in tintDefinitions)
                    {
                        var uo = def as UnityEngine.Object;
                        if (!uo) continue;
                        string line = HoldPalettePixel(tex, def, row, ref dirty, out _);
                        if (shown < 6) { tintStatus.Add($"  {uo.name}: {line}"); shown++; } else more++;
                    }
                }
                if (more > 0) tintStatus.Add($"  ... and {more} more definition(s)");
            }
            catch (Exception ex)
            {
                tintStatus.Add("  the palette step failed: " + ex.Message);
                Plugin.LogOnceWarning("tinttest:tick:" + ex.GetType().Name, "[TintTest] palette step: " + ex);
            }
            finally
            {
                // Also after a throw mid-loop: a pixel set on the CPU copy and never uploaded would read as "already
                // ours" on every later tick and never reach the shader.
                if (dirty && tex) { try { tex.Apply(false); } catch (Exception ex) { Plugin.LogOnceWarning("tinttest:apply", "[TintTest] palette upload: " + ex.Message); } }
            }
        }

        // Put back every palette pixel the test wrote - but only one that still holds the test's value: a pixel the
        // game has rewritten since is the game's.
        static void RestoreTintPalette()
        {
            try
            {
                var tex = tintPaletteTex;
                if (tex && tintSavedPixels.Count > 0)
                {
                    int put = 0;
                    foreach (var kv in tintSavedPixels)
                    {
                        int x = (int)(kv.Key & 0xFFFFFFFFL), y = (int)(kv.Key >> 32);
                        if (x >= tex.width || y >= tex.height) continue;
                        UnityEngine.Color32 cur = tex.GetPixel(x, y);
                        if (!EmpireTintRules.PixelGoesBack(cur.r, cur.g, cur.b, cur.a)) continue;
                        tex.SetPixel(x, y, kv.Value); put++;
                    }
                    if (put > 0) tex.Apply(false);
                    Plugin.Diag($"[TintTest] palette: {put} of {tintSavedPixels.Count} pixel(s) put back");
                }
            }
            catch (Exception ex) { Plugin.Log.LogWarning("[TintTest] palette restore: " + ex.Message); }
            tintSavedPixels.Clear();
        }
    }
}
