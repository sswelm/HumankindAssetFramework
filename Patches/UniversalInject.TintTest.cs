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
    // The switch is not saved: it is off at every game start.
    internal static partial class UniversalInject
    {
        internal static bool TintTestOn { get; private set; }
        internal static int TintTestRow { get; private set; } = EmpireTintRules.DefaultRow;

        static bool tintEverOn;                                  // false = the test was never switched on in this process: every tint path returns at once
        static UnityEngine.Texture2D _tintPartId, _tintMask;     // the two 1x1 test textures of the CURRENT row; a new pair per change, like the neutral-map sliders
        static UnityEngine.Texture2D tintPaletteTex;             // the palette texture the saved pixels belong to
        static FieldInfo tintManagerField; static bool tintManagerLooked;

        sealed class TintSavedMaterial { public UnityEngine.Texture partId; public float useColorMask; public bool hasUse; }

        [ProcessLived("instance ids of the 1x1 textures the tint test made: how a material still holding one is recognised after the switch went off")]
        static readonly HashSet<int> tintOwnTextures = new HashSet<int>();
        [SessionScoped] static readonly Dictionary<int, TintSavedMaterial> tintSavedMaterials = new Dictionary<int, TintSavedMaterial>();   // material instance id -> what it held before the test
        [SessionScoped] static readonly List<object> tintDefinitions = new List<object>();                                                    // the pawn definitions our models were matched to (lock on it)
        [SessionScoped] static readonly Dictionary<long, UnityEngine.Color32> tintSavedPixels = new Dictionary<long, UnityEngine.Color32>();   // (y << 32 | x) -> the palette pixel before the test; restored BEFORE the registry clears it
        [ProcessLived("the F8 status lines of the tint test, rebuilt by its tick")]
        static readonly List<string> tintStatus = new List<string>();

        internal static IEnumerable<string> TintTestLines() => tintStatus;

        // The neutral mask, or the test's while it is on. The drift check and both paint sites read THIS, so the test's
        // mask is not "taken back" every five frames by the neutralisation.
        static UnityEngine.Texture2D ExpectedColorMask => TintTestOn ? _tintMask : _cmask;

        static UnityEngine.Texture2D TintSolid(byte r, byte g, byte b, byte a)
        {
            // Linear, no mipmaps, RGBA32: the bytes written are the bytes sampled. The part-id alpha is a NUMBER.
            var t = new UnityEngine.Texture2D(1, 1, UnityEngine.TextureFormat.RGBA32, false, true);
            t.SetPixels32(new[] { new UnityEngine.Color32(r, g, b, a) });
            t.Apply(false);
            tintOwnTextures.Add(t.GetInstanceID());
            return t;
        }

        internal static void SetTintTest(bool on, int row)
        {
            row = EmpireTintRules.ClampRow(row);
            if (on == TintTestOn && row == TintTestRow) return;
            RestoreTintPalette();   // the pixels of the row we are leaving go back first
            bool wasOn = TintTestOn;
            TintTestOn = on; TintTestRow = row;
            tintStatus.Clear();
            if (on)
            {
                tintEverOn = true;
                // New textures per change (never an edit in place): the drift check then sees another object and
                // repaints with SetTexture, the only change the pawn pipeline was seen to notice (2026-09-06).
                _tintPartId = TintSolid(0, 0, 0, EmpireTintRules.PartIdAlpha(row));
                _tintMask = TintSolid(255, 0, 0, 255);
            }
            if (!on && !wasOn) return;   // the row was moved with the switch off: nothing happened yet
            Plugin.Log.LogInfo(on
                ? $"[TintTest] ON: row {row} ({EmpireTintRules.RowName(row)}), part-id alpha {EmpireTintRules.PartIdAlpha(row)}, mask red 255"
                : "[TintTest] OFF: materials and palette pixels go back to what they held");
        }

        // The addon Load hook tells us which definitions our models ride: their palettes are the rows to write.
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
            return cur != null && tintOwnTextures.Contains(cur.GetInstanceID()) ? "_PartId" : null;   // the switch is off and the material still holds a test texture
        }

        // Called by both paint sites right after the colour mask is bound.
        static void ApplyTintBindings(UnityEngine.Material mat)
        {
            if (!tintEverOn || !mat.HasProperty("_PartId")) return;
            int id = mat.GetInstanceID();
            var cur = mat.GetTexture("_PartId");
            bool curIsOurs = cur != null && tintOwnTextures.Contains(cur.GetInstanceID());
            if (TintTestOn)
            {
                if (!curIsOurs && !tintSavedMaterials.ContainsKey(id))   // never remember a test texture as "what it held before"
                {
                    bool hasUse = mat.HasProperty("_UseColorMask");
                    tintSavedMaterials[id] = new TintSavedMaterial { partId = cur, hasUse = hasUse, useColorMask = hasUse ? mat.GetFloat("_UseColorMask") : 0f };
                    Plugin.Diag($"[TintTest] material '{mat.name}': held _PartId '{(cur != null ? cur.name : "none")}'" + (hasUse ? $", _UseColorMask {mat.GetFloat("_UseColorMask"):0.##}" : ", no _UseColorMask property"));
                }
                mat.SetTexture("_PartId", _tintPartId);
                if (mat.HasProperty("_UseColorMask")) mat.SetFloat("_UseColorMask", 1f);
                return;
            }
            if (!curIsOurs) return;
            // Off, and this material still holds a test texture: put back what it held. A material we have no record of
            // (the record is per session) gets no part-id texture at all, which the shader reads as "tint nothing".
            if (tintSavedMaterials.TryGetValue(id, out var saved))
            {
                mat.SetTexture("_PartId", saved.partId);
                if (saved.hasUse && mat.HasProperty("_UseColorMask")) mat.SetFloat("_UseColorMask", saved.useColorMask);
                tintSavedMaterials.Remove(id);
            }
            else mat.SetTexture("_PartId", null);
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

        static bool IsFirstEmpirePixel(UnityEngine.Color32 c) =>
            c.r == EmpireTintRules.FirstEmpireR && c.g == EmpireTintRules.FirstEmpireG && c.b == EmpireTintRules.FirstEmpireB && c.a == EmpireTintRules.FirstEmpireA;

        // Every 5th frame while the test is on (TickTexture): hold the palette pixel of each of our definitions at
        // "first empire", and rebuild the F8 status. The game refills its palette texture from the definitions on its
        // own events, so the pixel is held, not written once.
        static void TintPaletteTick()
        {
            if (!TintTestOn) return;
            tintStatus.Clear();
            try
            {
                int row = TintTestRow;
                var tex = TintPaletteTexture();
                if (!tex) { tintStatus.Add("  palette texture: not there yet (no game loaded)"); return; }
                if (!ReferenceEquals(tex, tintPaletteTex)) { tintSavedPixels.Clear(); tintPaletteTex = tex; }   // another texture: the saved pixels were the old one's
                tintStatus.Add($"  palette texture {tex.width}x{tex.height}; {tintSavedMaterials.Count} material(s) given the test textures this session");
                bool dirty = false; int shown = 0, more = 0;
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
                            line = $"palette at ({at.x},{at.y}): row {row} would be pixel ({x},{y}), OUTSIDE the texture - not written";
                        else
                        {
                            UnityEngine.Color32 cur = tex.GetPixel(x, y);
                            long key = ((long)y << 32) | (uint)x;
                            if (!IsFirstEmpirePixel(cur))
                            {
                                if (!tintSavedPixels.ContainsKey(key)) tintSavedPixels[key] = cur;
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
                if (dirty) tex.Apply(false);
            }
            catch (Exception ex)
            {
                tintStatus.Add("  the palette step failed: " + ex.Message);
                Plugin.LogOnceWarning("tinttest:tick:" + ex.GetType().Name, "[TintTest] palette step: " + ex);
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
                        if (!IsFirstEmpirePixel(cur)) continue;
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
