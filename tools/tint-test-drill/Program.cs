using System;
using UnityEngine;

namespace HumankindAssetFramework
{
    internal static partial class UniversalInject
    {
        static int checks;
        static void Check(bool yes, string message)
        { checks++; if (!yes) throw new Exception(message); }
        static Texture2D Texture() => new(32, 8, TextureFormat.RGBA32, false, true);
        static bool IsFirstEmpirePixel(Color32 c) => EmpireTintRules.IsFirstEmpirePixel(c.r, c.g, c.b, c.a);
        static void Main()
        {
            // THE STANDING STATE, the test never switched on: a painted material names NO palette row, whatever the
            // host left on it. (A ship host's material has the tint ON and its own part-id texture: left in place
            // under our UVs it multiplied the whole model by the host's palette colours.)
            var host = Texture();
            var fresh = new Material();
            fresh.SetTexture("_PartId", host);
            fresh.SetFloat("_UseColorMask", 1f);
            Check(TintDrift(fresh) == "_PartId", "a host part-id on a painted material is drift, with the test never on");
            Check(!TintOwnsDrift(fresh, "_PartId"), "and it counts as the game's binding, not the test's switching");
            ApplyTintBindings(fresh);
            var noRow = fresh.GetTexture("_PartId") as Texture2D;
            Check(noRow != null && !ReferenceEquals(noRow, host), "the paint replaces the host's part-id");
            Check(noRow.GetPixel(0, 0).a == 0, "with a texture whose alpha names no palette row");
            Check(fresh.GetFloat("_UseColorMask") == 1f, "and leaves the host's _UseColorMask alone");
            Check(TintDrift(fresh) == null, "after which nothing drifts");
            Check(tintSavedMaterials.Count == 0, "and nothing is remembered: there is nothing to put back");

            // a shader without the part-id property: nothing to name, nothing to drift, nothing bound
            var noPartId = new Material { HasPartId = false };
            Check(TintDrift(noPartId) == null, "a material without _PartId never drifts");
            ApplyTintBindings(noPartId);
            Check(noPartId.GetTexture("_PartId") == null, "and gets no part-id bound");

            // No texture tick follows OFF: cleanup must still reach a detached layer's material.
            var mat = new Material();
            var paintedAtlas = Texture();
            mat.SetTexture("_MainTex", paintedAtlas);
            mat.SetTexture("_PartId", host);
            mat.SetFloat("_UseColorMask", 0f);
            SetTintTest(true, 3);
            Check(ReferenceEquals(_white, ExpectedColorMask(noPartId)), "the test leaves the neutral mask on a shader without part-id");
            ApplyTintBindings(mat);
            mat.SetTexture("_ColorMask", ExpectedColorMask(mat));
            Check(!ReferenceEquals(host, mat.GetTexture("_PartId")), "ON binds the test part-id");
            Check(mat.GetFloat("_UseColorMask") == 1f, "ON enables the mask");
            SetTintTest(true, 4);
            ApplyTintBindings(mat);
            SetTintTest(false, 4);
            Check(ReferenceEquals(noRow, mat.GetTexture("_PartId")), "OFF leaves the no-row part-id, never the host's");
            Check(mat.GetFloat("_UseColorMask") == 0f, "OFF restores the original float");
            Check(ReferenceEquals(_white, mat.GetTexture("_ColorMask")), "OFF restores the neutral mask without a texture tick");

            // Partial game reset: _PartId no longer points at us, but _UseColorMask still does.
            SetTintTest(true, 3); ApplyTintBindings(mat);
            var rebound = Texture();
            mat.SetTexture("_PartId", rebound);
            SetTintTest(false, 3);
            Check(ReferenceEquals(noRow, mat.GetTexture("_PartId")), "OFF immediately neutralises a rebound part-id on a still-painted material");
            Check(mat.GetFloat("_UseColorMask") == 0f, "partial game reset does not strand _UseColorMask at one");
            Check(TintDrift(mat) == null, "a partial reset needs no recovery tick after OFF");

            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetTexture("_MainTex", host);
            mat.SetTexture("_PartId", rebound);
            mat.SetTexture("_ColorMask", host);
            mat.SetFloat("_UseColorMask", 1f);
            SetTintTest(false, 3);
            Check(ReferenceEquals(rebound, mat.GetTexture("_PartId")), "OFF preserves the host's part-id when the painted atlas was also replaced");
            Check(mat.GetFloat("_UseColorMask") == 1f, "OFF keeps the host's float after a full material reset");
            mat.SetTexture("_MainTex", paintedAtlas);

            // A render material can be copied with every test binding already in place.
            SetTintTest(true, 3);
            var copy = new Material();
            copy.SetTexture("_MainTex", paintedAtlas);
            copy.SetTexture("_PartId", _tintPartId);
            copy.SetTexture("_ColorMask", ExpectedColorMask(copy));
            copy.SetFloat("_UseColorMask", 1f);
            Check(TintDrift(copy) != null, "a copied test material still needs to be tracked for cleanup");
            ApplyTintBindings(copy);
            SetTintTest(false, 3);
            Check(ReferenceEquals(noRow, copy.GetTexture("_PartId")), "OFF clears the inherited part-id on a detached copy");
            Check(ReferenceEquals(_white, copy.GetTexture("_ColorMask")), "OFF clears the inherited mask on a detached copy");
            Check(copy.GetFloat("_UseColorMask") == 1f, "OFF does not invent an original float for a copied test material");

            // A rebind that the test paints over is the next restoration baseline.
            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetTexture("_PartId", host); mat.SetFloat("_UseColorMask", 0.25f);
            ApplyTintBindings(mat);
            SetTintTest(false, 3);
            Check(ReferenceEquals(noRow, mat.GetTexture("_PartId")), "OFF after a repaint over a game rebind: no row");
            Check(mat.GetFloat("_UseColorMask") == 0.25f, "repaint remembers the game's new float");

            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetFloat("_UseColorMask", 0.5f);
            SetTintTest(false, 3);
            Check(mat.GetFloat("_UseColorMask") == 0.5f, "OFF keeps a newer float written by the game");
            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetFloat("_UseColorMask", 0.5f);
            Check(TintDrift(mat) == "_UseColorMask", "the shader's off threshold is drift while the test is on");
            ApplyTintBindings(mat);
            SetTintTest(false, 3);
            Check(mat.GetFloat("_UseColorMask") == 0.5f, "OFF restores a threshold value that the test painted over");
            var noUse = new Material { HasUse = false };
            noUse.SetTexture("_PartId", host);
            SetTintTest(true, 3); ApplyTintBindings(noUse); SetTintTest(false, 3);
            Check(ReferenceEquals(noRow, noUse.GetTexture("_PartId")), "materials without _UseColorMask still lose the test texture");
            mat.SetFloat("_UseColorMask", 0.25f);

            // Use an actual 32-wide palette, just as the game's manager allocates by default.
            var tex = Texture(); PaletteManager.instance.PaletteTexture = tex;
            var def = new Definition(); NoteTintDefinition(def);
            var first = new Color32(10, 20, 30, 255);
            var newer = new Color32(40, 50, 60, 96);
            tex.SetPixel(4, 1, first);
            SetTintTest(true, 3); ApplyTintBindings(mat); TintPaletteTick();
            Check(IsFirstEmpirePixel(tex.GetPixel(4, 1)), "palette tick writes the selected test row");
            tex.SetPixel(4, 1, newer); TintPaletteTick();
            SetTintTest(false, 3);
            Check(tex.GetPixel(4, 1).Equals(newer), "OFF restores the latest game refresh, not an obsolete pixel");

            SetTintTest(true, 3); ApplyTintBindings(mat); TintPaletteTick();
            var replacement = Texture(); PaletteManager.instance.PaletteTexture = replacement;
            TintPaletteTick();
            Check(tex.GetPixel(4, 1).Equals(newer), "texture replacement restores the previous live palette");
            ResetTintTest();
            Check(!TintTestOn, "session re-arm switches the test off");
            Check(ReferenceEquals(noRow, mat.GetTexture("_PartId")), "session re-arm takes the test texture off before discarding the record");
            Check(mat.GetFloat("_UseColorMask") == 0.25f, "session re-arm restores the float");
            Check(replacement.GetPixel(4, 1).Equals(default(Color32)), "session re-arm restores palette pixels");
            Check(tintSavedMaterials.Count == 0 && tintSavedPixels.Count == 0, "cleanup releases backups");
            // ---- FLAGS IN THE OWNER'S COLOUR: a model with a baked flag mask is the one exception to "no row" ----
            var flagMask = Texture();
            Check(ReferenceEquals(_white, ExpectedColorMask(noPartId, flagMask)), "a baked mask requires a shader with part-id");
            var ship = new Material();
            ship.SetTexture("_MainTex", paintedAtlas);
            ship.SetTexture("_PartId", host);
            ship.SetFloat("_UseColorMask", 0f);   // a host with the tint off (the Unit_Body_A class)
            Check(TintDrift(ship, flagMask) == "_PartId", "a flag model's material holding the host part-id is drift");
            ship.SetTexture("_ColorMask", ExpectedColorMask(ship, flagMask)); ApplyTintBindings(ship, flagMask);
            var flagRow = ship.GetTexture("_PartId") as Texture2D;
            Check(flagRow != null && flagRow.GetPixel(0, 0).a == EmpireTintRules.PartIdAlpha(EmpireTintRules.FlagRow), "its part-id names the flag row");
            Check(!ReferenceEquals(flagRow, noRow), "which is not the no-row texture");
            Check(ship.GetFloat("_UseColorMask") == 1f, "the tint is switched on for it");
            Check(ReferenceEquals(flagMask, ship.GetTexture("_ColorMask")), "its colour mask is the baked flag mask");
            Check(TintDrift(ship, flagMask) == null, "and nothing drifts");
            Check(tintSavedMaterials.Count == 0, "nothing is remembered for a flag model: the flag state is not a test");
            ship.SetFloat("_UseColorMask", 0.5f);   // the game resets the float to the shader's off threshold
            Check(TintDrift(ship, flagMask) == "_UseColorMask", "a flag model whose tint the game switched off is drift");
            ApplyTintBindings(ship, flagMask);
            Check(ship.GetFloat("_UseColorMask") == 1f, "and the paint switches it on again");
            Check(TintDrift(fresh) == null && ReferenceEquals(noRow, fresh.GetTexture("_PartId")), "a model without a mask still names no row");

            // the F8 test over a flag model, and back
            SetTintTest(true, 3);
            ship.SetTexture("_ColorMask", ExpectedColorMask(ship, flagMask)); ApplyTintBindings(ship, flagMask);
            Check(!ReferenceEquals(flagRow, ship.GetTexture("_PartId")) && !ReferenceEquals(flagMask, ship.GetTexture("_ColorMask")), "the test binds its own pair over a flag model");
            SetTintTest(false, 3);
            Check(TintDrift(ship, flagMask) == null, "test off: a detached flag model needs no recovery tick");
            Check(ReferenceEquals(flagRow, ship.GetTexture("_PartId")) && ReferenceEquals(flagMask, ship.GetTexture("_ColorMask")) && ship.GetFloat("_UseColorMask") == 1f,
                  "OFF restores the flag row, the flag mask and the tint immediately");
            Check(tintSavedMaterials.Count == 0, "the test's record of it is gone");

            SetTintTest(true, 3);
            ship.SetTexture("_ColorMask", ExpectedColorMask(ship, flagMask)); ApplyTintBindings(ship, flagMask);
            ship.SetTexture("_MainTex", host);
            ship.SetTexture("_PartId", rebound);
            ship.SetTexture("_ColorMask", host);
            SetTintTest(false, 3);
            Check(ReferenceEquals(rebound, ship.GetTexture("_PartId")) && ReferenceEquals(host, ship.GetTexture("_ColorMask")),
                  "OFF preserves the host bindings after a complete reset of a flag material");

            // the flag definition's palette pixel is held with the test off; a definition without a flag is not touched
            var wide = new Texture2D(64, 8, TextureFormat.RGBA32, false, true); PaletteManager.instance.PaletteTexture = wide;
            var flagDef = new Definition(); flagDef.characterPalette.PixelIndex = new Vector2Int(0, 2);
            var plain = new Color32(200, 150, 100, 255);
            wide.SetPixel(34, 2, plain); wide.SetPixel(34, 1, plain);   // row 18 of the palettes at (0,2) and (0,1)
            NoteTintDefinition(flagDef, true);
            TintPaletteTick();
            Check(IsFirstEmpirePixel(wide.GetPixel(34, 2)), "test off: the flag definition's flag row is held at first empire");
            Check(wide.GetPixel(34, 1).Equals(plain), "a definition without a flag mask keeps its palette");
            flagDef.characterPalette.Loaded = false; var late = new Definition { characterPalette = { Loaded = false, PixelIndex = new Vector2Int(0, 3) } };
            wide.SetPixel(34, 3, plain); NoteTintDefinition(late, true); TintPaletteTick();
            Check(wide.GetPixel(34, 3).Equals(plain), "a palette that is not loaded yet is not written");
            late.characterPalette.Loaded = true; TintPaletteTick();
            Check(IsFirstEmpirePixel(wide.GetPixel(34, 3)), "and is written on the next tick once it loaded (no 300-frame wait)");
            flagDef.characterPalette.Loaded = true;
            SetTintTest(true, 3); TintPaletteTick(); SetTintTest(false, 3);
            Check(IsFirstEmpirePixel(wide.GetPixel(34, 2)), "OFF restores the flag palette immediately");
            SetTintTest(false, 4);
            Check(IsFirstEmpirePixel(wide.GetPixel(34, 2)), "moving the row while OFF keeps the flag palette bound");
            ResetTintTest();
            Check(wide.GetPixel(34, 2).Equals(plain) && wide.GetPixel(34, 3).Equals(plain), "session re-arm restores the flag pixels");
            Console.WriteLine($"TINT DRILL PASS ({checks} lifecycle checks; CPU stand-ins, no GPU/game claim)");
        }
    }
}
