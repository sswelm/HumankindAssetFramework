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
            Console.WriteLine($"TINT DRILL PASS ({checks} lifecycle checks; CPU stand-ins, no GPU/game claim)");
        }
    }
}
