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
            // No texture tick follows OFF: cleanup must still reach a detached layer's material.
            var host = Texture();
            var mat = new Material();
            mat.SetTexture("_PartId", host);
            mat.SetFloat("_UseColorMask", 0f);
            SetTintTest(true, 3);
            ApplyTintBindings(mat);
            mat.SetTexture("_ColorMask", ExpectedColorMask);
            Check(!ReferenceEquals(host, mat.GetTexture("_PartId")), "ON binds the test part-id");
            Check(mat.GetFloat("_UseColorMask") == 1f, "ON enables the mask");
            SetTintTest(true, 4);
            ApplyTintBindings(mat);
            SetTintTest(false, 4);
            Check(ReferenceEquals(host, mat.GetTexture("_PartId")), "row change preserves the original part-id backup");
            Check(mat.GetFloat("_UseColorMask") == 0f, "OFF restores the original float");
            Check(ReferenceEquals(_cmask, mat.GetTexture("_ColorMask")), "OFF restores the neutral mask without a texture tick");

            // Partial game reset: _PartId no longer points at us, but _UseColorMask still does.
            SetTintTest(true, 3); ApplyTintBindings(mat);
            var rebound = Texture();
            mat.SetTexture("_PartId", rebound);
            SetTintTest(false, 3);
            Check(ReferenceEquals(rebound, mat.GetTexture("_PartId")), "OFF keeps the game's newer part-id");
            Check(mat.GetFloat("_UseColorMask") == 0f, "partial game reset does not strand _UseColorMask at one");

            // A rebind that the test paints over is the next restoration baseline.
            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetTexture("_PartId", host); mat.SetFloat("_UseColorMask", 0.25f);
            ApplyTintBindings(mat);
            SetTintTest(false, 3);
            Check(ReferenceEquals(host, mat.GetTexture("_PartId")), "repaint remembers the game's new part-id");
            Check(mat.GetFloat("_UseColorMask") == 0.25f, "repaint remembers the game's new float");

            SetTintTest(true, 3); ApplyTintBindings(mat);
            mat.SetFloat("_UseColorMask", 0.5f);
            SetTintTest(false, 3);
            Check(mat.GetFloat("_UseColorMask") == 0.5f, "OFF keeps a newer float written by the game");
            var noUse = new Material { HasUse = false };
            noUse.SetTexture("_PartId", host);
            SetTintTest(true, 3); ApplyTintBindings(noUse); SetTintTest(false, 3);
            Check(ReferenceEquals(host, noUse.GetTexture("_PartId")), "materials without _UseColorMask still restore");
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
            Check(ReferenceEquals(host, mat.GetTexture("_PartId")), "session re-arm restores material before discarding backup");
            Check(mat.GetFloat("_UseColorMask") == 0.25f, "session re-arm restores the float");
            Check(replacement.GetPixel(4, 1).Equals(default(Color32)), "session re-arm restores palette pixels");
            Check(tintSavedMaterials.Count == 0 && tintSavedPixels.Count == 0, "cleanup releases backups");
            Console.WriteLine($"TINT DRILL PASS ({checks} lifecycle checks; CPU stand-ins, no GPU/game claim)");
        }
    }
}
