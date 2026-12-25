using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // THE TURRET THAT COULD NOT BE CONFIGURED (2026-12-25). The half-track's live pawn, as the plugin logged it:
    //
    //   [PawnLive] AntiTankHalftrack desc=25 skel=36 | BR0 bone=1 axis=1 ang=0 | BR1 bone=36 axis=0 ang=6882,1
    //                                                | BR2 bone=40 axis=0 ang=6881,8 | BR3 bone=35 axis=0 ang=7464,2
    //
    // and a tank whose turret does track:
    //
    //   [PawnLive] InfantryTanks desc=79 skel=170 | BR0 bone=4294967295 axis=1 ... | BR1-3 bone=4294967295 axis=0
    //
    // The game fills the four slots once, when it makes the pawn (PresentationPawn's init, decompiled): a slot per
    // RotationTransformInfo first, `AxisIndex = 1`, bone = `addon.Skeleton.GetBoneIndex(<donor bone name>)`; then a
    // slot per WheelInfo, `AxisIndex = 0`; the rest `AxisIndex = 0, SkeletonBoneIndex = 65535`. InfantryTanks' pawn
    // was made on OUR skeleton (skel 170 is ours), which has no bone of the donor's name: -1, the 0xFFFFFFFF that
    // Turretize repoints. The half-track's was made on the DONOR's skeleton (skel 36; ForceOurSkeleton moves it to
    // ours each frame), so its heading arrived as donor bone 1 — and the old rule zeroed every slot with a real
    // index. The Turret bone could be named in the Animation Lab and nothing would ever turn.
    //
    // The structs carry the member names the plugin reflects on, with the game's own types (uint, uint, float), and
    // the entry is a boxed STRUCT as the game's PawnEntry is.
    public class TurretAimLayerTests
    {
        struct Rot { public uint SkeletonBoneIndex; public uint AxisIndex; public float Angle; }
        struct Entry { public Rot BoneRotation0, BoneRotation1, BoneRotation2, BoneRotation3; }

        const uint NoBone = 4294967295u;   // (uint)-1: GetBoneIndex found no such name
        const uint Unused = 65535u;        // the game's own filler for a slot it does not use

        static Rot R(uint bone, uint axis, float angle) => new Rot { SkeletonBoneIndex = bone, AxisIndex = axis, Angle = angle };

        static ModelEntry Turreted(string name, int turretIdx, int turretAxis = -1, float gunElevMax = 0f)
            => new ModelEntry { resourceName = name, turretBone = "Turret", turretBoneIdx = turretIdx, turretAxis = turretAxis, gunElevMax = gunElevMax };

        static Entry Run(Entry entry, ModelEntry e)
        {
            object boxed = entry;
            UniversalInject.TurretizeAimLayer(boxed, e);
            return (Entry)boxed;
        }

        // ---- the half-track, slot for slot as logged (the heading given an angle: it reads 0 until the unit aims) ----
        [Fact]
        public void A_heading_that_arrives_on_a_donor_bone_is_moved_to_the_turret_and_the_donor_wheels_are_stopped()
        {
            var got = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 37.5f),
                BoneRotation1 = R(36, 0, 6882.1f),
                BoneRotation2 = R(40, 0, 6881.8f),
                BoneRotation3 = R(35, 0, 7464.2f),
            }, Turreted("HalfTrackRow", turretIdx: 19));

            Assert.Equal(19u, got.BoneRotation0.SkeletonBoneIndex);   // was left on bone 1 (Wheel_00) with its angle zeroed
            Assert.Equal(1u, got.BoneRotation0.AxisIndex);            // turretAxis -1 = keep the game's axis
            Assert.Equal(37.5f, got.BoneRotation0.Angle);             // the game's aim, untouched
            // The wheels: bones 36, 40 and 35 are links 15, 19 and 14 of the right track on this rig.
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(0f, got.BoneRotation3.Angle);
            Assert.Equal(36u, got.BoneRotation1.SkeletonBoneIndex);   // zeroed, not repointed: nothing of ours rolls
        }

        // ---- the control: the shape that already worked must come out exactly as before ----
        [Fact]
        public void A_heading_that_arrives_with_no_bone_still_goes_to_the_turret()
        {
            var got = Run(new Entry
            {
                BoneRotation0 = R(NoBone, 1, 20f),
                BoneRotation1 = R(NoBone, 0, 911f),
                BoneRotation2 = R(NoBone, 0, 912f),
                BoneRotation3 = R(NoBone, 0, 0f),
            }, Turreted("InfantryTanksRow", turretIdx: 88));

            Assert.Equal(88u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(1u, got.BoneRotation0.AxisIndex);
            Assert.Equal(20f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(NoBone, got.BoneRotation1.SkeletonBoneIndex);
        }

        [Fact]
        public void The_axis_dial_reaches_a_donor_indexed_heading_too()
        {
            var got = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 37.5f),
                BoneRotation1 = R(Unused, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f),
            }, Turreted("AxisDialRow", turretIdx: 19, turretAxis: 2));

            Assert.Equal(19u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(2u, got.BoneRotation0.AxisIndex);
            Assert.Equal(37.5f, got.BoneRotation0.Angle);
        }

        // ---- slot 3 on the turret bone: the gun elevation's own write survives; a donor wheel there does not ----
        [Fact]
        public void The_gun_elevation_on_the_turret_bone_is_kept()
        {
            var got = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 10f),
                BoneRotation1 = R(36, 0, 500f), BoneRotation2 = R(40, 0, 500f),
                BoneRotation3 = R(19, 0, -12.8f),                        // ApplyGunElevation: turret bone, pitch axis
            }, Turreted("ElevationRow", turretIdx: 19, gunElevMax: 20f));

            Assert.Equal(-12.8f, got.BoneRotation3.Angle);
            Assert.Equal(19u, got.BoneRotation3.SkeletonBoneIndex);
            Assert.Equal(0u, got.BoneRotation3.AxisIndex);
            Assert.Equal(19u, got.BoneRotation0.SkeletonBoneIndex);      // and the heading still reaches the turret
        }

        [Fact]
        public void A_donor_wheel_whose_number_happens_to_be_the_turrets_is_stopped()
        {
            // No gun elevation on this model, so nothing of ours writes a roll onto the turret bone: an axis-0 slot
            // there is a donor wheel whose index collides with ours. The old rule left it ("unless it happens to BE
            // our turret"), and the turret would have rolled like a wheel with every tile driven.
            var got = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 10f),
                BoneRotation1 = R(19, 0, 6882.1f),
                BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f),
            }, Turreted("CollisionRow", turretIdx: 19));

            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(10f, got.BoneRotation0.Angle);
        }

        // The elevation's claim is slot 3 of a model WITH an elevation, and nothing wider: the same collision is
        // stopped in slot 3 of a model without one, and in any other slot of a model with one.
        [Fact]
        public void The_elevations_claim_is_slot_three_of_a_model_with_an_elevation_only()
        {
            var noElevation = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 10f), BoneRotation1 = R(Unused, 0, 0f), BoneRotation2 = R(Unused, 0, 0f),
                BoneRotation3 = R(19, 0, 7464.2f),
            }, Turreted("CollisionSlot3Row", turretIdx: 19));
            Assert.Equal(0f, noElevation.BoneRotation3.Angle);

            var otherSlot = Run(new Entry
            {
                BoneRotation0 = R(1, 1, 10f), BoneRotation1 = R(19, 0, 6882.1f), BoneRotation2 = R(Unused, 0, 0f),
                BoneRotation3 = R(19, 0, -12.8f),
            }, Turreted("CollisionWithElevationRow", turretIdx: 19, gunElevMax: 20f));
            Assert.Equal(0f, otherSlot.BoneRotation1.Angle);
            Assert.Equal(-12.8f, otherSlot.BoneRotation3.Angle);
        }

        // ---- the rule alone, every branch ----
        [Theory]
        // bone,      axis, turretIdx, turretAxis, elevSlot, rotorSlot, expected
        [InlineData(4294967295L, 1, 19, -1, false, false, (int)UniversalInject.AimSlot.Turret)]   // no bone, heading: what Turretize was written for
        [InlineData(-1L,         1, 19, -1, false, false, (int)UniversalInject.AimSlot.Turret)]   // the same, read as a signed value
        [InlineData(4294967295L, 0, 19, -1, false, false, (int)UniversalInject.AimSlot.Zero)]     // no bone, wheel roll
        [InlineData(65535L,      0, 19, -1, false, false, (int)UniversalInject.AimSlot.Zero)]     // the game's unused slot (angle is 0 already)
        [InlineData(1L,          1, 19, -1, false, false, (int)UniversalInject.AimSlot.Turret)]   // donor bone, heading: THE HALF-TRACK
        [InlineData(36L,         0, 19, -1, false, false, (int)UniversalInject.AimSlot.Zero)]     // donor bone, wheel roll
        [InlineData(36L,         2, 19, -1, false, false, (int)UniversalInject.AimSlot.Zero)]     // donor bone, an axis the game never streams
        [InlineData(19L,         1, 19, -1, false, false, (int)UniversalInject.AimSlot.Leave)]    // already on the turret, the game's axis kept
        [InlineData(19L,         1, 19,  2, false, false, (int)UniversalInject.AimSlot.Turret)]   // already on the turret, the dial not yet applied
        [InlineData(19L,         2, 19,  2, false, false, (int)UniversalInject.AimSlot.Leave)]    // already on the turret about the dialled axis
        [InlineData(19L,         0, 19, -1, false, false, (int)UniversalInject.AimSlot.Zero)]     // a donor wheel colliding with the turret's number
        [InlineData(19L,         0, 19, -1, true,  false, (int)UniversalInject.AimSlot.Leave)]    // the gun elevation's slot
        [InlineData(19L,         1, 19,  2, true,  false, (int)UniversalInject.AimSlot.Leave)]    // the gun elevation's slot, whatever its axis
        [InlineData(5L,          1, 19, -1, false, true,  (int)UniversalInject.AimSlot.Zero)]     // a rotor-trim line: ours, not the game's heading (as before)
        [InlineData(4294967295L, 1, 19, -1, false, true,  (int)UniversalInject.AimSlot.Turret)]   // no bone in a rotor slot: the dial resolved nothing (as before)
        public void The_rule_for_one_slot(long bone, long axis, int turretIdx, int turretAxis, bool elevSlot, bool rotorSlot, int expected)
            => Assert.Equal((UniversalInject.AimSlot)expected, UniversalInject.TurretSlotRule(bone, axis, turretIdx, turretAxis, elevSlot, rotorSlot));

        // ---- Clear aim layer: slot 3 is the elevation's only while the elevation's bone is in it ----
        [Theory]
        // slot, elevation configured, bone readable, bone, elevation bone, kept
        [InlineData(3, true,  true,  20L, 20, true)]     // the elevation's write: kept (the 2026-08-22 fix stands)
        [InlineData(3, true,  true,  35L, 20, false)]    // the half-track's BR3: a donor wheel on a track link — cleared
        [InlineData(3, true,  true,  35L, -2, false)]    // elevation bone not resolved yet (no bombard so far): cleared
        [InlineData(3, true,  true,  4294967295L, -1, false)]   // no bone in the slot, elevation bone not found: cleared, never "equal"
        [InlineData(3, true,  false, 0L,  20, true)]     // unreadable: leave the slot alone
        [InlineData(3, false, true,  20L, 20, false)]    // no elevation on the model: nothing is kept
        [InlineData(2, true,  true,  20L, 20, false)]    // only slot 3 is the elevation's
        public void Clear_keeps_slot_three_only_for_the_elevations_own_bone(int slot, bool elevConfigured, bool readable, long bone, int elevBone, bool kept)
            => Assert.Equal(kept, UniversalInject.AimClearKeeps(slot, elevConfigured, readable, bone, elevBone));
    }
}
