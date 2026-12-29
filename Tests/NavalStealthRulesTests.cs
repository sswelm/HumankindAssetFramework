using System;
using System.Collections.Generic;
using Xunit;
using R = HumankindAssetFramework.NavalStealthRules;

namespace HumankindAssetFramework.Tests
{
    // The pure rules behind naval stealth detection (Patches/NavalStealthRules.cs). The game side is a reflection
    // shell over these; what a file means and what a territory's naval value is are decided here. Every number is
    // the game's fixed point: thousandths.
    public class NavalStealthRulesTests
    {
        const string Full = @"{
            ""version"": 1,
            ""revealedBy"": { ""land"": ""regular"", ""sea"": ""naval"", ""air"": ""both"",
                              ""units"": { ""NavalUnit_StealthCorvette"": ""regular"", "" LandUnit_Frogmen "": ""Naval"" } },
            ""navalDetection"": { ""shareOfRegular"": { ""land"": 0, ""sea"": 1, ""air"": 0.5, ""districts"": 0.25 },
                                  ""units"": { ""NavalUnit_Destroyer"": 5, ""AirUnit_Patrol"": 2.5 },
                                  ""districts"": { ""Extension_SonarBuoy"": 3 } } }";

        static R.Config Read(string json)
        {
            var cfg = R.Parse(json, out string problem);
            Assert.True(cfg != null, problem);
            Assert.Equal("", problem);
            return cfg;
        }

        // ---- the file ----

        [Fact]
        public void AnEmptyFileIsTheDefaults_ShipsAreFoundByTheNavalValueThatShipsGive()
        {
            var cfg = Read("{}");
            Assert.Equal(new[] { R.Kind.Regular, R.Kind.Naval, R.Kind.Regular }, cfg.RevealedBy);
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Share);
            Assert.Equal(0, cfg.DistrictShare);
            Assert.Empty(cfg.UnitRevealedBy);
            Assert.Empty(cfg.UnitFixed);
            Assert.Empty(cfg.DistrictFixed);
            Assert.True(cfg.AnyNavalTarget);
        }

        [Fact]
        public void EveryLevelOfTheFileIsRead()
        {
            var cfg = Read(Full);
            Assert.Equal(new[] { R.Kind.Regular, R.Kind.Naval, R.Kind.Both }, cfg.RevealedBy);
            Assert.Equal(R.Kind.Regular, cfg.UnitRevealedBy["NavalUnit_StealthCorvette"]);
            Assert.Equal(R.Kind.Naval, cfg.UnitRevealedBy["LandUnit_Frogmen"]);   // the name is trimmed, the word is case-blind
            Assert.Equal(new[] { 0, 1000, 500 }, cfg.Share);
            Assert.Equal(250, cfg.DistrictShare);
            Assert.Equal(5000, cfg.UnitFixed["NavalUnit_Destroyer"]);
            Assert.Equal(2500, cfg.UnitFixed["AirUnit_Patrol"]);
            Assert.Equal(3000, cfg.DistrictFixed["Extension_SonarBuoy"]);
        }

        [Fact]
        public void ADecimalIsReadExactly()
        {
            // 0.1 is 100 thousandths, never 99: binary floating point must not reach the simulation
            var cfg = Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0.1, ""air"": 0.7, ""land"": 0.3 }, ""units"": { ""A"": 1.1, ""B"": 0.001, ""C"": 0.0004 } } }");
            Assert.Equal(new[] { 300, 100, 700 }, cfg.Share);
            Assert.Equal(1100, cfg.UnitFixed["A"]);
            Assert.Equal(1, cfg.UnitFixed["B"]);
            Assert.Equal(0, cfg.UnitFixed["C"]);
        }

        [Theory]
        [InlineData("not json", "not valid JSON")]
        [InlineData(@"{ ""revealedBy"": 3 }", "\"revealedBy\" is not an object")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": ""sonar"" } }", "revealedBy.sea: \"sonar\" is not")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": 1 } }", "revealedBy.sea: 1 is not")]
        [InlineData(@"{ ""revealedBy"": { ""units"": { ""Sub"": ""yes"" } } }", "revealedBy.units.Sub: \"yes\" is not")]
        [InlineData(@"{ ""revealedBy"": { ""units"": [] } }", "revealedBy.units is not an object")]
        [InlineData(@"{ ""navalDetection"": [] }", "\"navalDetection\" is not an object")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": -1 } } }", "navalDetection.shareOfRegular.sea: -1 is not a number from 0 to 100")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 101 } } }", "navalDetection.shareOfRegular.sea: 101 is not")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""districts"": ""1"" } } }", "navalDetection.shareOfRegular.districts: \"1\" is not")]
        [InlineData(@"{ ""navalDetection"": { ""units"": { ""Destroyer"": ""five"" } } }", "navalDetection.units.Destroyer: \"five\" is not a number from 0 to 10000")]
        [InlineData(@"{ ""navalDetection"": { ""units"": { ""Destroyer"": 10001 } } }", "navalDetection.units.Destroyer: 10001 is not")]
        [InlineData(@"{ ""navalDetection"": { ""districts"": { ""Buoy"": null } } }", "navalDetection.districts.Buoy: null is not")]
        [InlineData(@"{ ""navalDetection"": { ""districts"": 2 } }", "navalDetection.districts is not an object")]
        public void AWrongValueSwitchesTheWholeFileOffAndSaysWhichLine(string json, string says)
        {
            var cfg = R.Parse(json, out string problem);
            Assert.Null(cfg);
            Assert.Contains(says, problem);
        }

        [Fact]
        public void AnUnknownKeyIsReadPastAndNamed()
        {
            var notes = new List<string>();
            var cfg = R.Parse(@"{ ""revealdBy"": {}, ""comment"": ""mine"", ""revealedBy"": { ""see"": ""naval"", ""comment"": 1 },
                                 ""navalDetection"": { ""shareOfRegular"": { ""ships"": 1, ""comment"": 1 }, ""unit"": {}, ""comment"": 1 } }", out string problem, notes);
            Assert.NotNull(cfg);
            Assert.Equal("", problem);
            Assert.Equal(4, notes.Count);
            Assert.Contains(notes, n => n.StartsWith("\"revealdBy\" is not a setting"));
            Assert.Contains(notes, n => n.StartsWith("revealedBy.see is not a setting"));
            Assert.Contains(notes, n => n.StartsWith("navalDetection.shareOfRegular.ships is not a setting"));
            Assert.Contains(notes, n => n.StartsWith("navalDetection.unit is not a setting"));
            Assert.Equal(R.Kind.Naval, cfg.RevealedBy[(int)R.UnitClass.Sea]);   // the misspelt line changed nothing
        }

        [Fact]
        public void AFileThatRevealsNothingByTheNavalValueLeavesTheGameAlone()
        {
            Assert.False(Read(@"{ ""revealedBy"": { ""sea"": ""regular"" } }").AnyNavalTarget);
            Assert.True(Read(@"{ ""revealedBy"": { ""sea"": ""regular"", ""units"": { ""Sub"": ""both"" } } }").AnyNavalTarget);
            Assert.True(Read(@"{ ""revealedBy"": { ""sea"": ""regular"", ""air"": ""naval"" } }").AnyNavalTarget);
            Assert.False(Read(@"{ ""revealedBy"": { ""sea"": ""regular"", ""units"": { ""Sub"": ""regular"" } } }").AnyNavalTarget);
        }

        [Fact]
        public void TheShippedExampleIsReadWithoutANoteAndKeepsTodaysNumbers()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "HumankindAssetFramework.csproj"))) root = System.IO.Path.GetDirectoryName(root);
            Assert.True(root != null, "the repository root was not found above the test binaries");
            var notes = new List<string>();
            var cfg = R.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs", "haf_naval_stealth.example.json")), out string problem, notes);
            Assert.True(cfg != null, problem);
            Assert.Empty(notes);
            // the starting point the guide promises: ships found by the naval value, ships give their regular value, the buoy its 2
            Assert.Equal(new[] { R.Kind.Regular, R.Kind.Naval, R.Kind.Regular }, cfg.RevealedBy);
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Share);
            Assert.Equal(0, cfg.DistrictShare);
            Assert.Empty(cfg.UnitRevealedBy);
            Assert.Empty(cfg.UnitFixed);
            Assert.Equal(2000, Assert.Single(cfg.DistrictFixed).Value);
        }

        // ---- who is worn down by what ----

        // classes: 0 land, 1 sea, 2 air
        [Theory]
        [InlineData(-1, 0)]   // the game's None
        [InlineData(0, 0)]
        [InlineData(1, 1)]
        [InlineData(2, 2)]
        [InlineData(3, 2)]     // a missile counts as air
        [InlineData(4, 0)]    // the game's Count
        public void TheGamesFourSpawnTypesAreTheFilesThreeClasses(int spawnType, int cls) =>
            Assert.Equal((R.UnitClass)cls, R.ClassOf(spawnType));

        [Fact]
        public void AUnitsOwnLineBeatsItsClass()
        {
            var cfg = Read(Full);
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "NavalUnit_Submarine", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Regular, R.RevealedBy(cfg, "NavalUnit_StealthCorvette", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "LandUnit_Frogmen", R.UnitClass.Land));
            Assert.Equal(R.Kind.Regular, R.RevealedBy(cfg, "LandUnit_Spies", R.UnitClass.Land));
            Assert.Equal(R.Kind.Both, R.RevealedBy(cfg, "AirUnit_StealthBomber", R.UnitClass.Air));
            Assert.Equal(R.Kind.Regular, R.RevealedBy(cfg, null, R.UnitClass.Land));
            // a name is matched exactly: another case is another unit
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "navalunit_stealthcorvette", R.UnitClass.Sea));
        }

        [Fact]
        public void AnArmyIsTheKindItsUnitsShareAndBothWhenTheyDiffer()
        {
            Assert.Equal(R.Kind.Naval, R.Merge(null, R.Kind.Naval));
            Assert.Equal(R.Kind.Naval, R.Merge(R.Kind.Naval, R.Kind.Naval));
            Assert.Equal(R.Kind.Regular, R.Merge(R.Kind.Regular, R.Kind.Regular));
            Assert.Equal(R.Kind.Both, R.Merge(R.Kind.Naval, R.Kind.Regular));
            Assert.Equal(R.Kind.Both, R.Merge(R.Kind.Regular, R.Kind.Naval));
            Assert.Equal(R.Kind.Both, R.Merge(R.Kind.Both, R.Kind.Regular));
            Assert.Equal(R.Kind.Both, R.Merge(R.Kind.Both, R.Kind.Both));
        }

        // kinds: 0 regular, 1 naval, 2 both
        [Theory]
        [InlineData(0, 4000, 9000, 4000)]
        [InlineData(1, 4000, 9000, 9000)]
        [InlineData(1, 4000, 0, 0)]        // a submarine under a spy catcher alone is not found
        [InlineData(0, 0, 9000, 0)]      // a spy beside a destroyer alone is not found
        [InlineData(2, 4000, 9000, 9000)]
        [InlineData(2, 4000, 1000, 4000)]
        public void TheDetectionThatAppliesFollowsTheKind(int kind, int regular, int naval, int expected) =>
            Assert.Equal(expected, R.Against((R.Kind)kind, regular, naval));

        // ---- who gives naval detection ----

        [Fact]
        public void AUnitGivesItsOwnFixedValueElseItsClasssShareOfItsRegularDetection()
        {
            var cfg = Read(Full);
            Assert.Equal(3000, R.UnitGives(cfg, "NavalUnit_Frigate", R.UnitClass.Sea, 3000));       // sea: the whole of it
            Assert.Equal(0, R.UnitGives(cfg, "LandUnit_Scout", R.UnitClass.Land, 3000));            // land: none
            Assert.Equal(1500, R.UnitGives(cfg, "AirUnit_Fighter", R.UnitClass.Air, 3000));         // air: half
            Assert.Equal(5000, R.UnitGives(cfg, "NavalUnit_Destroyer", R.UnitClass.Sea, 3000));     // its own value replaces the share
            Assert.Equal(5000, R.UnitGives(cfg, "NavalUnit_Destroyer", R.UnitClass.Sea, 0));        // ... also when it has no regular detection
            Assert.Equal(2500, R.UnitGives(cfg, "AirUnit_Patrol", R.UnitClass.Air, 9000));
            Assert.Equal(0, R.UnitGives(cfg, "NavalUnit_Frigate", R.UnitClass.Sea, -2000));         // a negative regular value gives nothing
        }

        [Fact]
        public void ADistrictLikewise()
        {
            var cfg = Read(Full);
            Assert.Equal(500, R.DistrictGives(cfg, "Extension_Airfield", 2000));
            Assert.Equal(3000, R.DistrictGives(cfg, "Extension_SonarBuoy", 2000));
            Assert.Equal(0, R.DistrictGives(Read("{}"), "Extension_SonarBuoy", 2000));   // by default a district gives none
        }

        [Fact]
        public void ATerritorysValueIsTheGamesOwnFormula()
        {
            // (best army + best squadron + best district) x the empire's factor, the product truncated as FixedPoint does
            Assert.Equal(6000, R.Territory(4000, 0, 2000, 1000));
            Assert.Equal(7500, R.Territory(4000, 0, 2000, 1250));
            Assert.Equal(0, R.Territory(4000, 1000, 2000, 0));
            Assert.Equal(2333, R.Territory(1000, 0, 0, 2333));
            Assert.Equal(3999, R.Times(3333, 1200));                 // 3999.6 truncates: (long)3333 * 1200 / 1000
            Assert.Equal(int.MaxValue / 1000 * 1000, R.Times(int.MaxValue / 1000 * 1000, 1000));
            Assert.Equal(0, R.Territory(0, 0, 0, 5000));
        }

        [Fact]
        public void TheBestHostileValueSkipsWhoMayNotDetect()
        {
            int[] naval = { 9000, 2000, 5000, 0 };
            Assert.Equal(5000, R.BestAgainst(4, i => i != 0, i => naval[i]));             // the observer itself is 0
            Assert.Equal(2000, R.BestAgainst(4, i => i == 1 || i == 3, i => naval[i]));   // 2 is a protecting partner
            Assert.Equal(0, R.BestAgainst(4, i => false, i => naval[i]));
            Assert.Equal(0, R.BestAgainst(0, i => true, i => naval[i]));
        }

        // ---- what the Intelligence screen shows ----

        [Theory]
        [InlineData(0, "0")]
        [InlineData(-5, "0")]
        [InlineData(1, "1")]        // the game rounds a detection value UP
        [InlineData(1000, "1")]
        [InlineData(1001, "2")]
        [InlineData(7500, "8")]
        [InlineData(12000, "12")]
        public void AValueIsShownRoundedUpLikeTheGames(int raw, string shown) => Assert.Equal(shown, R.Shown(raw));

        [Fact]
        public void ThePinKeepsTheGamesTextAndGetsTheNavalValueBehindIt()
        {
            Assert.Equal("4[StealthDetection]  <c=6EC6FF>2[DetectionRange]</c>", R.PinText(R.DefaultPinFormat, "4[StealthDetection]", 2000));
            Assert.Equal("4 / 3", R.PinText("{0} / {1}", "4", 2500));
            // no naval detection: the game's own text, untouched
            Assert.Equal("4[StealthDetection]", R.PinText(R.DefaultPinFormat, "4[StealthDetection]", 0));
            Assert.Equal("4", R.PinText("{0} / {1}", "4", -1));
            // an empty format switches the display off; a null game text is an empty one
            Assert.Equal("4", R.PinText("", "4", 2000));
            Assert.Equal("4", R.PinText(null, "4", 2000));
            Assert.Equal(" / 2", R.PinText("{0} / {1}", null, 2000));
        }

        [Fact]
        public void AFormatCannotLoseTheRegularValueOrThrow()
        {
            // without {0} the game's text still stands in front
            Assert.Equal("4 naval {2", R.PinText("naval {{1}", "4", 2000));
            Assert.Equal("4 ~2", R.PinText("~{1}", "4", 2000));
            // stray braces are text, and a game text that holds {1} is not filled in a second time
            Assert.Equal("{1} } 2 {", R.PinText("{0} } {1} {", "{1}", 2000));
            Assert.Equal("4 {9} 2", R.PinText("{0} {9} {1}", "4", 2000));
            Assert.Equal("4{", R.PinText("{0}{", "4", 2000));
        }
    }
}
