using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // THE SWEEP'S TWELVE LINES WENT TO PAWNS THAT WERE NEVER STRAY (2026-12-26).
    //
    //   [Uni][SWEEP] 'AttackHelicopter' manager#0: rescued 1 stray slot(s) off a foreign skeleton (1 slot(s) carry desc 39)
    //   [Uni][SWEEP] 'SailFrigate' manager#0: rescued 1 stray slot(s) off a foreign skeleton (1 slot(s) carry desc 8)
    //   ... six of each in the session of 2026-12-25, then the cap of twelve, then nothing for the rest of the session.
    //
    // One slot carries the descriptor and it is the one "rescued": the pawn the hook was handling at that moment. The
    // sweep runs inside the hook, after ForceOurSkeleton has changed the hook's boxed COPY and before the pose handler
    // writes the copy back, so for a pawn the game makes on the donor's skeleton the array still shows the donor's
    // skeleton on every sweep. It was counted as a stray each time, and a real stale slot (the ghost donor the sweep
    // exists for) would have found the log's allowance spent.
    //
    // The slot type carries the member names the plugin reads by reflection; no test builds PawnFast accessors for a
    // type with these members, so RescueStraySlots takes the reflection path here (as in TurretAimLayerTests).
    public class PoseSweepTests
    {
        struct Pose { public uint AnimationId; public float Weight; public float Time; }
        struct Slot { public int PawnDescriptorId; public int SkeletonId; public Pose Pose0; }

        const int OurSkeleton = 149, DonorSkeleton = 40, Desc = 39;   // the AttackHelicopter's, as logged: `skelId 40 -> 149 (descId 39)`
        const int DonorClip = 7001;
        static ModelEntry Helicopter() => new ModelEntry { resourceName = "AttackHelicopter", skeletonId = OurSkeleton, descId = Desc };

        // every pawn arrives playing the donor's clip, half blended, part-way through
        static Slot S(int desc, int skel) => new Slot { PawnDescriptorId = desc, SkeletonId = skel, Pose0 = new Pose { AnimationId = DonorClip, Weight = 0.5f, Time = 0.25f } };

        [Fact]
        public void The_pawn_the_hook_is_handling_is_put_on_our_skeleton_and_not_counted_as_a_stray()
        {
            var slots = new[] { S(7, 181), S(Desc, DonorSkeleton) };   // another model's pawn; ours, as the game just wrote it

            int strays = UniversalInject.RescueStraySlots(slots, 2, Helicopter(), hookArray: slots, hookSlot: 1, out int seen);

            Assert.Equal(0, strays);                              // was 1, on every sweep, for a pawn the hook handles every frame
            Assert.Equal(1, seen);
            Assert.Equal(OurSkeleton, slots[1].SkeletonId);       // still written, as before: the handler's write-back follows
            Assert.Equal(181, slots[0].SkeletonId);               // another descriptor is not ours to touch
        }

        [Fact]
        public void A_stale_slot_beside_the_hooks_own_pawn_is_the_one_stray()
        {
            // The ghost donor: a slot the game wrote once and never re-adds, still on the donor's skeleton.
            var slots = new[] { S(Desc, DonorSkeleton), S(7, 181), S(Desc, DonorSkeleton), S(Desc, OurSkeleton) };

            int strays = UniversalInject.RescueStraySlots(slots, 4, Helicopter(), hookArray: slots, hookSlot: 2, out int seen);

            Assert.Equal(1, strays);                              // slot 0; slot 2 is the hook's own, slot 3 is already ours
            Assert.Equal(3, seen);
            Assert.Equal(OurSkeleton, slots[0].SkeletonId);
            Assert.Equal(OurSkeleton, slots[2].SkeletonId);
        }

        [Fact]
        public void A_rescued_slot_of_an_animated_model_is_given_full_weight_and_keeps_its_time()
        {
            var e = Helicopter(); e.animId = 257143;
            var slots = new[] { S(Desc, DonorSkeleton), S(Desc, OurSkeleton) };

            Assert.Equal(1, UniversalInject.RescueStraySlots(slots, 2, e, hookArray: null, hookSlot: -1, out _));

            Assert.Equal(257143u, slots[0].Pose0.AnimationId);
            Assert.Equal(1f, slots[0].Pose0.Weight);
            Assert.Equal(0.25f, slots[0].Pose0.Time);             // no clip restart on a rescue
            Assert.Equal(0.5f, slots[1].Pose0.Weight);            // a slot already on our skeleton is not touched
        }

        [Fact]
        public void The_same_slot_number_in_another_managers_buffer_is_a_stray()
        {
            // The sweep walks every known manager; the hook's pawn is one slot of ONE of them.
            var hookBuffer = new[] { S(Desc, DonorSkeleton) };
            var battleBuffer = new[] { S(Desc, DonorSkeleton) };

            Assert.Equal(1, UniversalInject.RescueStraySlots(battleBuffer, 1, Helicopter(), hookArray: hookBuffer, hookSlot: 0, out int seen));
            Assert.Equal(1, seen);
            Assert.Equal(OurSkeleton, battleBuffer[0].SkeletonId);
            Assert.Equal(DonorSkeleton, hookBuffer[0].SkeletonId);   // not swept by this call
        }

        [Fact]
        public void Slots_past_the_live_count_are_not_read()
        {
            var slots = new[] { S(Desc, OurSkeleton), S(Desc, DonorSkeleton) };   // slot 1 is beyond pawnCount: last frame's leftovers

            Assert.Equal(0, UniversalInject.RescueStraySlots(slots, 1, Helicopter(), hookArray: slots, hookSlot: 0, out int seen));
            Assert.Equal(1, seen);
            Assert.Equal(DonorSkeleton, slots[1].SkeletonId);
        }
    }
}
