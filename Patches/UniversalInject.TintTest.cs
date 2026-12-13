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
        static UnityEngine.Texture2D tintPaletteTex;             // the palette texture the saved pixels belong to
        static FieldInfo tintManagerField; static bool tintManagerLooked;

        sealed class TintSavedMaterial
        {
            public UnityEngine.Material material;
            public UnityEngine.Texture paintedAtlas;
            public float? useColorMask;
            public string held;
        }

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
        static UnityEngine.Texture2D ExpectedColorMask(UnityEngine.Material mat) =>
            TintTestOn && mat.HasProperty("_PartId") ? _tintMask : _white;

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
                : "[TintTest] OFF: painted materials name no palette row and test palette edits are restored");
        }

        // The addon Load hook tells us which definitions our models were injected into: their palettes are the rows
        // to write. Called AFTER the swap, so a matched unit that fell back to its vanilla look is not touched.
        static void NoteTintDefinition(object def)
        {
            if (def == null) return;
            lock (tintDefinitions) { if (!tintDefinitions.Contains(def)) tintDefinitions.Add(def); }
        }

        // Which of the palette bindings is not as expected? null = all as expected. Off: the part-id names no row.
        static string TintDrift(UnityEngine.Material mat)
        {
            if (!mat.HasProperty("_PartId")) return null;
            var cur = mat.GetTexture("_PartId");
            if (TintTestOn)
            {
                if (!ReferenceEquals(cur, _tintPartId)) return "_PartId";
                if (mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") != 1f) return "_UseColorMask";
                // A material copied with all the test bindings still needs to be reached when the test ends.
                if (GetTintSavedMaterial(mat) == null) return "_PartId";
                return null;
            }
            return ReferenceEquals(cur, NoRowPartId()) ? null : "_PartId";   // the host's own (first paint, or the game put it back), or a test texture left behind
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

        static TintSavedMaterial GetTintSavedMaterial(UnityEngine.Material mat)
        {
            return tintSavedMaterials.TryGetValue(mat.GetInstanceID(), out var saved) && ReferenceEquals(saved.material, mat)
                ? saved : null;
        }

        static void LogHostPalette(UnityEngine.Material mat, UnityEngine.Texture held)
        {
            if (held == null || ReferenceEquals(held, _noRowPartId) || IsTintTexture(held)) return;
            Plugin.LogOnceInfo("hostpalette:" + mat.name + ":" + held.name,
                $"[Uni] host palette: material '{mat.name}' held part-id texture '{held.name}'" +
                (mat.HasProperty("_UseColorMask") ? $", _UseColorMask {mat.GetFloat("_UseColorMask"):0.##}" : ", no _UseColorMask property"));
        }

        static void BindNoRowPartId(UnityEngine.Material mat, UnityEngine.Texture held)
        {
            var noRow = NoRowPartId();
            if (ReferenceEquals(held, noRow)) return;
            LogHostPalette(mat, held);
            mat.SetTexture("_PartId", noRow);
        }

        // Called by both paint sites right after the colour mask is bound.
        static void ApplyTintBindings(UnityEngine.Material mat)
        {
            if (!mat.HasProperty("_PartId")) return;
            var cur = mat.GetTexture("_PartId");
            if (!TintTestOn)
            {
                BindNoRowPartId(mat, cur);
                return;
            }

            var saved = GetTintSavedMaterial(mat);
            bool hasUse = mat.HasProperty("_UseColorMask");
            float use = hasUse ? mat.GetFloat("_UseColorMask") : 0f;
            LogHostPalette(mat, cur);
            if (saved == null)
            {
                string held = $"{mat.name}: held _PartId '{(cur != null ? cur.name : "none")}', " +
                    (hasUse ? $"_UseColorMask {use:0.##}" : "no _UseColorMask property");
                saved = new TintSavedMaterial { material = mat, held = held };
                // A copied binding can already carry the test's float. Only save values we can attribute to the game.
                if (hasUse && !IsTintTexture(cur)) saved.useColorMask = use;
                tintSavedMaterials[mat.GetInstanceID()] = saved;
                Plugin.LogOnceInfo("tinttest:held:" + held, "[TintTest] before the test, material " + held);
            }
            saved.paintedAtlas = mat.GetTexture("_MainTex");
            mat.SetTexture("_PartId", _tintPartId);
            if (hasUse && use != 1f)
            {
                saved.useColorMask = use;
                mat.SetFloat("_UseColorMask", 1f);
            }
        }

        static void RestoreTintMaterial(TintSavedMaterial saved)
        {
            var mat = saved.material;
            if (!mat) return;
            bool hasPartId = mat.HasProperty("_PartId");
            var held = hasPartId ? mat.GetTexture("_PartId") : null;
            bool hasTestPartId = IsTintTexture(held);
            bool hasTestMask = mat.HasProperty("_ColorMask") && IsTintTexture(mat.GetTexture("_ColorMask"));
            bool stillPainted = saved.paintedAtlas != null && ReferenceEquals(mat.GetTexture("_MainTex"), saved.paintedAtlas);
            if (!stillPainted && !hasTestPartId && !hasTestMask) return;

            if (saved.useColorMask.HasValue && mat.HasProperty("_UseColorMask") && mat.GetFloat("_UseColorMask") == 1f)
                mat.SetFloat("_UseColorMask", saved.useColorMask.Value);
            // A partially reset painted material may already be outside the recovery tick's reach.
            if (hasPartId && (stillPainted || hasTestPartId)) BindNoRowPartId(mat, held);
            if (hasTestMask) mat.SetTexture("_ColorMask", _white);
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
