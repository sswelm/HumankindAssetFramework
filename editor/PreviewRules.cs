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

    // The lit unit shader (Amplitude/ParticleSkinnedMeshRender Implementation) discards visible pixels below 0.5
    // albedo alpha, with or without _ALPHATEST_ON. Observed in the DXBC disassembly (tools/ShaderDump, 2026-12-26).
    // Its pass uses Blend One Zero, ZWrite On and AlphaToMask On. The preview matches the cutoff and writes full
    // coverage above it. In game, MSAA can reduce coverage and the donor's shadow keyword controls shadow cutout.
    /// <summary>The albedo alpha cutoff for baked unit previews.</summary>
    public const float GameAlphaCut = 0.5f;
}
