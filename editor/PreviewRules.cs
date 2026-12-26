// PreviewRules.cs - decisions of the previews that need no Unity (ModelPreview calls them; Tests/PreviewRulesTests.cs locks
// them). In a file of its own: EditorRules.cs is read by the Blender-parity drills, and a preview rule is none of their business.
/// <summary>Preview decisions (ModelPreview calls these; PreviewRulesTests locks them).</summary>
public static class PreviewRules
{
    // A MATERIAL FLAGGED TRANSPARENT THAT IS NOT GLASS (2026-12-07, a T-28 from Sketchfab; user: "did you really fix
    // anything, everything is still transparent after the fuser"). Both of that file's materials are glTF alphaMode BLEND.
    // The previews drew a BLEND material in Standard's transparent mode, which writes no depth: whatever lies behind a wall
    // is painted over it, so the model looks see-through whichever way its faces point - the fused file showed its back in
    // 186 of 73,052 cells and looked exactly like the one that showed it in 12,957. The body's texture is opaque on 99.4 %
    // of its pixels (its faces sample a mean alpha of 254.7); the track's is cut out (22 % at 0, 72 % at 255). Neither is
    // glass. So a BLEND material is drawn SOLID - cut out at half coverage, depth written - unless its alpha is really
    // partial: a base-colour factor under 0.98, or more than a quarter of the texture's sampled texels strictly between
    // clear and solid (6..249). `sampledTexels` 0 = no texture: the factor decides alone.
    /// <summary>Is this BLEND material drawn solid (cut out at 0.5, depth written) instead of blended without depth?</summary>
    public static bool BlendDrawsSolid(double factorAlpha, int partialTexels, int sampledTexels) =>
        factorAlpha >= 0.98 && (sampledTexels <= 0 || (long)partialTexels * 4 <= sampledTexels);

    /// <summary>Is a texel's alpha partial - neither clear (0..5) nor solid (250..255)?</summary>
    public static bool PartialAlpha(byte alpha) => alpha > 5 && alpha < 250;

    // WHAT THE GAME DOES WITH A BAKE'S ALPHA (2026-12-26, a galleon's window glass: see-through in the Vehicle Lab, solid
    // in the Factory's preview of the bake; user: "can you make them optionally transparent?"). The bake keeps a source
    // texture's alpha (BakerRules.KeepsAlpha), and the game's unit shader has no blending. Its lit pixel programs end the
    // albedo read with `alpha x f - 0.5 < 0 -> discard` (f is 1 outside the game's own dissolve effect), and its shadow
    // pass does the same: a pixel whose texture alpha is under one half is not drawn at all, one at a half or over is
    // drawn solid. Read from the DXBC disassembly of `Amplitude/ParticleSkinnedMeshRender Implementation` (64 lit and 32
    // shadow variants; a one-off reading of 2026-12-26, the toolkit is not in the repo). It agrees with what the game
    // showed on 12-06: the Mk I's track, alpha 0.33-0.73, about 45 % gone. So that ship's glass - alpha 50 of 255 on every
    // face - is no pane in game but an open window, and a preview of the bake must show that:
    // UniversalBaker.CutAsTheGame puts this cut on the materials a bake saves for the editor's previews. An atlas without
    // alpha reads 1 everywhere and loses nothing.
    /// <summary>The texture alpha under which the game draws nothing of a unit's pixel (at or over it: solid).</summary>
    public const float GameAlphaCut = 0.5f;
}
