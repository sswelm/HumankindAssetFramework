using System;
using System.Collections.Generic;
using BepInEx.Logging;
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
    // The game fills the four slots once, when it makes the pawn (PresentationSubPawn.InitAmpliAnimation, decompiled):
    // a slot per RotationTransformInfo first, `AxisIndex = 1`, bone = `addon.Skeleton.GetBoneIndex(<donor bone name>)`;
    // then a slot per WheelInfo, `AxisIndex = 0`; the rest `AxisIndex = 0, SkeletonBoneIndex = 65535`. InfantryTanks'
    // pawn was made on OUR skeleton (skel 170 is ours), which has no bone of the donor's name: -1, the 0xFFFFFFFF
    // that Turretize repoints. The half-track's was made on the DONOR's skeleton (skel 36, 45 bones; ForceOurSkeleton
    // moves it to ours each frame), so its heading arrived as donor bone 1 — and the old rule zeroed every slot with
    // a real index. The Turret bone could be named in the Animation Lab and nothing would ever turn.
    //
    // On the half-track's baked skeleton (AntiTankHalftrack_Skeleton, 118 bones: 0 VehicleRig, 1 b000_Root, 2..49 the
    // right track's links L00..L47, 50..97 the left track's, 98 b097_Turret, 99 b098_Gun, 100.. the wheels) bone 1 is
    // the Root and bones 35, 36 and 40 are links L33, L34 and L38 of the right track.
    //
    // The structs carry the member names the plugin reflects on, with the game's own types (uint, uint, float), and
    // the entry is a boxed STRUCT as the game's PawnEntry is. Every test sets elevWroteSlot3 itself: it is the one
    // piece of state the functions read that is not an argument, and no other test class touches it.
    public class TurretAimLayerTests
    {
        struct Rot { public uint SkeletonBoneIndex; public uint AxisIndex; public float Angle; }
        struct Entry { public Rot BoneRotation0, BoneRotation1, BoneRotation2, BoneRotation3; }

        const uint NoBone = 4294967295u;   // (uint)-1: GetBoneIndex found no such name
        const uint Unused = 65535u;        // the game's own filler for a slot it does not use
        const int HalfTrackTurret = 98;    // b097_Turret

        static Rot R(uint bone, uint axis, float angle) => new Rot { SkeletonBoneIndex = bone, AxisIndex = axis, Angle = angle };

        static ModelEntry Turreted(string name, int turretIdx, int turretAxis = -1)
            => new ModelEntry { resourceName = name, turretBone = "Turret", turretBoneIdx = turretIdx, turretAxis = turretAxis };

        static Entry HalfTrackSlots(float heading) => new Entry
        {
            BoneRotation0 = R(1, 1, heading),      // logged with ang=0: it reads 0 until the unit aims
            BoneRotation1 = R(36, 0, 6882.1f),
            BoneRotation2 = R(40, 0, 6881.8f),
            BoneRotation3 = R(35, 0, 7464.2f),
        };

        static Entry Turretize(Entry entry, ModelEntry e, bool elevationWrote = false)
        {
            object boxed = entry;
            UniversalInject.elevWroteSlot3 = elevationWrote;
            try { UniversalInject.TurretizeAimLayer(boxed, e); } finally { UniversalInject.elevWroteSlot3 = false; }
            return (Entry)boxed;
        }

        static Entry Clear(Entry entry, bool elevationWrote)
        {
            object boxed = entry;
            UniversalInject.elevWroteSlot3 = elevationWrote;
            try { UniversalInject.ClearAimLayer(boxed); } finally { UniversalInject.elevWroteSlot3 = false; }
            return (Entry)boxed;
        }

        // ---- the half-track, slot for slot as logged ----
        [Fact]
        public void A_heading_that_arrives_on_a_donor_bone_is_moved_to_the_turret_and_the_donor_wheels_are_stopped()
        {
            var got = Turretize(HalfTrackSlots(37.5f), Turreted("HalfTrackRow", HalfTrackTurret));

            Assert.Equal(98u, got.BoneRotation0.SkeletonBoneIndex);   // was left on bone 1 (the Root) with its angle zeroed
            Assert.Equal(1u, got.BoneRotation0.AxisIndex);            // turretAxis -1 = keep the game's axis
            Assert.Equal(37.5f, got.BoneRotation0.Angle);             // the game's aim, untouched
            Assert.Equal(0f, got.BoneRotation1.Angle);                // link L34 of the right track
            Assert.Equal(0f, got.BoneRotation2.Angle);                // link L38
            Assert.Equal(0f, got.BoneRotation3.Angle);                // link L33
            Assert.Equal(36u, got.BoneRotation1.SkeletonBoneIndex);   // zeroed, not repointed: nothing of ours rolls
        }

        // ---- the control: the shape that already worked comes out exactly as before ----
        [Fact]
        public void A_heading_that_arrives_with_no_bone_still_goes_to_the_turret()
        {
            var got = Turretize(new Entry
            {
                BoneRotation0 = R(NoBone, 1, 20f),
                BoneRotation1 = R(NoBone, 0, 911f),
                BoneRotation2 = R(NoBone, 0, 912f),
                BoneRotation3 = R(NoBone, 0, 0f),
            }, Turreted("InfantryTanksRow", 88));

            Assert.Equal(88u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(1u, got.BoneRotation0.AxisIndex);
            Assert.Equal(20f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(NoBone, got.BoneRotation1.SkeletonBoneIndex);
        }

        [Theory]
        [InlineData(0)]   // the pitch of an artillery barrel
        [InlineData(2)]
        public void The_axis_dial_reaches_a_donor_indexed_heading_too(int dial)
        {
            var got = Turretize(HalfTrackSlots(37.5f), Turreted("AxisDialRow" + dial, HalfTrackTurret, turretAxis: dial));

            Assert.Equal(98u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal((uint)dial, got.BoneRotation0.AxisIndex);
            Assert.Equal(37.5f, got.BoneRotation0.Angle);
        }

        // ---- a donor index that happens to be the turret's own number means nothing either ----
        [Theory]
        [InlineData(-1)]
        [InlineData(0)]   // the dial at 0 must not make an axis-0 donor wheel look like "ours already"
        [InlineData(2)]
        public void A_donor_wheel_whose_number_happens_to_be_the_turrets_is_stopped(int dial)
        {
            var got = Turretize(new Entry
            {
                BoneRotation0 = R(1, 1, 10f),
                BoneRotation1 = R(98, 0, 6882.1f),
                BoneRotation2 = R(Unused, 0, 0f),
                BoneRotation3 = R(98, 0, 7464.2f),          // and in slot 3, on a frame the elevation did not write
            }, Turreted("CollisionRow" + dial, HalfTrackTurret, turretAxis: dial));

            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation3.Angle);
            Assert.Equal(10f, got.BoneRotation0.Angle);
            Assert.Equal(98u, got.BoneRotation0.SkeletonBoneIndex);
        }

        [Fact]
        public void A_heading_whose_donor_number_happens_to_be_the_turrets_still_gets_the_axis_dial()
        {
            var got = Turretize(new Entry
            {
                BoneRotation0 = R(98, 1, 10f),
                BoneRotation1 = R(Unused, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f),
            }, Turreted("HeadingCollisionRow", HalfTrackTurret, turretAxis: 2));

            Assert.Equal(98u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(2u, got.BoneRotation0.AxisIndex);
            Assert.Equal(10f, got.BoneRotation0.Angle);
        }

        // ---- two rotation transforms on the donor: one turret takes one heading ----
        [Fact]
        public void Only_the_first_heading_goes_to_the_turret()
        {
            // The engine applies every slot that names a bone, one after the other (ApplyBoneRotation), so two
            // headings on the one turret bone would turn it by both angles.
            var got = Turretize(new Entry
            {
                BoneRotation0 = R(NoBone, 1, 30f),
                BoneRotation1 = R(NoBone, 1, 200f),
                BoneRotation2 = R(7, 1, 45f),
                BoneRotation3 = R(NoBone, 0, 500f),
            }, Turreted("TwoHeadingsRow", 88));

            Assert.Equal(88u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(30f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(NoBone, got.BoneRotation1.SkeletonBoneIndex);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(7u, got.BoneRotation2.SkeletonBoneIndex);
            Assert.Equal(0f, got.BoneRotation3.Angle);
        }

        // ---- the gun elevation: slot 3, on the frames it wrote it ----
        [Fact]
        public void The_gun_elevation_is_kept_on_the_frame_it_was_written_and_only_then()
        {
            var slots = new Entry
            {
                BoneRotation0 = R(1, 1, 10f),
                BoneRotation1 = R(36, 0, 500f), BoneRotation2 = R(40, 0, 500f),
                BoneRotation3 = R(98, 0, -12.8f),          // ApplyGunElevation: the turret bone, a pitch axis
            };

            var wrote = Turretize(slots, Turreted("ElevationRow", HalfTrackTurret), elevationWrote: true);
            Assert.Equal(-12.8f, wrote.BoneRotation3.Angle);
            Assert.Equal(98u, wrote.BoneRotation3.SkeletonBoneIndex);
            Assert.Equal(0u, wrote.BoneRotation3.AxisIndex);
            Assert.Equal(98u, wrote.BoneRotation0.SkeletonBoneIndex);   // and the heading still reaches the turret
            Assert.Equal(0f, wrote.BoneRotation1.Angle);                // the flag is slot 3's alone

            // The same values on a frame the elevation did not write are the game's: a donor wheel there is stopped.
            var didNot = Turretize(slots, Turreted("ElevationRow", HalfTrackTurret), elevationWrote: false);
            Assert.Equal(0f, didNot.BoneRotation3.Angle);
        }

        [Fact]
        public void An_elevation_that_pitches_about_axis_one_is_not_taken_for_the_heading()
        {
            var got = Turretize(new Entry
            {
                BoneRotation0 = R(Unused, 0, 0f), BoneRotation1 = R(Unused, 0, 0f), BoneRotation2 = R(Unused, 0, 0f),
                BoneRotation3 = R(98, 1, -12.8f),
            }, Turreted("ElevationAxisOneRow", HalfTrackTurret, turretAxis: 2), elevationWrote: true);

            Assert.Equal(1u, got.BoneRotation3.AxisIndex);   // the dial is the heading's, not the elevation's
            Assert.Equal(-12.8f, got.BoneRotation3.Angle);
        }

        // ---- a Turret bone name that matches nothing ----
        [Fact]
        public void A_turret_bone_that_was_not_found_still_stops_every_donor_angle()
        {
            // It used to fall back to SanitizeAimLayer, which leaves every real bone index alone: the turret stood
            // still AND the donor's wheels kept turning three track links, on exactly the mistake a typed name invites.
            var got = Turretize(HalfTrackSlots(37.5f), Turreted("NotFoundRow", turretIdx: -1));

            Assert.Equal(0f, got.BoneRotation0.Angle);                // a heading with nowhere to go must not turn the Root
            Assert.Equal(1u, got.BoneRotation0.SkeletonBoneIndex);    // and nothing is repointed at bone "-1"
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(0f, got.BoneRotation3.Angle);
        }

        // ---- the name: found by a part of the baked bone name; a name that matches nothing is said aloud, once ----
        sealed class Bone { public string Name; }
        sealed class Skeleton { public Bone[] BoneInfos; }
        static Skeleton HalfTrackLikeSkeleton() => new Skeleton
        {
            BoneInfos = new[] { new Bone { Name = "VehicleRig" }, new Bone { Name = "b000_Root" }, new Bone { Name = "b001_Track_00_R_L00" },
                                new Bone { Name = "b097_Turret" }, new Bone { Name = "b098_Gun" } },
        };

        [Fact]
        public void The_turret_bone_is_found_by_a_part_of_its_baked_name()
        {
            var e = new ModelEntry { resourceName = "ResolveRow", turretBone = "turret", skeleton = HalfTrackLikeSkeleton() };   // turretBoneIdx starts unresolved

            var got = Turretize(HalfTrackSlots(37.5f), e);

            Assert.Equal(3, e.turretBoneIdx);
            Assert.Equal(3u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(37.5f, got.BoneRotation0.Angle);
        }

        [Fact]
        public void A_turret_bone_name_that_matches_nothing_warns_once_and_stops_the_donor_angles()
        {
            if (Plugin.Log == null) Plugin.Log = new ManualLogSource("test");
            var e = new ModelEntry { resourceName = "ResolveMissRow", turretBone = "Turet", skeleton = HalfTrackLikeSkeleton() };
            var warnings = new List<string>();
            EventHandler<LogEventArgs> h = (s, a) =>
            {
                if ((a.Level & LogLevel.Warning) == 0) return;
                var msg = a.Data?.ToString() ?? "";
                if (msg.Contains("ResolveMissRow")) warnings.Add(msg);   // this test's own subject: Plugin.Log is process-wide
            };
            Plugin.Log.LogEvent += h;
            Entry got;
            try { Turretize(HalfTrackSlots(37.5f), e); got = Turretize(HalfTrackSlots(37.5f), e); }
            finally { Plugin.Log.LogEvent -= h; }

            Assert.Equal(-1, e.turretBoneIdx);
            Assert.Single(warnings);                 // a warning, not a verbose line; once, not per pawn per frame
            Assert.Contains("'Turet'", warnings[0]);
            Assert.Equal(0f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation3.Angle);
        }

        // ---- the rule alone, every branch ----
        [Theory]
        // axis, elevSlot, headingTaken, turretFound, expected
        [InlineData(1L, false, false, true,  (int)UniversalInject.AimSlot.Turret)]   // the heading
        [InlineData(0L, false, false, true,  (int)UniversalInject.AimSlot.Zero)]     // a wheel's roll, or an unused slot
        [InlineData(2L, false, false, true,  (int)UniversalInject.AimSlot.Zero)]     // an axis the game never streams
        [InlineData(1L, false, true,  true,  (int)UniversalInject.AimSlot.Zero)]     // a second heading
        [InlineData(1L, false, false, false, (int)UniversalInject.AimSlot.Zero)]     // a heading with no turret to go to
        [InlineData(0L, true,  false, true,  (int)UniversalInject.AimSlot.Leave)]    // the elevation's write
        [InlineData(1L, true,  false, true,  (int)UniversalInject.AimSlot.Leave)]    // the elevation's write, whatever its axis
        [InlineData(1L, true,  true,  false, (int)UniversalInject.AimSlot.Leave)]    // the elevation's write, whatever else holds
        public void The_rule_for_one_slot(long axis, bool elevSlot, bool headingTaken, bool turretFound, int expected)
            => Assert.Equal((UniversalInject.AimSlot)expected, UniversalInject.TurretSlotRule(axis, elevSlot, headingTaken, turretFound));

        // ---- the flag is per pawn: every call of the elevation starts by taking it down ----
        [Fact]
        public void The_elevation_takes_its_flag_down_before_anything_else()
        {
            // A pawn of a model without an elevation follows one whose elevation wrote: the flag must not carry over,
            // or that pawn's slot 3 (a donor wheel, on the half-track) would be left alone for a frame.
            UniversalInject.elevWroteSlot3 = true;
            try
            {
                UniversalInject.ApplyGunElevation(new ModelEntry { resourceName = "NoElevationRow", gunElevMax = 0f }, (object)HalfTrackSlots(0f));
                Assert.False(UniversalInject.elevWroteSlot3);
            }
            finally { UniversalInject.elevWroteSlot3 = false; }
        }

        [Fact]
        public void The_elevations_write_raises_the_flag_and_survives_both_aim_layer_functions()
        {
            // The real write, then the real consumers, as one frame runs them for one pawn.
            var e = Turreted("ElevationWriteRow", HalfTrackTurret);
            e.gunElevMax = 20f; e.gunElevBoneIdx = 98; e.gunElevAxis = 0;
            try
            {
                object turretized = HalfTrackSlots(37.5f);
                UniversalInject.elevWroteSlot3 = false;
                UniversalInject.WriteGunElevation(turretized, e, -12.8f);
                Assert.True(UniversalInject.elevWroteSlot3);
                UniversalInject.TurretizeAimLayer(turretized, e);
                var t = (Entry)turretized;
                Assert.Equal(98u, t.BoneRotation3.SkeletonBoneIndex);   // was the donor wheel on bone 35
                Assert.Equal(-12.8f, t.BoneRotation3.Angle);
                Assert.Equal(98u, t.BoneRotation0.SkeletonBoneIndex);
                Assert.Equal(37.5f, t.BoneRotation0.Angle);

                object cleared = HalfTrackSlots(37.5f);
                UniversalInject.elevWroteSlot3 = false;
                UniversalInject.WriteGunElevation(cleared, e, -12.8f);
                UniversalInject.ClearAimLayer(cleared);
                var c = (Entry)cleared;
                Assert.Equal(-12.8f, c.BoneRotation3.Angle);
                Assert.Equal(0f, c.BoneRotation0.Angle);
            }
            finally { UniversalInject.elevWroteSlot3 = false; }
        }

        // ---- Clear aim layer ----
        [Fact]
        public void Clear_zeroes_all_four_slots_of_the_half_track()
        {
            var got = Clear(HalfTrackSlots(37.5f), elevationWrote: false);

            Assert.Equal(0f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Equal(0f, got.BoneRotation3.Angle);   // the donor wheel on link L33: "slot 3 of a model with an elevation" kept it
            Assert.Equal(35u, got.BoneRotation3.SkeletonBoneIndex);
        }

        [Fact]
        public void Clear_keeps_slot_three_on_the_frame_the_elevation_wrote_it()
        {
            var slots = HalfTrackSlots(37.5f);
            slots.BoneRotation3 = R(99, 0, -12.8f);       // b098_Gun, written by ApplyGunElevation this frame

            var got = Clear(slots, elevationWrote: true);

            Assert.Equal(-12.8f, got.BoneRotation3.Angle);   // the 2026-08-22 fix stands
            Assert.Equal(0f, got.BoneRotation0.Angle);
            Assert.Equal(0f, got.BoneRotation1.Angle);
            Assert.Equal(0f, got.BoneRotation2.Angle);
        }
    }
}
