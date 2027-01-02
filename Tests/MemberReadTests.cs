using System;
using HumankindAssetFramework;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // THE DEAD-SENTINEL BUG CLASS (2026-08-23), pinned. The shape that motivated the typed member reads:
    //
    //     bool loaded = true; try { loaded = Convert.ToBoolean(GetMember(unit, "IsLoaded")); } catch { }
    //
    // reads as "true unless the game says otherwise" and means "FALSE whenever the member is missing" — because
    // GetMember returns null for a missing/renamed member and Convert.ToBoolean(null) is false rather than a throw,
    // so the catch never runs and the initializer is dead. Two live sites then did `if (!loaded) continue;`, which
    // on a game rename would have skipped their work silently and forever.
    //
    // Same family as the dead-default TryParse (CfgParseTests) and pinned the same way: an ORACLE test for the old
    // behaviour so the reason cannot be forgotten, plus the contract of the replacement.
    public class MemberReadTests
    {
        class Host
        {
            public bool FlagTrue = true;
            public bool FlagFalse = false;
            public float Angle = 12.5f;
            public int Count = 7;
            public long Index = 9L;
            public ulong Guid = 18446744073709551000UL;   // above long.MaxValue: the facing-persist GUID read must not go through ToInt64
            public string NotANumber = "abc";
        }

        // ---- the oracle: WHY the old shape was dead. If .NET ever made these throw, the old code would have
        // been fine and this whole class would be unnecessary — so assert the premise rather than trusting it.
        [Fact]
        public void Oracle_ConvertOfNull_DoesNotThrow_AndYieldsTheFailureValue()
        {
            Assert.False(Convert.ToBoolean((object)null));   // the `loaded = true` default became FALSE
            Assert.Equal(0, Convert.ToInt32((object)null));
            Assert.Equal(0f, Convert.ToSingle((object)null));
            Assert.Equal(0L, Convert.ToInt64((object)null));
        }

        // ---- the fix: an ABSENT member yields the caller's fallback, whatever it is ----
        [Fact]
        public void MissingMember_ReturnsTheFallback_NotTheConvertedNull()
        {
            var h = new Host();
            Assert.True(UniversalInject.MemberBool(h, "NoSuchMember", true));      // the live bug: was false
            Assert.False(UniversalInject.MemberBool(h, "NoSuchMember", false));
            Assert.Equal(-1, UniversalInject.MemberInt(h, "NoSuchMember", -1));
            Assert.Equal(-1f, UniversalInject.MemberFloat(h, "NoSuchMember", -1f));
            Assert.Equal(-1L, UniversalInject.MemberLong(h, "NoSuchMember", -1L));
        }

        [Fact]
        public void PresentMember_Wins_OverTheFallback()
        {
            var h = new Host();
            Assert.True(UniversalInject.MemberBool(h, "FlagTrue", false));
            Assert.False(UniversalInject.MemberBool(h, "FlagFalse", true));   // present-and-false != absent
            Assert.Equal(12.5f, UniversalInject.MemberFloat(h, "Angle", -1f));
            Assert.Equal(7, UniversalInject.MemberInt(h, "Count", -1));
            Assert.Equal(9L, UniversalInject.MemberLong(h, "Index", -1L));
        }

        [Fact]
        public void NullHost_IsAbsent_NotACrash()
        {
            Assert.True(UniversalInject.MemberBool(null, "FlagTrue", true));
            Assert.Equal(42, UniversalInject.MemberInt(null, "Count", 42));
        }

        // A member that exists but cannot be converted is also "no" — the fallback, never a half-read value.
        [Fact]
        public void UnconvertibleMember_FallsBack()
        {
            var h = new Host();
            Assert.Equal(-1, UniversalInject.MemberInt(h, "NotANumber", -1));
            Assert.False(UniversalInject.TryMemberFloat(h, "NotANumber", out _));
        }

        // ---- the Try* pair: for call sites whose intent is "cannot read it -> leave the thing ALONE".
        // Those used `catch { continue; }`, which never fired either; in the muzzle loop an unreadable
        // SkeletonBoneIndex became 0, a VALID index, and the slot got its angle stomped instead of skipped.
        [Fact]
        public void TryMember_ReportsPresence_SoCallersCanSkip()
        {
            var h = new Host();
            Assert.False(UniversalInject.TryMemberLong(h, "NoSuchMember", out long _));
            Assert.True(UniversalInject.TryMemberLong(h, "Index", out long idx));
            Assert.Equal(9L, idx);

            Assert.False(UniversalInject.TryMemberFloat(h, "NoSuchMember", out float _));
            Assert.True(UniversalInject.TryMemberFloat(h, "Angle", out float ang));
            Assert.Equal(12.5f, ang);

            // 2026-09-14: FacingPersist's `ulong guid; try { guid = Convert.ToUInt64(GetMember(…)); } catch { continue; }`
            // was the phantom-skip shape through the QUALIFIED spelling the gate could not see. Its replacement must
            // keep the full ulong range and report absence.
            Assert.False(UniversalInject.TryMemberULong(h, "NoSuchMember", out ulong _));
            Assert.True(UniversalInject.TryMemberULong(h, "Guid", out ulong g));
            Assert.Equal(18446744073709551000UL, g);
            Assert.False(UniversalInject.TryMemberULong(h, "NotANumber", out ulong _));   // present but unconvertible is also "no"
        }

        // THE COMPOSED CASE, and the two live bugs it carried. `CategoryFromProfile(Convert.ToInt32(GetMember(…)))`
        // fed the classifier a 0 for an absent member, and 0 classifies as CatHuman — so a renamed
        // AnimationCapabilityProfile silently registered every descriptor as HUMAN and applied human turn rates to
        // ships, planes and vehicles. The classifier's own `prof >= 0 ? CatHuman : -1` branch says plainly that -1
        // was meant to be reachable; through the old read it never could be.
        [Fact]
        public void UnknownProfile_MustReachTheClassifierAsUnknown_NotAsHuman()
        {
            var absent = new Host();   // has no AnimationCapabilityProfile member

            // the old composed shape, pinned as the oracle: absent -> 0 -> a REAL category (human)
            Assert.True(UniversalInject.CategoryFromProfile(Convert.ToInt32((object)null)) >= 0);

            // the fix: absent -> -1 -> "no category", which is what the >= 0 guards at the call sites test for
            Assert.Equal(-1, UniversalInject.CategoryFromProfile(
                UniversalInject.MemberInt(absent, "AnimationCapabilityProfile", -1)));
        }

        // Zero is a legitimate VALUE, and must be distinguishable from "absent" — the distinction the old shape
        // could not express at all.
        [Fact]
        public void PresentZero_IsNotTheSameAsAbsent()
        {
            var h = new Host { Angle = 0f };
            Assert.True(UniversalInject.TryMemberFloat(h, "Angle", out float v));
            Assert.Equal(0f, v);
            Assert.Equal(0f, UniversalInject.MemberFloat(h, "Angle", 99f));      // present 0 beats the fallback
            Assert.Equal(99f, UniversalInject.MemberFloat(h, "Gone", 99f));      // absent yields the fallback
        }

        class Below { int hidden = 5; protected int Made => 6; public int Both => 7; internal int Value() => hidden; }
        class Above : Below { public int Plain = 8; }

        // Harmony writes a line in the log for every property it does not find. Here that is the normal case.
        [Fact]
        public void A_field_is_read_without_a_line_in_the_log_and_a_name_that_is_nothing_gets_one()
        {
            var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
            EventHandler<HarmonyLib.Tools.Logger.LogEventArgs> listen = (o, a) => { if (a.Message.Contains(nameof(Above))) said.Enqueue(a.Message); };
            var channels = HarmonyLib.Tools.Logger.ChannelFilter;
            HarmonyLib.Tools.Logger.ChannelFilter = channels | HarmonyLib.Tools.Logger.LogChannel.Warn;      // as in the game: BepInEx shows the warnings
            HarmonyLib.Tools.Logger.MessageReceived += listen;
            try
            {
                var o = new Above();
                Assert.Equal(8, UniversalInject.GetMember(o, "Plain"));
                Assert.Equal(5, UniversalInject.GetMember(o, "hidden"));     // private, in the class below
                Assert.Equal(6, UniversalInject.GetMember(o, "Made"));
                Assert.Equal(7, UniversalInject.GetMember(o, "Both"));
                Assert.Empty(said);
                Assert.Null(UniversalInject.GetMember(o, "Renamed"));
                Assert.Contains("Renamed", Assert.Single(said));
            }
            finally { HarmonyLib.Tools.Logger.MessageReceived -= listen; HarmonyLib.Tools.Logger.ChannelFilter = channels; }
        }

        class Node : Below { public int Pairs = 9; }

        // The walk through a district's parts asks every part for the fields of every kind of part.
        [Fact]
        public void The_district_walk_finds_what_AccessTools_finds_and_a_miss_gets_no_line_in_the_log()
        {
            var said = new System.Collections.Concurrent.ConcurrentQueue<string>();
            EventHandler<HarmonyLib.Tools.Logger.LogEventArgs> listen = (o, a) => { if (a.Message.Contains(nameof(Node))) said.Enqueue(a.Message); };
            var channels = HarmonyLib.Tools.Logger.ChannelFilter;
            HarmonyLib.Tools.Logger.ChannelFilter = channels | HarmonyLib.Tools.Logger.LogChannel.Warn;
            HarmonyLib.Tools.Logger.MessageReceived += listen;
            try
            {
                foreach (var name in new[] { "Pairs", "hidden" })       // its own, and a private one of the class below
                {
                    Assert.NotNull(DistrictInject.GFA(typeof(Node), name));
                    Assert.Equal(HarmonyLib.AccessTools.Field(typeof(Node), name), DistrictInject.GFA(typeof(Node), name));
                }
                Assert.Null(DistrictInject.GFA(typeof(Node), "levelBuildItems"));
                Assert.Empty(said);
                Assert.Null(HarmonyLib.AccessTools.Field(typeof(Node), "levelBuildItems"));
                Assert.Single(said);                                     // the line this is about
            }
            finally { HarmonyLib.Tools.Logger.MessageReceived -= listen; HarmonyLib.Tools.Logger.ChannelFilter = channels; }
        }
    }
}
