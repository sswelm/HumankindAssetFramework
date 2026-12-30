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
            ""revealedBy"": { ""land"": ""both"", ""sea"": ""regular"", ""air"": ""naval"",
                              ""units"": { ""NavalUnit_Submarine"": ""naval"", "" LandUnit_Frogmen "": "" Naval "" } },
            ""navalDetection"": { ""shareOfRegular"": { ""land"": 0.75, ""sea"": 2, ""air"": 0.5, ""districts"": 0.25 },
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
            // every value here differs from its default: a parser that skipped a line would be seen
            Assert.Equal(new[] { R.Kind.Both, R.Kind.Regular, R.Kind.Naval }, cfg.RevealedBy);
            Assert.Equal(2, cfg.UnitRevealedBy.Count);
            Assert.Equal(R.Kind.Naval, cfg.UnitRevealedBy["NavalUnit_Submarine"]);
            Assert.Equal(R.Kind.Naval, cfg.UnitRevealedBy["LandUnit_Frogmen"]);   // the name is trimmed, the word is trimmed and case-blind
            Assert.Equal(new[] { 750, 2000, 500 }, cfg.Share);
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
            // three decimals, a half rounded away from zero (truncation or round-to-even would give 0 and 2 here)
            var half = Read(@"{ ""navalDetection"": { ""units"": { ""A"": 0.0005, ""B"": 0.0025, ""C"": 2.9999 } } }");
            Assert.Equal(1, half.UnitFixed["A"]);
            Assert.Equal(3, half.UnitFixed["B"]);
            Assert.Equal(3000, half.UnitFixed["C"]);
            // the limits themselves are accepted: a share of 100, a value of 10000
            var top = Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 100, ""districts"": 100.0 }, ""units"": { ""A"": 10000 }, ""districts"": { ""B"": 1e4 } } }");
            Assert.Equal(100000, top.Share[(int)R.UnitClass.Sea]);
            Assert.Equal(100000, top.DistrictShare);
            Assert.Equal(10000000, top.UnitFixed["A"]);
            Assert.Equal(10000000, top.DistrictFixed["B"]);
        }

        [Theory]
        [InlineData("not json", "not a JSON object")]
        [InlineData("", "not a JSON object")]            // an empty file is an error; an empty OBJECT is the defaults
        [InlineData("   ", "not a JSON object")]
        [InlineData(null, "not a JSON object")]
        [InlineData("[]", "not a JSON object")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": null } }", "revealedBy.sea: null is not")]
        [InlineData(@"{ ""revealedBy"": { ""units"": { "" "": ""naval"" } } }", "revealedBy.units has a line with no unit name")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": 1 } }", "navalDetection.shareOfRegular is not an object")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": true } } }", "navalDetection.shareOfRegular.sea: true is not")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 1e30 } } }", "navalDetection.shareOfRegular.sea:")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 100.001 } } }", "navalDetection.shareOfRegular.sea: 100.001 is not")]
        [InlineData(@"{ ""navalDetection"": { ""units"": [] } }", "navalDetection.units is not an object")]
        [InlineData(@"{ ""navalDetection"": { ""units"": { """": 3 } } }", "navalDetection.units has a line with no name")]
        [InlineData(@"{ ""navalDetection"": { ""units"": { ""Destroyer"": ""5"" } } }", "navalDetection.units.Destroyer: \"5\" is not a number")]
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

        // A name that is no setting is never read past: its default would stay in force and the game would run by a
        // rule nobody wrote ("Sea": "regular" would leave ships found by the naval value).
        [Theory]
        [InlineData(@"{ ""revealdBy"": {} }", "\"revealdBy\" is not a setting")]
        [InlineData(@"{ ""RevealedBy"": { ""sea"": ""regular"" } }", "\"RevealedBy\" is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""Sea"": ""regular"" } }", "revealedBy.Sea is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""see"": ""regular"" } }", "revealedBy.see is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""Units"": {} } }", "revealedBy.Units is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""ships"": 1 } } }", "navalDetection.shareOfRegular.ships is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""unit"": {} } }", "navalDetection.unit is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""ShareOfRegular"": {} } }", "navalDetection.ShareOfRegular is not a setting")]
        public void ANameThatIsNoSettingSwitchesTheWholeFileOffAndIsNamed(string json, string says)
        {
            var cfg = R.Parse(json, out string problem);
            Assert.Null(cfg);
            Assert.Contains(says, problem);
        }

        [Fact]
        public void ACommentIsAllowedInEveryObjectAndAVersionIsReadPast()
        {
            var cfg = Read(@"{ ""version"": 7, ""comment"": ""mine"",
                ""revealedBy"": { ""comment"": 1, ""land"": ""naval"", ""units"": { ""comment"": ""my subs"", ""Sub"": ""both"" } },
                ""navalDetection"": { ""comment"": null, ""shareOfRegular"": { ""comment"": [], ""sea"": 0.5 },
                                      ""units"": { ""comment"": ""x"", ""Destroyer"": 4 }, ""districts"": { ""comment"": ""y"" } } }");
            Assert.Equal(R.Kind.Naval, cfg.RevealedBy[(int)R.UnitClass.Land]);
            Assert.Equal(R.Kind.Both, Assert.Single(cfg.UnitRevealedBy).Value);   // "comment" is not a unit
            Assert.Equal(500, cfg.Share[(int)R.UnitClass.Sea]);
            Assert.Equal(4000, Assert.Single(cfg.UnitFixed).Value);
            Assert.Empty(cfg.DistrictFixed);
        }

        [Fact]
        public void ASettingWrittenTwiceCountsAsItsLast()
        {
            // the JSON reader's rule, said in the guide: a second block REPLACES the first, it is not merged into it
            var cfg = Read(@"{ ""revealedBy"": { ""sea"": ""regular"", ""units"": { ""Sub"": ""naval"" } }, ""revealedBy"": { ""air"": ""naval"" } }");
            Assert.Equal(new[] { R.Kind.Regular, R.Kind.Naval, R.Kind.Naval }, cfg.RevealedBy);
            Assert.Empty(cfg.UnitRevealedBy);
        }

        [Fact]
        public void AFileInWhichNothingGivesNavalDetectionIsNoticed()
        {
            Assert.True(Read("{}").AnyNavalGiver);                                                              // ships give it by default
            Assert.False(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } } }").AnyNavalGiver);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0, ""districts"": 0.1 } } }").AnyNavalGiver);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""units"": { ""Destroyer"": 3 } } }").AnyNavalGiver);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""districts"": { ""Buoy"": 2 } } }").AnyNavalGiver);
            Assert.False(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""units"": { ""Destroyer"": 0 } } }").AnyNavalGiver);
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
            var cfg = R.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs", "haf_naval_stealth.example.json")), out string problem);
            Assert.True(cfg != null, problem);   // a name in it that is no setting would switch the file off
            // the starting point the guide promises: ships found by the naval value, ships give their regular value, the buoy its 2
            Assert.Equal(new[] { R.Kind.Regular, R.Kind.Naval, R.Kind.Regular }, cfg.RevealedBy);
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Share);
            Assert.Equal(0, cfg.DistrictShare);
            Assert.Empty(cfg.UnitRevealedBy);
            Assert.Empty(cfg.UnitFixed);
            var buoy = Assert.Single(cfg.DistrictFixed);
            Assert.Equal("Extension_Base_SonarBuoy", buoy.Key);
            Assert.Equal(2000, buoy.Value);
            Assert.True(cfg.AnyNavalTarget && cfg.AnyNavalGiver);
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
            // the file: land both, sea regular, air naval; a submarine and the frogmen naval by their own lines
            Assert.Equal(R.Kind.Regular, R.RevealedBy(cfg, "NavalUnit_Frigate", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "NavalUnit_Submarine", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "LandUnit_Frogmen", R.UnitClass.Land));
            Assert.Equal(R.Kind.Both, R.RevealedBy(cfg, "LandUnit_Spies", R.UnitClass.Land));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "AirUnit_StealthBomber", R.UnitClass.Air));
            Assert.Equal(R.Kind.Both, R.RevealedBy(cfg, null, R.UnitClass.Land));
            // a name is matched exactly: another case is another unit
            Assert.Equal(R.Kind.Regular, R.RevealedBy(cfg, "navalunit_submarine", R.UnitClass.Sea));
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
            Assert.Equal(R.Kind.Both, R.Merge(R.Kind.Naval, R.Kind.Both));
            Assert.Equal(R.Kind.Both, R.Merge(null, R.Kind.Both));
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
            Assert.Equal(6000, R.UnitGives(cfg, "NavalUnit_Frigate", R.UnitClass.Sea, 3000));       // sea: twice its regular value
            Assert.Equal(2250, R.UnitGives(cfg, "LandUnit_Scout", R.UnitClass.Land, 3000));         // land: three quarters
            Assert.Equal(1500, R.UnitGives(cfg, "AirUnit_Fighter", R.UnitClass.Air, 3000));         // air: half
            Assert.Equal(0, R.UnitGives(Read("{}"), "LandUnit_Scout", R.UnitClass.Land, 3000));     // by default only ships give
            Assert.Equal(3000, R.UnitGives(Read("{}"), "NavalUnit_Frigate", R.UnitClass.Sea, 3000));
            Assert.Equal(2000, R.UnitGives(cfg, null, R.UnitClass.Sea, 1000));                      // a unit with no name is its class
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
            Assert.Equal(500, R.DistrictGives(cfg, null, 2000));
            Assert.Equal(0, R.DistrictGives(cfg, "Extension_Airfield", -2000));          // a negative regular value gives nothing
            Assert.Equal(0, R.Territory(-3000, 0, 1000, 1000));                          // ... and a territory's value is never below 0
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
        public void ThePinKeepsTheGamesTextAndGetsTheNavalValueUnderIt()
        {
            Assert.Equal("4 [StealthDetection]\n<c=6EC6FF>2 [StealthDetection]</c>", R.PinText(R.DefaultPinText, "4 [StealthDetection]", 2000));
            Assert.Equal("Land 4   <c=6EC6FF>Naval 2</c>", R.PinText(R.DefaultLabelText, "4", 2000));
            Assert.Equal("4 / 3", R.PinText("{0} / {1}", "4", 2500));
            // no naval detection: the game's own text, untouched
            Assert.Equal("4[StealthDetection]", R.PinText(R.DefaultPinText, "4[StealthDetection]", 0));
            Assert.Equal("4", R.PinText("{0} / {1}", "4", -1));
            // an empty format switches the display off; a null game text is an empty one
            Assert.Equal("4", R.PinText("", "4", 2000));
            Assert.Equal("4", R.PinText(null, "4", 2000));
            Assert.Equal("4", R.PinText("   ", "4", 2000));
            Assert.Equal("4 / 2", R.PinText("  {0} / {1}  ", "4", 2000));   // the format is trimmed
            Assert.Equal(" / 2", R.PinText("{0} / {1}", null, 2000));
        }

        [Fact]
        public void WhereTheReaderAskedAboutTheTerritoryANavalValueOfZeroIsShownToo()
        {
            Assert.Equal("Land 4   <c=6EC6FF>Naval 0</c>", R.PinText(R.DefaultLabelText, "4", 0, true));
            Assert.Equal("Land 4   <c=6EC6FF>Naval 0</c>", R.PinText(R.DefaultLabelText, "4", -1, true));
            Assert.Equal("Land 4   <c=6EC6FF>Naval 2</c>", R.PinText(R.DefaultLabelText, "4", 2000, true));
            Assert.Equal("4", R.PinText("", "4", 0, true));   // an empty format still switches it off
        }

        const string LandIs = "<c=FFFFFF>Land</c> is the game's normal detection, from any unit or district.";

        [Theory]
        [InlineData("regular", "naval", "regular", "", " It finds hidden land units and aircraft.\n<c=6EC6FF>Naval</c> comes from ships. It finds hidden ships.")]
        [InlineData("regular", "both", "naval", "", " It finds hidden land units.\n<c=6EC6FF>Naval</c> comes from ships. It finds hidden aircraft.\nThe higher of the two finds hidden ships.")]
        [InlineData("naval", "naval", "naval", "", "\n<c=6EC6FF>Naval</c> comes from ships. It finds hidden land units, ships and aircraft.")]
        [InlineData("regular", "regular", "regular", "\"NavalUnit_Submarine\": \"naval\"", " It finds hidden land units, ships and aircraft.\n<c=6EC6FF>Naval</c> comes from ships.\nSome units have a setting of their own.")]
        [InlineData("both", "both", "both", "", "\n<c=6EC6FF>Naval</c> comes from ships.\nThe higher of the two finds hidden land units, ships and aircraft.")]
        public void ThePopupSaysWhichValueFindsWhat(string land, string sea, string air, string units, string said) =>
            Assert.Equal(LandIs + said, R.Explain(Read("{ \"revealedBy\": { \"land\": \"" + land + "\", \"sea\": \"" + sea + "\", \"air\": \"" + air + "\", \"units\": { " + units + " } } }")));

        [Theory]
        [InlineData("\"shareOfRegular\": { \"sea\": 1 }, \"districts\": { \"Extension_Buoy\": 2 }", " comes from ships and certain districts.")]
        [InlineData("\"shareOfRegular\": { \"land\": 0.1, \"sea\": 0, \"air\": 1, \"districts\": 0.5 }, \"units\": { \"A\": 3 }, \"districts\": { \"B\": 2 }", " comes from land units, aircraft, certain units and districts.")]
        [InlineData("\"shareOfRegular\": { \"sea\": 1 }, \"units\": { \"A\": 0 }, \"districts\": { \"B\": 0 }", " comes from ships.")]   // a fixed 0 gives nothing
        [InlineData("\"shareOfRegular\": { \"sea\": 0 }", " detection is given by nothing.")]
        public void ThePopupSaysWhereTheNavalValueComesFrom(string navalDetection, string said) =>
            Assert.Contains("\n<c=6EC6FF>Naval</c>" + said + " It finds hidden ships.", R.Explain(Read("{ \"navalDetection\": { " + navalDetection + " } }")));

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
