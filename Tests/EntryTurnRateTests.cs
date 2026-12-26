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

        // ---- the formula AS IT IS CALLED (2026-12-26) ----
        // The rows above hold EntryTurnRate's arithmetic. They did not hold what is handed to it: the link written as
        // 0 in EffectiveTurnRate, or the unit side reading `e.turnRate` in place of the formula, passed them all.
        // A link is a session's: these rows put one in the table for a descriptor no session uses and take it out.
        const int LinkedDesc = 987001;
        static void WithLink(float rate, System.Action body)
        {
            UniversalInject.vanillaTurnByDesc[LinkedDesc] = rate;
            try { body(); }
            finally { UniversalInject.vanillaTurnByDesc.Remove(LinkedDesc); }
        }
        // profCat -1: no category, so nothing but the link (or the model's own rate) can answer
        static ModelEntry Model(float perModel = 0f, int profCat = -1, int descId = LinkedDesc)
            => new ModelEntry { resourceName = "TurnRateRow", turnRate = perModel, profCat = profCat, descId = descId };

        [Fact]
        public void A_models_pawn_turns_at_the_link_on_its_unit() => WithLink(120f, () =>
        {
            Assert.Equal(120f, UniversalInject.EffectiveTurnRate(Model()));
            Assert.Equal(60f, UniversalInject.EffectiveTurnRate(Model(perModel: 60f)));                       // its own rate still wins
            Assert.Equal(0f, UniversalInject.EffectiveTurnRate(Model(descId: 987002)));                       // the link is that unit's, not every model's
            Assert.Equal(0f, UniversalInject.EffectiveTurnRate(Model(profCat: UniversalInject.CatPlane)));    // a plane takes no link
        });

        [Fact]
        public void The_unit_side_takes_the_pawn_sides_rate_for_a_model_of_ours() => WithLink(120f, () =>
        {
            // The strike waits for the turn at the rate the pawn turns at: the link, for a model with no rate of its own.
            Assert.True(UniversalInject.OwnTurnRateSettles(Model(), out float linked));
            Assert.Equal(120f, linked);
            Assert.True(UniversalInject.OwnTurnRateSettles(Model(perModel: 60f), out float own));
            Assert.Equal(60f, own);
        });

        [Fact]
        public void A_plane_settles_the_unit_side_at_no_ease_and_never_reaches_the_fallbacks() => WithLink(120f, () =>
        {
            Assert.True(UniversalInject.OwnTurnRateSettles(Model(profCat: UniversalInject.CatPlane), out float plane));
            Assert.Equal(0f, plane);
            Assert.True(UniversalInject.OwnTurnRateSettles(Model(perModel: 45f, profCat: UniversalInject.CatPlane), out float dialled));
            Assert.Equal(45f, dialled);                                                                       // only from its own rate
        });

        [Fact]
        public void A_model_with_no_rate_of_any_kind_leaves_the_unit_side_to_its_fallbacks()
        {
            // no link in the table here: the 2026-08 regression fix (the howitzer turned, the strike never armed)
            Assert.False(UniversalInject.OwnTurnRateSettles(Model(), out float none));
            Assert.Equal(0f, none);
            Assert.False(UniversalInject.OwnTurnRateSettles(null, out float noModel));                        // a vanilla unit
            Assert.Equal(0f, noModel);
        }
    }
}
