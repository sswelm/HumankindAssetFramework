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
    //   * `_PartId`      <- a 1x1 whose alpha names the chosen row (the HOST's texture is remembered and put back)
    //   * `_ColorMask`   <- a 1x1 that is full red: the row's FIRST column, nothing of its second
    //   * `_UseColorMask` <- 1 (remembered and put back)
    //   * the palette texture's pixel for (the unit's own palette, the chosen row, first column) <- "first empire,
    //     white swatch". Written into the game's texture, NOT into the pawn definition: nothing an asset holds
    //     changes, and the old pixel is put back when the switch goes off, the row changes or the session ends.
    // The whole model is multiplied by the colour. That is the point of a test and not how the feature would look.
    //
    // The slider's lowest stop names NO row: the model's own texture with no palette colour at all. Today HAF leaves
    // the HOST's part-id texture on an injected model, sampled with our UVs, so "switch off" (today's look) against
    // "no row" shows whether the host's palette is colouring our models now - the open question of 2026-09-06.
    //
    // The switch is not saved: it is off at every game start.
    internal static partial class UniversalInject
    {
        internal static bool TintTestOn { get; private set; }
        internal static int TintTestRow { get; private set; } = EmpireTintRules.DefaultRow;

        static bool tintEverOn;                                  // false = the test was never switched on in this process: every tint path returns at once
        static UnityEngine.Texture2D _tintPartId, _tintMask;     // the two 1x1 test textures of the CURRENT row; a new pair per change, like the neutral-map sliders
        static UnityEngine.Texture2D _tintNoRowFallback;         // "names no row", for a material we have no record of. NOT a test texture: it is meant to stay
        static UnityEngine.Texture2D tintPaletteTex;             // the palette texture the saved pixels belong to
        static FieldInfo tintManagerField; static bool tintManagerLooked;

        sealed class TintSavedMaterial { public UnityEngine.Material material; public UnityEngine.Texture partId; public float useColorMask; public bool hasUse; public string held; }

        [ProcessLived("instance ids of the 1x1 textures the tint test made: how a material still holding one is recognised after the switch went off")]
        static readonly HashSet<int> tintOwnTextures = new HashSet<int>();
        [SessionScoped] static readonly Dictionary<int, TintSavedMaterial> tintSavedMaterials = new Dictionary<int, TintSavedMaterial>();   // material instance id -> what it held before the test
        [SessionScoped] static readonly List<object> tintDefinitions = new List<object>();                                                    // the pawn definitions our models were injected into (lock on it)
        [SessionScoped] static readonly Dictionary<long, UnityEngine.Color32> tintSavedPixels = new Dictionary<long, UnityEngine.Color32>();   // (y << 32 | x) -> the palette pixel before the test; restored BEFORE the registry clears it
        [ProcessLived("the F8 status lines of the tint test, rebuilt by its tick")]
        static readonly List<string> tintStatus = new List<string>();

        internal static IEnumerable<string> TintTestLines() => tintStatus;

        // The neutral mask, or the test's while it is on. The drift check and both paint sites read THIS, so the test's
        // mask is not "taken back" every five frames by the neutralisation.
        static UnityEngine.Texture2D ExpectedColorMask => TintTestOn ? _tintMask : _cmask;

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

        internal static void SetTintTest(bool on, int row)
        {
            row = EmpireTintRules.ClampRow(row);
            if (on == TintTestOn && row == TintTestRow) return;
            RestoreTintPalette();   // the pixels of the row we are leaving go back first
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
        static void NoteTintDefinition(object def)
        {
            if (def == null) return;
            lock (tintDefinitions) { if (!tintDefinitions.Contains(def)) tintDefinitions.Add(def); }
        }

        // Which of the test's bindings is not as expected? null = all as expected (always, when the test was never on).
        static string TintDrift(UnityEngine.Material mat)
        {
            if (!tintEverOn || !mat.HasProperty("_PartId")) return null;
            var cur = mat.GetTexture("_PartId");
            if (TintTestOn)
            {
                if (!ReferenceEquals(cur, _tintPartId)) return "_PartId";
                if (mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") < 0.5f) return "_UseColorMask";
                return null;
            }
            return IsTintTexture(cur) ? "_PartId" : null;   // the switch is off and the material still holds a test texture
        }

        // Is this drift the test's own doing (the box was ticked, cleared or its row moved)? Then it is not "the game
        // took a binding back", and the repaint counters that watch for an every-frame rebinder must not count it.
        // While the test is on, a real rebind of the colour mask by the game is not counted either.
        static bool TintOwnsDrift(UnityEngine.Material mat, string drift)
        {
            if (!tintEverOn) return false;
            if (drift == "_PartId" || drift == "_UseColorMask") return true;
            return drift == "_ColorMask" && (TintTestOn || IsTintTexture(mat.GetTexture("_ColorMask")));
        }

        // Called by both paint sites right after the colour mask is bound.
        static void ApplyTintBindings(UnityEngine.Material mat)
        {
            if (!tintEverOn || !mat.HasProperty("_PartId")) return;
            int id = mat.GetInstanceID();
            var cur = mat.GetTexture("_PartId");
            tintSavedMaterials.TryGetValue(id, out var saved);
            if (saved != null && !ReferenceEquals(saved.material, mat)) saved = null;
            if (!TintTestOn && saved != null)
            {
                RestoreTintMaterial(saved);   // _UseColorMask may still be ours even when _PartId was reset
                tintSavedMaterials.Remove(id);
                return;
            }
            if (TintTestOn && saved != null && saved.hasUse && mat.GetFloat("_UseColorMask") != 1f)
                saved.useColorMask = mat.GetFloat("_UseColorMask");
            switch (EmpireTintRules.MaterialDecision(TintTestOn, IsTintTexture(cur), saved != null))
            {
                case EmpireTintRules.MaterialStep.RememberAndBind:
                    bool hasUse = mat.HasProperty("_UseColorMask");
                    string held = $"{mat.name}: held _PartId '{(cur != null ? cur.name : "none")}', " + (hasUse ? $"_UseColorMask {mat.GetFloat("_UseColorMask"):0.##}" : "no _UseColorMask property");
                    if (saved == null) tintSavedMaterials[id] = new TintSavedMaterial { material = mat, partId = cur, hasUse = hasUse, useColorMask = hasUse ? mat.GetFloat("_UseColorMask") : 0f, held = held };
                    else saved.partId = cur;   // the game put another texture there while the test was on: THAT is what goes back
                    Plugin.LogOnceInfo("tinttest:held:" + held, "[TintTest] before the test, material " + held);
                    goto case EmpireTintRules.MaterialStep.Bind;
                case EmpireTintRules.MaterialStep.Bind:
                    mat.SetTexture("_PartId", _tintPartId);
                    if (mat.HasProperty("_UseColorMask")) mat.SetFloat("_UseColorMask", 1f);
                    break;
                case EmpireTintRules.MaterialStep.PutBack:
                    mat.SetTexture("_PartId", saved.partId);
                    if (saved.hasUse && mat.HasProperty("_UseColorMask")) mat.SetFloat("_UseColorMask", saved.useColorMask);
                    tintSavedMaterials.Remove(id);
                    break;
                case EmpireTintRules.MaterialStep.BindNoRow:
                    // No record (it is per session): a texture that names no row, so nothing is tinted whatever the
                    // mask and `_UseColorMask` say. Not null: the shader's default for a missing texture is not ours to trust.
                    if (_tintNoRowFallback == null) _tintNoRowFallback = TintSolid(0, 0, 0, 0, false);
                    mat.SetTexture("_PartId", _tintNoRowFallback);
                    break;
            }
        }

        static void RestoreTintMaterial(TintSavedMaterial saved)
        {
            var mat = saved.material;
            if (!mat) return;
            if (IsTintTexture(mat.GetTexture("_PartId"))) mat.SetTexture("_PartId", saved.partId);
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

        // Every 5th frame while the test is on (TickTexture): hold the palette pixel of each of our definitions at
        // "first empire", and rebuild the F8 status. Nothing in the game was found to rewrite a loaded palette, so
        // the hold is a net, not a fight: a pixel that is found changed is remembered again and written again.
        static void TintPaletteTick()
        {
            if (!TintTestOn) return;
            tintStatus.Clear();
            UnityEngine.Texture2D tex = null; bool dirty = false;
            try
            {
                int row = TintTestRow;
                // What the host materials held BEFORE the test: with the shader's code, this says whether the host's
                // palette was colouring our models (a part-id texture and `_UseColorMask` 1) or never could (0).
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
                    tintStatus.Add("  no row named: the models show their own texture with no palette colour at all. Compare with the box cleared.");
                    return;
                }
                tex = TintPaletteTexture();
                if (!tex) { tex = null; tintStatus.Add("  palette texture: not there yet (no game loaded)"); return; }
                if (!ReferenceEquals(tex, tintPaletteTex)) { RestoreTintPalette(); tintPaletteTex = tex; }
                tintStatus.Add($"  palette texture {tex.width}x{tex.height}");
                int shown = 0, more = 0;
                var want = new UnityEngine.Color32(EmpireTintRules.FirstEmpireR, EmpireTintRules.FirstEmpireG, EmpireTintRules.FirstEmpireB, EmpireTintRules.FirstEmpireA);
                lock (tintDefinitions)
                {
                    if (tintDefinitions.Count == 0) tintStatus.Add("  no injected unit's definition has loaded yet");
                    foreach (var def in tintDefinitions)
                    {
                        var uo = def as UnityEngine.Object;
                        if (!uo) continue;
                        string line;
                        var pal = GetMember(def, "characterPalette");
                        if (pal == null) line = "its palette could not be read";
                        else if (!MemberBool(pal, "Loaded", false)) line = "palette not loaded yet (no pawn of it was shown)";
                        else if (!(GetMember(pal, "PixelIndex") is UnityEngine.Vector2Int at)) line = "its place in the palette texture could not be read";
                        else if (!EmpireTintRules.PalettePixel(at.x, at.y, row, false, tex.width, tex.height, out int x, out int y))
                            line = $"palette at ({at.x},{at.y}): row {row} would be pixel ({x},{y}), OUTSIDE the texture - not written. This unit will read BLACK on this row: move the slider down";
                        else
                        {
                            UnityEngine.Color32 cur = tex.GetPixel(x, y);
                            long key = ((long)y << 32) | (uint)x;
                            if (EmpireTintRules.PixelNeedsWrite(cur.r, cur.g, cur.b, cur.a))
                            {
                                tintSavedPixels[key] = cur;   // first time, or the game rewrote it since: what it holds NOW is what goes back
                                tex.SetPixel(x, y, want);
                                dirty = true;
                            }
                            line = $"palette at ({at.x},{at.y}): pixel ({x},{y}) set to first empire";
                            if (tintSavedPixels.TryGetValue(key, out var was))
                                line += $" (was {EmpireTintRules.ModeName(was.a)}, swatch {was.r},{was.g},{was.b})";
                            else line += " (it already was)";
                        }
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
