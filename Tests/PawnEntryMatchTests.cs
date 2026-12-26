using System.Collections.Generic;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // "AFTER TURNING IT IS FIRST STUCK FOR 1 SECOND BEFORE IT MOVES" (2026-12-25, the half-track with a Turret bone).
    //
    //   [TurnEase] desc 25 classified: baseCat=1 no turret
    //   [TurnEase] easing vanilla desc 25 at 180 deg/s (category, first pawn seen)
    //   [Uni] pose hook: 'AntiTankHalftrack' -> Pose0 anim 257143 (skelId 36 -> 145, desc 25)
    //   [Pivot] holding army move 2,10 s: turn 180 deg to the next tile at 90 deg/s (threshold 90)
    //
    // The pawn hook asked "is this pawn one of ours?" by SKELETON before easing vanilla units, and by skeleton OR
    // DESCRIPTOR after. A pawn of ours that the game made on the donor's skeleton (skel 36) therefore got both: the
    // vanilla category's ease (land, 180 deg/s) and then its entry's (turret category once a Turret bone is named,
    // 90). Both write one turn state; the second step is zero because the first has just stamped the clock, and the
    // entry's rate is what stays in the state for the move-start hold. So the hull turned 180 degrees in 1.0 s and
    // the move was held 180 / 90 + 0.1 = 2.1 s. With equal rates nobody could see it.
    //
    // The hook itself needs the engine (the ease reads UnityEngine.Time), so what is pinned here is the question it
    // now asks before easing a pawn as vanilla. That the hook ASKS it is verified by reading, and in game: the user
    // reported the pause gone, and that session's log has no `easing vanilla desc 25` line (the log cannot show a
    // turn's length, and the `[Pivot]` line names no unit).
    public class PawnEntryMatchTests
    {
        static ModelEntry Entry(string name, int skeletonId, int descId, bool repointed = true)
            => new ModelEntry { resourceName = name, skeletonId = skeletonId, descId = descId, repointed = repointed };

        [Fact]
        public void A_pawn_on_the_donors_skeleton_is_ours_by_its_descriptor()
        {
            var halfTrack = Entry("AntiTankHalftrack", skeletonId: 145, descId: 25);
            var list = new List<ModelEntry> { Entry("InfantryTanks", 170, 79), halfTrack, Entry("TOW-Infantry", 208, 68) };

            Assert.Same(halfTrack, UniversalInject.EntryForDescriptor(list, 25));
            Assert.False(UniversalInject.EasesAsVanilla(null, UniversalInject.EntryForDescriptor(list, 25)));   // the half-track's pawn, skel 36
        }

        [Fact]
        public void A_vanilla_pawn_matches_nothing_and_is_eased_as_vanilla()
        {
            var list = new List<ModelEntry> { Entry("InfantryTanks", 170, 79), Entry("AntiTankHalftrack", 145, 25) };

            Assert.Null(UniversalInject.EntryForDescriptor(list, 44));
            Assert.True(UniversalInject.EasesAsVanilla(null, UniversalInject.EntryForDescriptor(list, 44)));
        }

        [Fact]
        public void A_pawn_on_our_own_skeleton_is_never_eased_as_vanilla()
        {
            var tank = Entry("InfantryTanks", 170, 79);
            Assert.False(UniversalInject.EasesAsVanilla(tank, null));
        }

        // What the descriptor match must NOT take for ours — each of these would hand a vanilla unit's pawn to a model.
        [Fact]
        public void An_entry_that_has_no_descriptor_yet_matches_no_pawn()
        {
            // -1 is "not learned" on the entry AND "not registered" on a pawn: the two must never be read as equal.
            var list = new List<ModelEntry> { Entry("NeverSeen", skeletonId: 300, descId: -1) };

            Assert.Null(UniversalInject.EntryForDescriptor(list, -1));
            Assert.Null(UniversalInject.EntryForDescriptor(list, 25));
        }

        [Fact]
        public void An_entry_that_was_not_repointed_or_has_no_skeleton_matches_no_pawn()
        {
            var list = new List<ModelEntry>
            {
                Entry("NotRepointed", skeletonId: 145, descId: 25, repointed: false),
                Entry("NoSkeleton", skeletonId: -1, descId: 25),
            };

            Assert.Null(UniversalInject.EntryForDescriptor(list, 25));
        }

        [Fact]
        public void No_registry_matches_nothing()
        {
            Assert.Null(UniversalInject.EntryForDescriptor(null, 25));
            Assert.Null(UniversalInject.EntryForDescriptor(new List<ModelEntry>(), 25));
        }

        // ---- the question as the HOOK asks it (2026-12-26): one call per pawn, and the hook only reads the answer ----
        // "That the hook ASKS it is verified by reading" was the gap: `EasesAsVanilla(hooked, byDesc)` written as
        // `(hooked, null)` at the hook passed this whole class. WhoseIs is what the hook calls now.
        [Fact]
        public void The_hooks_answer_for_a_pawn_of_ours_on_the_donors_skeleton()
        {
            var halfTrack = Entry("AntiTankHalftrack", skeletonId: 145, descId: 25);
            var list = new List<ModelEntry> { Entry("InfantryTanks", 170, 79), halfTrack, Entry("TOW-Infantry", 208, 68) };

            var who = UniversalInject.WhoseIs(list, skelId: 36, descId: 25);   // the logged pawn: skel 36 is the donor's

            Assert.Same(halfTrack, who.Entry);
            Assert.Null(who.BySkeleton);
            Assert.Same(halfTrack, who.ByDescriptor);
            Assert.True(who.DonorMade);
            Assert.False(who.Vanilla);          // never eased as a vanilla unit: its entry eases it (the double ease, "stuck for 1 second")
        }

        [Fact]
        public void The_hooks_answer_for_a_pawn_on_our_own_skeleton()
        {
            var halfTrack = Entry("AntiTankHalftrack", 145, 25);
            var tank = Entry("InfantryTanks", 170, 79);
            var list = new List<ModelEntry> { tank, halfTrack };

            var who = UniversalInject.WhoseIs(list, skelId: 145, descId: 25);
            Assert.Same(halfTrack, who.Entry);
            Assert.Same(halfTrack, who.BySkeleton);
            Assert.False(who.DonorMade);
            Assert.False(who.Vanilla);

            // The skeleton decides alone: the descriptor is not asked once the skeleton has answered.
            var mixed = UniversalInject.WhoseIs(list, skelId: 145, descId: 79);
            Assert.Same(halfTrack, mixed.Entry);
            Assert.Null(mixed.ByDescriptor);
            Assert.False(mixed.DonorMade);
        }

        [Fact]
        public void The_hooks_answer_for_a_vanilla_pawn()
        {
            var list = new List<ModelEntry> { Entry("InfantryTanks", 170, 79), Entry("AntiTankHalftrack", 145, 25) };

            var who = UniversalInject.WhoseIs(list, skelId: 36, descId: 44);
            Assert.Null(who.Entry);
            Assert.True(who.Vanilla);
            Assert.False(who.DonorMade);

            var none = UniversalInject.WhoseIs(null, 36, 44);                  // no registry yet
            Assert.Null(none.Entry);
            Assert.True(none.Vanilla);
        }

        [Fact]
        public void A_skeleton_match_needs_a_repointed_entry_as_the_descriptor_match_does()
        {
            var list = new List<ModelEntry> { Entry("NotRepointed", 145, 25, repointed: false) };
            Assert.Null(UniversalInject.EntryForSkeleton(list, 145));
            Assert.Null(UniversalInject.EntryForSkeleton(list, -1));
            Assert.True(UniversalInject.WhoseIs(list, 145, 25).Vanilla);
        }

        [Fact]
        public void The_first_entry_with_the_descriptor_wins_as_it_did()
        {
            var first = Entry("First", 145, 25);
            var list = new List<ModelEntry> { first, Entry("Second", 146, 25) };

            Assert.Same(first, UniversalInject.EntryForDescriptor(list, 25));
        }
    }
}
