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
    // The structs carry the member names the plugin reflects on, with the game's own types (uint, uint, float).
    // The entry is boxed like the game's PawnEntry.
    //
    // One piece of shared state is read here: WriteGunElevation goes through SetBoneRotation, which takes the compiled
    // fast path when PawnFast.BRReady is set. Nothing in the unit suite sets it for a type with BoneRotation fields
    // (NationFlagRuntimeTests reaches PawnFast.EnsureInit, with a fake entry that has none), so these tests run the
    // reflection path. A fake elsewhere that HAS such fields would compile setters for its own type and send these
    // writes through them: give it a test collection shared with this class if one is ever added.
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
            UniversalInject.ApplyAimLayer(boxed, e, elevationWrote);
            return (Entry)boxed;
        }

        static Entry Clear(Entry entry, bool elevationWrote)
        {
            object boxed = entry;
            UniversalInject.ApplyAimLayer(boxed, new ModelEntry { clearAimLayer = true }, elevationWrote);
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

        // ---- which of the three a model gets (ApplyAimLayer): clear, else turret, else the light sanitize ----
        [Theory]
        // clear, fire, deploy, stateDriven, turret named, expected: 0 = cleared, 1 = turretized, 2 = sanitized
        [InlineData(true,  false, false, false, true,  0)]   // the explicit clear wins over a Turret bone
        [InlineData(true,  false, false, true,  true,  0)]   // ... on a state-driven model too
        [InlineData(false, true,  false, false, true,  0)]   // legacy Fire on attack, not state-driven: cleared
        [InlineData(false, false, true,  false, true,  0)]   // legacy Deploy when stopped, not state-driven: cleared
        [InlineData(false, true,  true,  true,  true,  1)]   // the legacy flags are ignored while State-driven is on
        [InlineData(false, false, false, false, true,  1)]   // a Turret bone and nothing else: the half-track
        [InlineData(false, false, false, true,  true,  1)]
        [InlineData(false, false, false, false, false, 2)]   // neither: a character, or the half-track before any setting
        [InlineData(false, true,  false, true,  false, 2)]   // state-driven with a stale legacy flag and no turret
        [InlineData(false, true,  false, false, false, 0)]
        public void The_clear_comes_first_then_the_turret_then_the_sanitize(bool clear, bool fire, bool deploy, bool stateDriven, bool turret, int expected)
        {
            var e = new ModelEntry
            {
                resourceName = "DispatchRow", clearAimLayer = clear, fireOnAttack = fire, deployOnStop = deploy, animStateDriven = stateDriven,
                turretBone = turret ? "Turret" : "", turretBoneIdx = turret ? HalfTrackTurret : -2,
            };

            var got = Turretize(HalfTrackSlots(37.5f), e);

            // The three leave different marks on the half-track's slots: the clear zeroes the heading where it is,
            // the turret moves it to bone 98, the sanitize leaves all four real bone numbers alone.
            int which = got.BoneRotation0.SkeletonBoneIndex == 98u ? 1
                      : got.BoneRotation0.Angle == 0f ? 0
                      : 2;
            Assert.Equal(expected, which);
            Assert.Equal(expected == 2 ? 6882.1f : 0f, got.BoneRotation1.Angle);   // the donor wheel on link L34
        }

        [Fact]
        public void The_sanitize_leaves_real_bone_numbers_alone_and_zeroes_only_a_roll_with_no_bone()
        {
            // What a model with neither setting gets, pinned so the half-track's first report stays explicable: the
            // donor's wheels on bones 36, 40 and 35 went straight through. (Not a rule this PR changes.)
            var plain = new ModelEntry { resourceName = "SanitizeRow" };
            var real = Turretize(HalfTrackSlots(37.5f), plain);
            Assert.Equal(37.5f, real.BoneRotation0.Angle);
            Assert.Equal(6882.1f, real.BoneRotation1.Angle);
            Assert.Equal(7464.2f, real.BoneRotation3.Angle);

            var noBone = Turretize(new Entry
            {
                BoneRotation0 = R(NoBone, 1, 20f), BoneRotation1 = R(NoBone, 0, 911f),
                BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f),
            }, plain);
            Assert.Equal(20f, noBone.BoneRotation0.Angle);    // a heading with no bone turns nothing: left
            Assert.Equal(0f, noBone.BoneRotation1.Angle);     // a roll with no bone: zeroed
        }

        // ---- a game update that changes the slot's shape: the bone cannot be written ----
        struct RotWithSignedBone { public int SkeletonBoneIndex; public uint AxisIndex; public float Angle; }
        struct EntryWithSignedBone { public RotWithSignedBone BoneRotation0, BoneRotation1, BoneRotation2, BoneRotation3; }

        [Fact]
        public void A_heading_whose_bone_cannot_be_rewritten_is_zeroed_not_left_on_the_donor_bone()
        {
            // The plugin writes a boxed uint, which a field of another type refuses. The heading must then not stay
            // live on the donor's bone number (the Root, on the half-track) and must not get the axis dial there.
            if (Plugin.Log == null) Plugin.Log = new ManualLogSource("test");
            var e = Turreted("BoneWriteFailsRow", HalfTrackTurret, turretAxis: 0);
            var warnings = new List<string>();
            EventHandler<LogEventArgs> h = (s, a) =>
            {
                if ((a.Level & LogLevel.Warning) == 0) return;
                var msg = a.Data?.ToString() ?? "";
                if (msg.Contains("BoneWriteFailsRow")) warnings.Add(msg);
            };
            object boxed = new EntryWithSignedBone
            {
                BoneRotation0 = new RotWithSignedBone { SkeletonBoneIndex = 1, AxisIndex = 1, Angle = 37.5f },
                BoneRotation1 = new RotWithSignedBone { SkeletonBoneIndex = 7, AxisIndex = 1, Angle = 45f },
                BoneRotation2 = new RotWithSignedBone { SkeletonBoneIndex = 36, AxisIndex = 0, Angle = 6882.1f },
                BoneRotation3 = new RotWithSignedBone { SkeletonBoneIndex = 65535, AxisIndex = 0, Angle = 0f },
            };
            Plugin.Log.LogEvent += h;
            try { UniversalInject.ApplyAimLayer(boxed, e, false); UniversalInject.ApplyAimLayer(boxed, e, false); }
            finally { Plugin.Log.LogEvent -= h; }

            var got = (EntryWithSignedBone)boxed;
            Assert.Equal(0f, got.BoneRotation0.Angle);
            Assert.Equal(1, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(1u, got.BoneRotation0.AxisIndex);        // no dial on a bone that is not the turret
            Assert.Equal(0f, got.BoneRotation1.Angle);            // still a second heading: zeroed
            Assert.Equal(0f, got.BoneRotation2.Angle);
            Assert.Single(warnings);                              // said aloud, once per model
        }

        // ---- the `[Turret]` line's word for how the heading arrived (the line itself is verbose-only) ----
        [Theory]
        [InlineData(4294967295L, "no bone")]             // GetBoneIndex found no such name on our skeleton
        [InlineData(-1L, "no bone")]                     // the same, read signed
        [InlineData(65535L, "no bone")]                  // the game's unused-slot filler
        [InlineData(1L, "donor bone 1")]                 // the half-track
        [InlineData(0L, "donor bone 0")]                 // bone 0 is a bone
        [InlineData(65534L, "donor bone 65534")]
        [InlineData(long.MinValue, "unreadable bone index")]
        public void The_log_names_how_the_heading_arrived(long from, string expected)
            => Assert.Equal(expected, UniversalInject.AimSlotSource(from));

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

        [Fact]
        public void A_pawn_with_no_elevation_reports_no_write()
        {
            Assert.False(UniversalInject.ApplyGunElevation(new ModelEntry { gunElevMax = 0f }, HalfTrackSlots(0f)));
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_successful_elevation_survives_the_aim_layer_for_its_pawn(bool clearAimLayer)
        {
            var e = Turreted("ElevationWriteRow", HalfTrackTurret);
            e.clearAimLayer = clearAimLayer;
            e.gunElevBoneIdx = 98;
            e.gunElevAxis = 0;
            object withElevation = HalfTrackSlots(37.5f);
            object withoutElevation = HalfTrackSlots(37.5f);

            bool wroteElevation = UniversalInject.WriteGunElevation(withElevation, e, -12.8f);
            Assert.True(wroteElevation);
            UniversalInject.ApplyAimLayer(withoutElevation, e, wroteElevation: false);
            UniversalInject.ApplyAimLayer(withElevation, e, wroteElevation);

            var got = (Entry)withElevation;
            Assert.Equal(98u, got.BoneRotation3.SkeletonBoneIndex);
            Assert.Equal(-12.8f, got.BoneRotation3.Angle);
            Assert.Equal(clearAimLayer ? 1u : 98u, got.BoneRotation0.SkeletonBoneIndex);
            Assert.Equal(clearAimLayer ? 0f : 37.5f, got.BoneRotation0.Angle);
            Assert.Equal(0f, ((Entry)withoutElevation).BoneRotation3.Angle);
        }

        struct RotationWithReadOnlyBone
        {
            public uint SkeletonBoneIndex => 35;
            public uint AxisIndex => 0;
            public float Angle;
        }

        struct EntryWithReadOnlyBone { public RotationWithReadOnlyBone BoneRotation3; }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_failed_elevation_write_leaves_the_donor_wheel_available_to_clear(bool clearAimLayer)
        {
            var e = Turreted("FailedElevationRow", HalfTrackTurret);
            e.clearAimLayer = clearAimLayer;
            e.gunElevBoneIdx = 98;
            object entry = new EntryWithReadOnlyBone { BoneRotation3 = new RotationWithReadOnlyBone { Angle = 7464.2f } };

            bool wroteElevation = UniversalInject.WriteGunElevation(entry, e, -12.8f);
            Assert.False(wroteElevation);
            Assert.Equal(7464.2f, ((EntryWithReadOnlyBone)entry).BoneRotation3.Angle);
            UniversalInject.ApplyAimLayer(entry, e, wroteElevation);

            Assert.Equal(0f, ((EntryWithReadOnlyBone)entry).BoneRotation3.Angle);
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

        // ---- donor bone numbers on a rig of ours: said once per model (2026-12-26) ----
        // The half-track before any setting: its pawn was made on the donor's skeleton, the sanitize leaves real bone
        // numbers alone, and the donor's wheels turned links L34, L38 and L33 of the right track with one verbose-only
        // line to show it. A skeleton of 118 bones, named so the line can be read against the real one.
        static Skeleton HalfTrackSkeleton()
        {
            var bones = new Bone[118];
            for (int i = 0; i < bones.Length; i++) bones[i] = new Bone { Name = "bone" + i };
            bones[1].Name = "b000_Root"; bones[35].Name = "b034_Track_00_R_L33"; bones[36].Name = "b035_Track_00_R_L34"; bones[40].Name = "b039_Track_00_R_L38";
            return new Skeleton { BoneInfos = bones };
        }
        static ModelEntry Animated(string name) => new ModelEntry { resourceName = name, animId = 257143, skeleton = HalfTrackSkeleton() };
        static ModelEntry Static(string name) => new ModelEntry { resourceName = name, skeleton = HalfTrackSkeleton() };   // animId -1: no clip of its own

        const string TheWheels = "(slot 1 bone 36 'b035_Track_00_R_L34' at 6882.1°, slot 2 bone 40 'b039_Track_00_R_L38' at 6881.8°, slot 3 bone 35 'b034_Track_00_R_L33' at 7464.2°)";

        [Fact]
        public void A_model_whose_donor_wheels_turn_its_own_bones_is_told_once_with_the_setting_that_stops_them()
        {
            var e = Animated("DonorAimHalfTrack");

            string said = UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, donorMade: true, now: 10f);

            Assert.NotNull(said);
            Assert.StartsWith("[Aim] 'DonorAimHalfTrack': ", said);
            Assert.Contains(TheWheels, said);                    // the heading on bone 1 reads 0: it is not listed
            Assert.Contains("tick 'Clear aim layer (artillery)'", said);   // the Animation Lab's own labels, letter for letter
            Assert.Contains("'Turret bone (aims at target)'", said);
            // the second pawn of the model, the same pawn a frame later, and the same pawn an hour later
            Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, 10f));
            Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, 10.016f));
            Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, 3610f));
        }

        [Fact]
        public void A_static_model_is_told_that_the_aim_layer_settings_do_nothing_for_it()
        {
            // The hook runs no aim-layer step for a static or frozen model: 'Clear aim layer' would be advice that
            // cannot work. The line says so instead.
            foreach (bool frozen in new[] { false, true })
            {
                var e = Static("DonorAimStatic" + frozen); e.freezeDonorAnim = frozen;

                string said = UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, 10f);

                Assert.NotNull(said);
                Assert.Contains(TheWheels, said);
                Assert.Contains("This model is static", said);
                Assert.Contains("'Clear aim layer (artillery)' and 'Turret bone (aims at target)' do nothing for it", said);
                Assert.DoesNotContain("tick 'Clear aim layer", said);
                Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, 20f));
            }
        }

        [Fact]
        public void A_pawn_on_our_own_skeleton_is_never_warned_about_and_does_not_use_up_the_models_line()
        {
            var e = Animated("DonorAimOwnSkeleton");
            // Real bone numbers on a pawn made on OUR skeleton are our own bones by name (socket bones): a genuine layer.
            Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, donorMade: false, now: 10f));
            Assert.False(e.donorAimSettled);
            Assert.NotNull(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, donorMade: true, now: 10f));
        }

        [Fact]
        public void A_pawn_without_matching_bones_does_not_hide_another_pawn_in_the_same_or_later_frame()
        {
            object slots = new Entry
            {
                BoneRotation0 = R(NoBone, 1, 20f), BoneRotation1 = R(NoBone, 0, 911f),     // GetBoneIndex found no such name
                BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 500f),      // the game's filler (500 is not the game's: 65535 names nothing whatever the angle)
            };

            foreach (float nextPawnAt in new[] { 10f, 11f })
            {
                var e = Animated("DonorAimNoBone");
                Assert.Null(UniversalInject.DonorAimWarning(slots, e, true, 10f));
                Assert.False(e.donorAimSettled);
                Assert.NotNull(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, nextPawnAt));
                Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(0f), e, true, nextPawnAt));
            }
        }

        [Fact]
        public void A_donor_number_past_the_end_of_our_skeleton_names_no_bone_of_ours()
        {
            // The engine applies a slot to the bone whose LocalIndex EQUALS the number (ApplyBoneRotation): on a rig of
            // 30 bones the donor's bones 36, 40 and 35 are nobody's.
            var e = Animated("DonorAimShortRig");
            var bones = new Bone[30];
            for (int i = 0; i < bones.Length; i++) bones[i] = new Bone { Name = "bone" + i };
            e.skeleton = new Skeleton { BoneInfos = bones };
            object slots = new Entry { BoneRotation0 = R(Unused, 0, 0f), BoneRotation1 = R(36, 0, 6882.1f), BoneRotation2 = R(40, 0, 6881.8f), BoneRotation3 = R(35, 0, 7464.2f) };

            Assert.Null(UniversalInject.DonorAimWarning(slots, e, true, 10f));
            Assert.False(e.donorAimSettled);
        }

        [Fact]
        public void A_slot_on_a_bone_of_ours_that_still_reads_zero_is_watched_once_a_second_until_it_turns()
        {
            var e = Animated("DonorAimWatched");
            Entry parked = new Entry { BoneRotation0 = R(1, 1, 0f), BoneRotation1 = R(36, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f) };
            Entry driving = parked; driving.BoneRotation1 = R(36, 0, 12.5f);

            Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, 10f));       // nothing turns yet
            Assert.False(e.donorAimSettled);
            Assert.Equal(11f, e.donorAimLookAt);                                      // 10 + 1 s
            Assert.Null(UniversalInject.DonorAimWarning(driving, e, true, 10.5f));    // not looked at: the watch reads slots once a second, not once a pawn
            string said = UniversalInject.DonorAimWarning(driving, e, true, 11f);
            Assert.Contains("(slot 1 bone 36 'b035_Track_00_R_L34' at 12.5°)", said);
        }

        // The hook's clock is ONE value for a whole frame. With the look given to the first pawn of the frame alone, a
        // model whose first unit on screen is parked was never reported while a second one drove (the review of this
        // warning: 36,000 frames, never). Every donor-made pawn of the model looks in the frame a look is due.
        [Fact]
        public void A_parked_unit_first_in_the_frame_does_not_hide_a_second_unit_that_drives()
        {
            var e = Animated("DonorAimTwoUnits");
            Entry parked = new Entry { BoneRotation0 = R(1, 1, 0f), BoneRotation1 = R(36, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f) };
            Entry driving = parked; driving.BoneRotation1 = R(36, 0, 12.5f);

            Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, 10f));       // the first pawn of the frame: nothing turns
            string said = UniversalInject.DonorAimWarning(driving, e, true, 10f);     // the second pawn of the SAME frame is looked at too
            Assert.Contains("(slot 1 bone 36 'b035_Track_00_R_L34' at 12.5°)", said);
            Assert.True(e.donorAimSettled);
            Assert.Null(UniversalInject.DonorAimWarning(driving, e, true, 10f));      // once per model: a third pawn of that frame says nothing
        }

        // ... and between two looks no pawn reads its slots, whichever comes first in a frame.
        [Fact]
        public void Between_two_looks_no_pawn_of_a_watched_model_is_looked_at()
        {
            var e = Animated("DonorAimBetweenLooks");
            Entry parked = new Entry { BoneRotation0 = R(1, 1, 0f), BoneRotation1 = R(36, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f) };
            Entry driving = parked; driving.BoneRotation1 = R(36, 0, 12.5f);

            Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, 10f));       // the look of second 10
            Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, 10f));
            for (float t = 10.1f; t < 10.95f; t += 0.1f)
                Assert.Null(UniversalInject.DonorAimWarning(driving, e, true, t));    // nine frames, a driving pawn in each: not looked at
            Assert.False(e.donorAimSettled);
            Assert.Equal(11f, e.donorAimLookAt);
            Assert.NotNull(UniversalInject.DonorAimWarning(driving, e, true, 11f));   // the next look finds it
        }

        // A unit that never drives or aims stays watched for the whole session, and a look reads every donor-made pawn
        // of the model by reflection: the looks back off - after 1 s, then 2, 4, 8, 16, and every 32 s from there.
        [Fact]
        public void The_looks_at_a_model_that_stays_parked_back_off_to_one_in_thirty_two_seconds()
        {
            var e = Animated("DonorAimBackOff");
            Entry parked = new Entry { BoneRotation0 = R(1, 1, 0f), BoneRotation1 = R(36, 0, 0f), BoneRotation2 = R(Unused, 0, 0f), BoneRotation3 = R(Unused, 0, 0f) };
            // the look at second 10 sets the next for 11 (10 + 1); that one for 13 (11 + 2); 17 (13 + 4); 25; 41; 73 (41 + 32); 105 (73 + 32)
            float[] looks = { 10f, 11f, 13f, 17f, 25f, 41f, 73f };
            float[] next = { 11f, 13f, 17f, 25f, 41f, 73f, 105f };
            for (int i = 0; i < looks.Length; i++)
            {
                if (i > 0) { Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, looks[i] - 0.5f)); Assert.Equal(looks[i], e.donorAimLookAt); }   // half a second early: no look, nothing moved
                Assert.Null(UniversalInject.DonorAimWarning(parked, e, true, looks[i]));
                Assert.Equal(next[i], e.donorAimLookAt);
            }
            Entry driving = parked; driving.BoneRotation1 = R(36, 0, 12.5f);
            Assert.NotNull(UniversalInject.DonorAimWarning(driving, e, true, 105f));   // a wheel that rolled meanwhile is still found
        }

        // The advice must not send a character's facing away: the Lab's own tooltip says to leave the box off for one.
        [Fact]
        public void The_advice_for_an_animated_model_says_whom_the_clear_is_for()
        {
            string said = UniversalInject.DonorAimWarning(HalfTrackSlots(37.5f), Animated("DonorAimAdvice"), true, 10f);
            Assert.Contains("for a vehicle or a gun tick 'Clear aim layer (artillery)' (stops every slot; leave it off for a character, whose facing the layer carries)", said);
        }

        // The game has four slots and any of them can be the one that turns: the verdict reads all four.
        [Theory]
        [InlineData(0)]
        [InlineData(1)]
        [InlineData(2)]
        [InlineData(3)]
        public void A_turning_slot_is_found_in_whichever_of_the_four_it_sits(int slot)
        {
            var bones = new[] { 65535L, 65535L, 65535L, 65535L };
            var angles = new[] { 0f, 0f, 0f, 0f };
            bones[slot] = 36; angles[slot] = 12.5f;
            Assert.Equal(UniversalInject.DonorAim.Warn,
                UniversalInject.DonorAimVerdict(UniversalInject.PoseKind.Static, UniversalInject.AimStep.Sanitize, bones, angles, 118));
            angles[slot] = 0f;   // named, not turning yet
            Assert.Equal(UniversalInject.DonorAim.Watch,
                UniversalInject.DonorAimVerdict(UniversalInject.PoseKind.Static, UniversalInject.AimStep.Sanitize, bones, angles, 118));
        }

        [Fact]
        public void A_model_whose_aim_step_deals_with_every_slot_is_never_warned_about()
        {
            var cleared = Animated("DonorAimCleared"); cleared.clearAimLayer = true;
            var turreted = Animated("DonorAimTurreted"); turreted.turretBone = "Turret";
            var donorClip = Static("DonorAimDonorClip"); donorClip.useDonorClip = true;   // the donor moving our bones by number is that feature
            foreach (var e in new[] { cleared, turreted, donorClip })
            {
                Assert.Null(UniversalInject.DonorAimWarning(HalfTrackSlots(37.5f), e, true, 10f));
                Assert.True(e.donorAimSettled);
            }
        }

        [Theory]
        // pose, step, bone, angle, bones of ours, expected
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Warn)]
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 36L,          0f,      118, (int)UniversalInject.DonorAim.Watch)]
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 0L,           5f,      118, (int)UniversalInject.DonorAim.Warn)]      // bone 0 is a bone
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 117L,         5f,      118, (int)UniversalInject.DonorAim.Warn)]      // the last bone of ours
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 118L,         5f,      118, (int)UniversalInject.DonorAim.Watch)]     // one past it
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 118L,         5f,      -1,  (int)UniversalInject.DonorAim.Warn)]      // our bone count unreadable: any bone number counts
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 65535L,       5f,      -1,  (int)UniversalInject.DonorAim.Watch)]     // the game's filler
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, 4294967295L,  5f,      -1,  (int)UniversalInject.DonorAim.Watch)]     // no bone
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, -1L,          5f,      -1,  (int)UniversalInject.DonorAim.Watch)]     // the same, read signed
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Sanitize, long.MinValue, 5f,     118, (int)UniversalInject.DonorAim.Watch)]     // a slot that could not be read
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Clear,    36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Settled)]
        [InlineData((int)UniversalInject.PoseKind.Animated,  (int)UniversalInject.AimStep.Turret,   36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Settled)]
        [InlineData((int)UniversalInject.PoseKind.Static,    (int)UniversalInject.AimStep.Clear,    36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Warn)]      // a static model reaches no aim step: its settings stop nothing
        [InlineData((int)UniversalInject.PoseKind.Freeze,    (int)UniversalInject.AimStep.Turret,   36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Warn)]
        [InlineData((int)UniversalInject.PoseKind.Static,    (int)UniversalInject.AimStep.Sanitize, 36L,          0f,      118, (int)UniversalInject.DonorAim.Watch)]
        [InlineData((int)UniversalInject.PoseKind.DonorClip, (int)UniversalInject.AimStep.Sanitize, 36L,          6882.1f, 118, (int)UniversalInject.DonorAim.Settled)]
        public void What_the_log_owes_a_model_whose_pawn_was_made_on_the_donors_skeleton(int pose, int step, long bone, float angle, int ourBones, int expected)
        {
            // the slot under test is slot 2; the others are the game's filler
            var bones = new[] { 65535L, 65535L, bone, 65535L };
            var angles = new[] { 0f, 0f, angle, 0f };
            Assert.Equal((UniversalInject.DonorAim)expected,
                UniversalInject.DonorAimVerdict((UniversalInject.PoseKind)pose, (UniversalInject.AimStep)step, bones, angles, ourBones));
        }

        [Theory]
        // useDonorClip, freezeDonorAnim, animId, expected
        [InlineData(true,  false, 257143, (int)UniversalInject.PoseKind.DonorClip)]   // the donor's clip wins over a clip of our own
        [InlineData(true,  true,  -1,     (int)UniversalInject.PoseKind.DonorClip)]
        [InlineData(false, true,  -1,     (int)UniversalInject.PoseKind.Freeze)]
        [InlineData(false, true,  257143, (int)UniversalInject.PoseKind.Animated)]    // a model with a clip is animated, whatever the freeze box says
        [InlineData(false, false, 257143, (int)UniversalInject.PoseKind.Animated)]
        [InlineData(false, false, 0,      (int)UniversalInject.PoseKind.Animated)]    // clip id 0 is a clip
        [InlineData(false, false, -1,     (int)UniversalInject.PoseKind.Static)]
        public void What_the_hook_does_with_a_pawn_of_ours(bool useDonorClip, bool freeze, int animId, int expected)
            => Assert.Equal((UniversalInject.PoseKind)expected, UniversalInject.PoseKindFor(useDonorClip, freeze, animId));
    }
}
