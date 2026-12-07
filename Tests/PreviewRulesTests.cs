using Xunit;

public class PreviewRulesTests
{
    [Fact]
    public void A_blend_material_whose_alpha_is_on_or_off_is_drawn_solid()
    {
        // the T-28's body: factor 1, 99.41 % of the texture at 255 and 0.14 % at 0 - 0.45 % partial
        Assert.True(PreviewRules.BlendDrawsSolid(1.0, 45, 10000));
        // its tracks: 72.05 % at 255, 22.26 % at 0 - 5.7 % partial (the edges of the cut-outs)
        Assert.True(PreviewRules.BlendDrawsSolid(1.0, 570, 10000));
        // no texture: the factor alone
        Assert.True(PreviewRules.BlendDrawsSolid(1.0, 0, 0));
        Assert.True(PreviewRules.BlendDrawsSolid(0.98, 0, 0));
    }

    [Fact]
    public void Glass_stays_blended()
    {
        Assert.False(PreviewRules.BlendDrawsSolid(0.25, 0, 0));          // see-through by its factor
        Assert.False(PreviewRules.BlendDrawsSolid(0.97, 0, 10000));
        Assert.False(PreviewRules.BlendDrawsSolid(1.0, 10000, 10000));   // a texture of partial alpha throughout
        Assert.False(PreviewRules.BlendDrawsSolid(1.0, 2501, 10000));    // more than a quarter partial
        Assert.True(PreviewRules.BlendDrawsSolid(1.0, 2500, 10000));     // a quarter exactly: still solid
        Assert.False(PreviewRules.BlendDrawsSolid(1.0, 1, 1));           // a texture that could not be read is reported so
    }

    [Theory]
    [InlineData(0, false)] [InlineData(5, false)] [InlineData(6, true)] [InlineData(128, true)] [InlineData(249, true)] [InlineData(250, false)] [InlineData(255, false)]
    public void Partial_alpha_is_neither_clear_nor_solid(int alpha, bool partial) => Assert.Equal(partial, PreviewRules.PartialAlpha((byte)alpha));
}
