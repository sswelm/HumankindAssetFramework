using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // THE RATE ONE OF OUR MODELS TURNS AT (2026-12-25, second review of PR #406).
    //
    // docs/Turn-Ease.md promises "per-model > per-unit Formation link > category default". For a model's own pawn the
    // link was never in the formula: only the vanilla branch of the pawn hook read it. It reached a model's pawn all
    // the same when the game had made that pawn on the donor's skeleton, because such a pawn went through the vanilla
    // branch first - the double ease the same PR removed. Removing it would have taken the link away from those pawns
    // (a linked SiegeHowitzersCar, with the category rates off, would snap while the strike still waited for the
    // turn: TurnRateForUnitDef falls through to the link). The link is in the entry's formula now, one formula for
    // the pawn side and the unit side.
    public class EntryTurnRateTests
    {
        [Theory]
        // per-model, link, plane, category, global, expected
        [InlineData(60f,  120f, false, 180f, 45f, 60f)]    // per-model wins over everything
        [InlineData(0f,   120f, false, 180f, 45f, 120f)]   // then the link on the model's unit
        [InlineData(0f,   0f,   false, 180f, 45f, 180f)]   // then the category default
        [InlineData(0f,   0f,   false, 0f,   45f, 45f)]    // then the global rate
        [InlineData(0f,   0f,   false, 0f,   0f,  0f)]     // nothing set: vanilla snap
        [InlineData(0f,   0f,   true,  180f, 45f, 0f)]     // a plane never eases from category or global
        [InlineData(0f,   120f, true,  180f, 45f, 0f)]     // ... nor from a link (docs/Turn-Ease.md: only its own rate; the unit side agrees)
        [InlineData(60f,  120f, true,  180f, 45f, 60f)]    // ... only from its own rate
        [InlineData(-1f,  -1f,  false, -1f,  30f, 30f)]    // a negative is "not set", never a rate
        public void Per_model_then_link_then_category_then_global(float perModel, float link, bool plane, float category, float global, float expected)
            => Assert.Equal(expected, UniversalInject.EntryTurnRate(perModel, link, plane, category, global));

        [Fact]
        public void A_descriptor_without_a_link_or_without_a_number_has_no_link_rate()
        {
            Assert.Equal(0f, UniversalInject.LinkTurnRateForDesc(-1));
            Assert.Equal(0f, UniversalInject.LinkTurnRateForDesc(987654));   // no session in the unit suite maps this descriptor
        }
    }
}
