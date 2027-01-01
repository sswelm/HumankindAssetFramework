using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;
using R = HumankindAssetFramework.NavalStealthRules;

namespace HumankindAssetFramework.Tests
{
    // The pure rules behind naval stealth detection (Patches/NavalStealthRules.cs). The game side is a reflection
    // shell over these; what a file means and what a territory's naval and air values are is decided here. Every number is
    // the game's fixed point: thousandths.
    public class NavalStealthRulesTests
    {
        const R.Kind Both = R.Kind.Land | R.Kind.Naval;

        const string Full = @"{
            ""version"": 1,
            ""revealedBy"": { ""land"": [ ""land"", ""naval"" ], ""sea"": ""land"", ""air"": ""naval"",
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
            Assert.Equal(new[] { R.Kind.Land, R.Kind.Naval, R.Kind.Air }, cfg.RevealedBy);
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Naval.Share);
            Assert.Equal(new[] { 0, 0, 1000 }, cfg.Air.Share);   // and aircraft by the air value that aircraft give
            Assert.Empty(cfg.UnitRevealedBy);
            foreach (var giver in cfg.Givers)
            {
                Assert.Equal(0, giver.DistrictShare);
                Assert.Empty(giver.UnitFixed);
                Assert.Empty(giver.DistrictFixed);
                Assert.Empty(giver.InfrastructureFixed);
            }
            Assert.True(cfg.AnyTarget);
            Assert.False(cfg.CountsQuantity);   // the best unit alone, the game's rule: an older file means what it meant
            Assert.False(cfg.RollsDice);
            Assert.Null(cfg.FoundByNothing);
            Assert.False(cfg.AnyInfrastructure);
        }

        [Fact]
        public void EveryLevelOfTheFileIsRead()
        {
            var cfg = Read(Full);
            // every value here differs from its default: a parser that skipped a line would be seen
            Assert.Equal(new[] { Both, R.Kind.Land, R.Kind.Naval }, cfg.RevealedBy);
            Assert.Equal(2, cfg.UnitRevealedBy.Count);
            Assert.Equal(R.Kind.Naval, cfg.UnitRevealedBy["NavalUnit_Submarine"]);
            Assert.Equal(R.Kind.Naval, cfg.UnitRevealedBy["LandUnit_Frogmen"]);   // the name is trimmed, the word is trimmed and case-blind
            Assert.Equal(new[] { 750, 2000, 500 }, cfg.Naval.Share);
            Assert.Equal(250, cfg.Naval.DistrictShare);
            Assert.Equal(5000, cfg.Naval.UnitFixed["NavalUnit_Destroyer"]);
            Assert.Equal(2500, cfg.Naval.UnitFixed["AirUnit_Patrol"]);
            Assert.Equal(3000, cfg.Naval.DistrictFixed["Extension_SonarBuoy"]);
        }

        [Fact]
        public void TheAirBlockIsReadLikeTheNavalOneAndNeitherTouchesTheOther()
        {
            var cfg = Read(@"{
                ""navalDetection"": { ""infrastructure"": { ""Infrastructure_Listening"": 5 } },
                ""airDetection"": { ""shareOfRegular"": { ""land"": 0.1, ""sea"": 0.2, ""air"": 0.3, ""districts"": 0.4 },
                                    ""units"": { ""LandUnit_AntiAir"": 2 }, ""districts"": { ""Extension_Radar"": 4, ""comment"": ""x"" },
                                    ""infrastructure"": { "" Infrastructure_Radar "": 1.5, ""comment"": ""y"" } } }");
            Assert.Equal(new[] { 100, 200, 300 }, cfg.Air.Share);
            Assert.Equal(400, cfg.Air.DistrictShare);
            Assert.Equal(2000, cfg.Air.UnitFixed["LandUnit_AntiAir"]);
            Assert.Equal(4000, Assert.Single(cfg.Air.DistrictFixed).Value);
            Assert.Equal(1500, Assert.Single(cfg.Air.InfrastructureFixed).Value);
            Assert.Equal(1500, cfg.Air.InfrastructureFixed["Infrastructure_Radar"]);   // the name is trimmed
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Naval.Share);
            Assert.Empty(cfg.Naval.UnitFixed);
            Assert.Empty(cfg.Naval.DistrictFixed);
            Assert.Equal(5000, Assert.Single(cfg.Naval.InfrastructureFixed).Value);
            Assert.True(cfg.AnyInfrastructure);
            Assert.True(Read(@"{ ""airDetection"": { ""infrastructure"": { ""A"": 1 } } }").AnyInfrastructure);
        }

        [Fact]
        public void ADecimalIsReadExactly()
        {
            // 0.1 is 100 thousandths, never 99: binary floating point must not reach the simulation
            var cfg = Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0.1, ""air"": 0.7, ""land"": 0.3 }, ""units"": { ""A"": 1.1, ""B"": 0.001, ""C"": 0.0004 } } }");
            Assert.Equal(new[] { 300, 100, 700 }, cfg.Naval.Share);
            Assert.Equal(1100, cfg.Naval.UnitFixed["A"]);
            Assert.Equal(1, cfg.Naval.UnitFixed["B"]);
            Assert.Equal(0, cfg.Naval.UnitFixed["C"]);
            // three decimals, a half rounded away from zero (truncation or round-to-even would give 0 and 2 here)
            var half = Read(@"{ ""navalDetection"": { ""units"": { ""A"": 0.0005, ""B"": 0.0025, ""C"": 2.9999 } } }");
            Assert.Equal(1, half.Naval.UnitFixed["A"]);
            Assert.Equal(3, half.Naval.UnitFixed["B"]);
            Assert.Equal(3000, half.Naval.UnitFixed["C"]);
            // the limits themselves are accepted: a share of 100, a value of 10000
            var top = Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 100, ""districts"": 100.0 }, ""units"": { ""A"": 10000 }, ""districts"": { ""B"": 1e4 } } }");
            Assert.Equal(100000, top.Naval.Share[(int)R.UnitClass.Sea]);
            Assert.Equal(100000, top.Naval.DistrictShare);
            Assert.Equal(10000000, top.Naval.UnitFixed["A"]);
            Assert.Equal(10000000, top.Naval.DistrictFixed["B"]);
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
        [InlineData(@"{ ""airDetection"": 1 }", "\"airDetection\" is not an object")]
        [InlineData(@"{ ""airDetection"": { ""infrastructure"": [] } }", "airDetection.infrastructure is not an object")]
        [InlineData(@"{ ""airDetection"": { ""infrastructure"": { ""Radar"": -1 } } }", "airDetection.infrastructure.Radar: -1 is not a number from 0 to 10000")]
        [InlineData(@"{ ""airDetection"": { ""shareOfRegular"": { ""land"": 101 } } }", "airDetection.shareOfRegular.land: 101 is not")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": ""regular"" } }", "revealedBy.sea: \"regular\" is not \"land\", \"naval\", \"air\", \"security\" or a list of them")]   // the word of an earlier build
        [InlineData(@"{ ""revealedBy"": { ""sea"": [] } }", "revealedBy.sea: [] is not")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": [ ""naval"", ""sonar"" ] } }", "revealedBy.sea: [\"naval\",\"sonar\"] is not")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": [ ""naval"", 2 ] } }", "revealedBy.sea: [\"naval\",2] is not")]
        [InlineData(@"{ ""revealedBy"": { ""sea"": [ [ ""naval"" ] ] } }", "revealedBy.sea: [[\"naval\"]] is not")]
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
        [InlineData(@"{ ""RevealedBy"": { ""sea"": ""land"" } }", "\"RevealedBy\" is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""Sea"": ""land"" } }", "revealedBy.Sea is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""see"": ""land"" } }", "revealedBy.see is not a setting")]
        [InlineData(@"{ ""revealedBy"": { ""Units"": {} } }", "revealedBy.Units is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""ships"": 1 } } }", "navalDetection.shareOfRegular.ships is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""unit"": {} } }", "navalDetection.unit is not a setting")]
        [InlineData(@"{ ""navalDetection"": { ""ShareOfRegular"": {} } }", "navalDetection.ShareOfRegular is not a setting")]
        [InlineData(@"{ ""airDetection"": { ""infrastructures"": {} } }", "airDetection.infrastructures is not a setting")]
        [InlineData(@"{ ""landDetection"": {} }", "\"landDetection\" is not a setting")]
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
                ""revealedBy"": { ""comment"": 1, ""land"": ""naval"", ""units"": { ""comment"": ""my subs"", ""Sub"": [ ""land"", ""naval"" ] } },
                ""navalDetection"": { ""comment"": null, ""shareOfRegular"": { ""comment"": [], ""sea"": 0.5 },
                                      ""units"": { ""comment"": ""x"", ""Destroyer"": 4 }, ""districts"": { ""comment"": ""y"" } } }");
            Assert.Equal(R.Kind.Naval, cfg.RevealedBy[(int)R.UnitClass.Land]);
            Assert.Equal(Both, Assert.Single(cfg.UnitRevealedBy).Value);   // "comment" is not a unit
            Assert.Equal(500, cfg.Naval.Share[(int)R.UnitClass.Sea]);
            Assert.Equal(4000, Assert.Single(cfg.Naval.UnitFixed).Value);
            Assert.Empty(cfg.Naval.DistrictFixed);
        }

        [Fact]
        public void ASettingWrittenTwiceCountsAsItsLast()
        {
            // the JSON reader's rule, said in the guide: a second block REPLACES the first, it is not merged into it
            var cfg = Read(@"{ ""revealedBy"": { ""sea"": ""land"", ""units"": { ""Sub"": ""naval"" } }, ""revealedBy"": { ""air"": ""naval"" } }");
            Assert.Equal(new[] { R.Kind.Land, R.Kind.Naval, R.Kind.Naval }, cfg.RevealedBy);
            Assert.Empty(cfg.UnitRevealedBy);
        }

        [Fact]
        public void AListNamesSeveralValuesInAnyOrderAndOneInAListIsThatOne()
        {
            var cfg = Read(@"{ ""revealedBy"": { ""land"": [ ""land"" ], ""sea"": [ ""air"", "" Naval "" ], ""air"": [ ""air"", ""land"", ""naval"", ""air"" ] } }");
            Assert.Equal(new[] { R.Kind.Land, R.Kind.Naval | R.Kind.Air, R.Kind.Land | R.Kind.Naval | R.Kind.Air }, cfg.RevealedBy);
            Assert.Equal("naval+air", R.Word(cfg.RevealedBy[1]));
            Assert.Equal("land+naval+air+security", R.Word(R.All));
            Assert.Equal("land", R.Word(R.Kind.Land));
        }

        [Theory]
        [InlineData("{}", null)]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } } }", "naval")]
        [InlineData(@"{ ""airDetection"": { ""shareOfRegular"": { ""air"": 0 } } }", "air")]
        [InlineData(@"{ ""airDetection"": { ""shareOfRegular"": { ""air"": 0 }, ""infrastructure"": { ""Radar"": 1 } } }", null)]
        [InlineData(@"{ ""airDetection"": { ""shareOfRegular"": { ""air"": 0 }, ""infrastructure"": { ""Radar"": 0 } } }", "air")]
        [InlineData(@"{ ""revealedBy"": { ""air"": ""land"" }, ""airDetection"": { ""shareOfRegular"": { ""air"": 0 } } }", null)]                      // nobody needs it
        [InlineData(@"{ ""revealedBy"": { ""air"": [ ""land"", ""air"" ] }, ""airDetection"": { ""shareOfRegular"": { ""air"": 0 } } }", null)]          // the other value still finds them
        [InlineData(@"{ ""revealedBy"": { ""air"": ""land"", ""units"": { ""Ghost"": ""air"" } }, ""airDetection"": { ""shareOfRegular"": { ""air"": 0 } } }", "air")]
        [InlineData(@"{ ""revealedBy"": { ""units"": { ""Spy"": ""security"", ""Agent"": ""security"" } }, ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } } }", "naval, security")]   // both, each once
        [InlineData(@"{ ""revealedBy"": { ""sea"": ""land"", ""units"": { ""Frogman"": [ ""naval"", ""security"" ] } }, ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } } }", "naval+security")]
        [InlineData(@"{ ""revealedBy"": { ""units"": { ""Frogman"": [ ""naval"", ""security"" ] } } }", null)]          // ships give naval
        public void AValueThatFindsUnitsAloneAndThatNothingGivesIsNamed(string json, string value) => Assert.Equal(value, Read(json).FoundByNothing);

        [Fact]
        public void AFileInWhichNothingGivesNavalDetectionIsNoticed()
        {
            Assert.True(Read("{}").Naval.Any);                                                              // ships give it by default
            Assert.False(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } } }").Naval.Any);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0, ""districts"": 0.1 } } }").Naval.Any);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""units"": { ""Destroyer"": 3 } } }").Naval.Any);
            Assert.True(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""districts"": { ""Buoy"": 2 } } }").Naval.Any);
            Assert.False(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""units"": { ""Destroyer"": 0 } } }").Naval.Any);
        }

        [Fact]
        public void AFileThatRevealsNothingByTheNavalValueLeavesTheGameAlone()
        {
            Assert.False(Read(@"{ ""revealedBy"": { ""sea"": ""land"", ""air"": ""land"" } }").AnyTarget);
            Assert.True(Read(@"{ ""revealedBy"": { ""sea"": ""land"" } }").AnyTarget);   // aircraft are found by the air value
            Assert.True(Read(@"{ ""revealedBy"": { ""sea"": ""land"", ""air"": ""land"", ""units"": { ""Sub"": [ ""land"", ""naval"" ] } } }").AnyTarget);
            Assert.True(Read(@"{ ""revealedBy"": { ""sea"": ""land"", ""air"": ""naval"" } }").AnyTarget);
            Assert.False(Read(@"{ ""revealedBy"": { ""sea"": ""land"", ""air"": ""land"", ""units"": { ""Sub"": ""land"" } } }").AnyTarget);
        }

        [Fact]
        public void TheShippedExampleIsWhatTheGuideSaysItIs()
        {
            string root = AppDomain.CurrentDomain.BaseDirectory;
            while (root != null && !System.IO.File.Exists(System.IO.Path.Combine(root, "HumankindAssetFramework.csproj"))) root = System.IO.Path.GetDirectoryName(root);
            Assert.True(root != null, "the repository root was not found above the test binaries");
            var cfg = R.Parse(System.IO.File.ReadAllText(System.IO.Path.Combine(root, "docs", "haf_naval_stealth.example.json")), out string problem);
            Assert.True(cfg != null, problem);   // a name in it that is no setting would switch the file off
            // the starting point the guide promises: ships found by the naval value, ships give their regular value, the buoy its 2
            Assert.Equal(new[] { R.Kind.Land, R.Kind.Naval, R.Kind.Air }, cfg.RevealedBy);
            Assert.Equal(new[] { 0, 1000, 0 }, cfg.Naval.Share);
            Assert.Equal(0, cfg.Naval.DistrictShare);
            // spies, partisans and special forces by security alone
            Assert.Equal(new[] { "LandUnit_Era3_Common_SecretAgents", "LandUnit_Era3_Common_Spies", "LandUnit_Era4_Common_SpyMasters", "LandUnit_Era5_AustriaHungary_EvidenzbureauAgents",
                                 "LandUnit_Era5_Common_Partisans", "LandUnit_Era6_Common_Commandos", "LandUnit_Era6_Common_SpecialForces" }, cfg.UnitRevealedBy.Keys.OrderBy(x => x, StringComparer.Ordinal));
            Assert.All(cfg.UnitRevealedBy.Values, k => Assert.Equal(R.Kind.Security, k));
            Assert.Empty(cfg.Naval.UnitFixed);
            var buoy = Assert.Single(cfg.Naval.DistrictFixed);
            Assert.Equal("Extension_Base_SonarBuoy", buoy.Key);
            Assert.Equal(2000, buoy.Value);
            // air: aircraft give their regular value; the radar station and the units and district the guide lists have one of their own
            Assert.Equal(new[] { 0, 0, 1000 }, cfg.Air.Share);
            Assert.Equal(0, cfg.Air.DistrictShare);
            Assert.Equal(new[] { "LandUnit_Era6_Common_AntiAirDefence=2000", "LandUnit_Era6_Common_AntiAirGuns=1000", "NavalUnit_Era6_Common_MissileCruisers=2000", "NavalUnit_Era6_Common_MissileDestroyers=2000" },
                         cfg.Air.UnitFixed.Select(x => x.Key + "=" + x.Value).OrderBy(x => x, StringComparer.Ordinal));
            Assert.Equal(new[] { "Extension_Base_Airfield=1000", "Extension_Base_EnchInsularAirfield=1000", "Extension_Base_MountainTopRadarStation=10000" },
                         cfg.Air.DistrictFixed.Select(x => x.Key + "=" + x.Value).OrderBy(x => x, StringComparer.Ordinal));
            // security: the four spies, twelve scouts with 1 each, one district, five infrastructures; nothing by a share
            Assert.Equal(new[] { 0, 0, 0 }, cfg.Security.Share);
            Assert.Equal(0, cfg.Security.DistrictShare);
            Assert.Equal(new[] { "LandUnit_Era4_Common_SpyMasters", "LandUnit_Era5_AustriaHungary_EvidenzbureauAgents" }, cfg.Security.UnitFixed.Where(x => x.Value == 2000).Select(x => x.Key).OrderBy(x => x, StringComparer.Ordinal));
            Assert.Equal(14, cfg.Security.UnitFixed.Count(x => x.Value == 1000));
            Assert.Equal(16, cfg.Security.UnitFixed.Count);
            Assert.Equal("Extension_Era6_USA=3000", string.Join(",", cfg.Security.DistrictFixed.Select(x => x.Key + "=" + x.Value)));
            Assert.Equal(new[] { "Infrastructure_Money_Family05_02=1000", "Infrastructure_PublicOrder_Family01_01=1000", "Infrastructure_PublicOrder_Family01_02=2000",
                                 "Infrastructure_PublicOrder_Family05B_01=1000", "Infrastructure_PublicOrder_Family05_01=3000" },
                         cfg.Security.InfrastructureFixed.Select(x => x.Key + "=" + x.Value).OrderBy(x => x, StringComparer.Ordinal));
            Assert.Empty(cfg.Naval.InfrastructureFixed);
            Assert.Empty(cfg.Air.InfrastructureFixed);
            Assert.Equal(500, cfg.OneFactor);
            Assert.True(cfg.AnyTarget);
            Assert.Null(cfg.FoundByNothing);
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
            Assert.Equal(R.Kind.Land, R.RevealedBy(cfg, "NavalUnit_Frigate", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "NavalUnit_Submarine", R.UnitClass.Sea));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "LandUnit_Frogmen", R.UnitClass.Land));
            Assert.Equal(Both, R.RevealedBy(cfg, "LandUnit_Spies", R.UnitClass.Land));
            Assert.Equal(R.Kind.Naval, R.RevealedBy(cfg, "AirUnit_StealthBomber", R.UnitClass.Air));
            Assert.Equal(Both, R.RevealedBy(cfg, null, R.UnitClass.Land));
            // a name is matched exactly: another case is another unit
            Assert.Equal(R.Kind.Land, R.RevealedBy(cfg, "navalunit_submarine", R.UnitClass.Sea));
        }

        [Fact]
        public void AnArmyIsTheKindItsUnitsShareAndBothWhenTheyDiffer()
        {
            Assert.Equal(R.Kind.Naval, R.Merge(null, R.Kind.Naval));
            Assert.Equal(R.Kind.Naval, R.Merge(R.Kind.Naval, R.Kind.Naval));
            Assert.Equal(R.Kind.Land, R.Merge(R.Kind.Land, R.Kind.Land));
            Assert.Equal(Both, R.Merge(R.Kind.Naval, R.Kind.Land));
            Assert.Equal(Both, R.Merge(R.Kind.Land, R.Kind.Naval));
            Assert.Equal(Both, R.Merge(Both, R.Kind.Land));
            Assert.Equal(Both, R.Merge(Both, Both));
            Assert.Equal(Both, R.Merge(R.Kind.Naval, Both));
            Assert.Equal(Both, R.Merge(null, Both));
            Assert.Equal(R.All, R.Merge(R.Merge(Both, R.Kind.Air), R.Kind.Security));
            Assert.Equal(R.Kind.Naval | R.Kind.Air, R.Merge(R.Kind.Air, R.Kind.Naval));   // the regular value finds neither
        }

        // kinds: 1 land, 2 naval, 4 air, and their sums
        [Theory]
        [InlineData(1, 4000, 9000, 7000, 4000)]
        [InlineData(2, 4000, 9000, 7000, 9000)]
        [InlineData(4, 4000, 9000, 7000, 7000)]
        [InlineData(2, 4000, 0, 7000, 0)]       // a submarine under a spy catcher and a radar is not found
        [InlineData(1, 0, 9000, 7000, 0)]       // a spy beside a destroyer alone is not found
        [InlineData(4, 4000, 9000, 0, 0)]       // a stealth bomber over a scout and a destroyer is not found
        [InlineData(3, 4000, 9000, 9500, 9000)]
        [InlineData(3, 4000, 1000, 9500, 4000)]
        [InlineData(5, 4000, 9000, 7000, 7000)]
        [InlineData(6, 9500, 4000, 7000, 7000)]
        [InlineData(6, 9500, 8000, 7000, 8000)]
        [InlineData(7, 1000, 2000, 3000, 3000)]
        public void TheDetectionThatAppliesFollowsTheKind(int kind, int land, int naval, int air, int expected) =>
            Assert.Equal(expected, R.Against((R.Kind)kind, land, naval, air));

        // ---- an air strike ----

        [Theory]
        [InlineData(1, false)] [InlineData(2, false)] [InlineData(3, false)]   // found by land, naval, or either: the game's own rule
        [InlineData(4, true)] [InlineData(5, true)] [InlineData(6, true)] [InlineData(7, true)]
        public void OnlyAircraftTheAirValueFindsAreLookedAtWhenTheyStrike(int kind, bool seen) => Assert.Equal(seen, R.SeenStriking((R.Kind)kind));

        [Theory]
        [InlineData(21000, 8000, 13000)]
        [InlineData(8000, 8000, 0)]
        [InlineData(8000, 9000, 0)]                     // never below 0
        [InlineData(8001, 8000, 1)]
        [InlineData(5000, 0, 5000)]
        [InlineData(5000, -3000, 5000)]                 // detection below 0 gives nothing back
        [InlineData(0, 4000, 0)]
        [InlineData(-2147483647, 2147483647, 0)]        // no wrap-around
        public void AStrikeTakesTheAirDetectionOffTheStealth(int stealth, int air, int left) => Assert.Equal(left, R.AfterStrike(stealth, air));

        // ---- who gives naval detection ----

        [Fact]
        public void AUnitGivesItsOwnFixedValueElseItsClasssShareOfItsRegularDetection()
        {
            var cfg = Read(Full);
            Assert.Equal(6000, R.UnitGives(cfg.Naval, "NavalUnit_Frigate", R.UnitClass.Sea, 3000));       // sea: twice its regular value
            Assert.Equal(2250, R.UnitGives(cfg.Naval, "LandUnit_Scout", R.UnitClass.Land, 3000));         // land: three quarters
            Assert.Equal(1500, R.UnitGives(cfg.Naval, "AirUnit_Fighter", R.UnitClass.Air, 3000));         // air: half
            Assert.Equal(0, R.UnitGives(Read("{}").Naval, "LandUnit_Scout", R.UnitClass.Land, 3000));     // by default only ships give
            Assert.Equal(3000, R.UnitGives(Read("{}").Naval, "NavalUnit_Frigate", R.UnitClass.Sea, 3000));
            Assert.Equal(2000, R.UnitGives(cfg.Naval, null, R.UnitClass.Sea, 1000));                      // a unit with no name is its class
            Assert.Equal(5000, R.UnitGives(cfg.Naval, "NavalUnit_Destroyer", R.UnitClass.Sea, 3000));     // its own value replaces the share
            Assert.Equal(5000, R.UnitGives(cfg.Naval, "NavalUnit_Destroyer", R.UnitClass.Sea, 0));        // ... also when it has no regular detection
            Assert.Equal(2500, R.UnitGives(cfg.Naval, "AirUnit_Patrol", R.UnitClass.Air, 9000));
            Assert.Equal(0, R.UnitGives(cfg.Naval, "NavalUnit_Frigate", R.UnitClass.Sea, -2000));         // a negative regular value gives nothing
        }

        [Fact]
        public void ADistrictLikewise()
        {
            var cfg = Read(Full);
            Assert.Equal(500, R.DistrictGives(cfg.Naval, "Extension_Airfield", 2000));
            Assert.Equal(3000, R.DistrictGives(cfg.Naval, "Extension_SonarBuoy", 2000));
            Assert.Equal(0, R.DistrictGives(Read("{}").Naval, "Extension_SonarBuoy", 2000));   // by default a district gives none
            Assert.Equal(500, R.DistrictGives(cfg.Naval, null, 2000));
            Assert.Equal(0, R.DistrictGives(cfg.Naval, "Extension_Airfield", -2000));          // a negative regular value gives nothing
            Assert.Equal(0, R.Territory(-3000, 0, 1000, 0, 1000));                          // ... and a territory's value is never below 0
        }

        [Fact]
        public void AnInfrastructureGivesItsOwnLineOnlyAndItsSumStandsUnderTheFactor()
        {
            var cfg = Read(@"{ ""airDetection"": { ""infrastructure"": { ""Radar"": 2.5 } } }");
            Assert.Equal(2500, R.InfrastructureGives(cfg.Air, "Radar"));
            Assert.Equal(0, R.InfrastructureGives(cfg.Air, "radar"));
            Assert.Equal(0, R.InfrastructureGives(cfg.Air, null));
            Assert.Equal(0, R.InfrastructureGives(cfg.Naval, "Radar"));
            Assert.Equal(6500, R.Territory(4000, 0, 0, 2500, 1000));
            Assert.Equal(3750, R.Territory(0, 0, 0, 2500, 1500));
            // a sum or a product beyond an int stays at the highest int, never a negative number
            Assert.Equal(int.MaxValue, R.Territory(int.MaxValue, int.MaxValue, int.MaxValue, 0, 1000));
            Assert.Equal(int.MaxValue, R.Territory(0, 0, 0, 10000000L * 1000, 2000));
        }

        [Fact]
        public void ATerritorysValueIsTheGamesOwnFormula()
        {
            // (best army + best squadron + best district) x the empire's factor, the product truncated as FixedPoint does
            Assert.Equal(6000, R.Territory(4000, 0, 2000, 0, 1000));
            Assert.Equal(7500, R.Territory(4000, 0, 2000, 0, 1250));
            Assert.Equal(0, R.Territory(4000, 1000, 2000, 0, 0));
            Assert.Equal(2333, R.Territory(1000, 0, 0, 0, 2333));
            Assert.Equal(3999, R.Times(3333, 1200));                 // 3999.6 truncates: (long)3333 * 1200 / 1000
            Assert.Equal(int.MaxValue / 1000 * 1000, R.Times(int.MaxValue / 1000 * 1000, 1000));
            Assert.Equal(0, R.Territory(0, 0, 0, 0, 5000));
        }

        [Fact]
        public void LargeDetectionValuesAreScaledBeforeTheyAreClamped()
        {
            long army = R.UnitGives(Read(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 100 } } }").Naval,
                                   "NavalUnit_Frigate", R.UnitClass.Sea, 30000000);
            Assert.Equal(3000000000L, army);
            Assert.Equal(1500000000, R.Territory(1500000000, 1500000000, 0, 0, 500));
            Assert.Equal(1500000000, R.Territory(0, 0, 0, 3000000000L, 500));
            Assert.Equal(int.MaxValue, R.Territory(0, 0, 0, 10000000000000L, int.MaxValue));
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
        [InlineData(int.MaxValue, "2147484")]
        public void AValueIsShownRoundedUpLikeTheGames(int raw, string shown) => Assert.Equal(shown, R.Shown(raw));

        [Fact]
        public void ThePinKeepsTheGamesTextAndGetsTheNavalAndAirValuesUnderIt()
        {
            Assert.Equal("<c=D08F70>4</c>\n<c=6EC6FF>2</c>  <c=F2C14E>3</c>", R.PinText(R.DefaultPinText, "4 [StealthDetection]", 2000, 3000));
            Assert.Equal("<c=D08F70>Land 4</c> <c=6EC6FF>Naval 2</c> <c=F2C14E>Air 3</c>", R.PinText(R.DefaultLabelText, "4", 2000, 3000));
            Assert.Equal("4 / 3 / 1", R.PinText("{0} / {1} / {2}", "4", 2500, 1000));
            // one of the two is enough
            Assert.Equal("4 / 0 / 1", R.PinText("{0} / {1} / {2}", "4", 0, 1000));
            Assert.Equal("4 / 1 / 0", R.PinText("{0} / {1} / {2}", "4", 1000, 0));
            // neither: the game's own text, untouched
            Assert.Equal("4[StealthDetection]", R.PinText(R.DefaultPinText, "4[StealthDetection]", 0, 0));
            Assert.Equal("4", R.PinText("{0} / {1}", "4", -1, -1));
            // an empty format switches the display off; a null game text is an empty one
            Assert.Equal("4", R.PinText("", "4", 2000, 3000));
            Assert.Equal("4", R.PinText(null, "4", 2000, 3000));
            Assert.Equal("4", R.PinText("   ", "4", 2000, 3000));
            Assert.Equal("4 / 2", R.PinText("  {0} / {1}  ", "4", 2000, 3000));   // the format is trimmed
            Assert.Equal(" / 2", R.PinText("{0} / {1}", null, 2000, 3000));
        }

        [Fact]
        public void WhereTheReaderAskedAboutTheTerritoryTwoZerosAreShownToo()
        {
            Assert.Equal("<c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c>", R.PinText(R.DefaultLabelText, "4", 0, 0, true));
            Assert.Equal("<c=D08F70>Land 4</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c>", R.PinText(R.DefaultLabelText, "4", -1, -1, true));
            Assert.Equal("<c=D08F70>Land 4</c> <c=6EC6FF>Naval 2</c> <c=F2C14E>Air 0</c>", R.PinText(R.DefaultLabelText, "4", 2000, 0, true));
            Assert.Equal("4", R.PinText("", "4", 0, 0, true));   // an empty format still switches it off
        }

        const string Strikes = " Hidden aircraft it finds striking here are named, and lose that much stealth.";
        [Fact]
        public void TheDefaultLabelOfAnEarlierBuildBecomesTodays()
        {
            const string earlier = "Land {0}  <c=6EC6FF>Naval {1}</c>  <c=F2C14E>Air {2}</c>";   // as a config file of 2026-12-30 holds it
            Assert.Equal(R.DefaultLabelText, R.FormatFor(earlier, true, false));
            Assert.Equal(R.SecurityLabelText, R.FormatFor(earlier + " ", true, true));
            Assert.Equal(earlier, R.FormatFor(earlier, false, false));                       // as a text for the pin it is somebody's own
            Assert.Equal("My " + earlier, R.FormatFor("My " + earlier, true, false));        // and so is one that was changed
            const string wider = "<c=D08F70>Land {0}</c>  <c=6EC6FF>Naval {1}</c>  <c=F2C14E>Air {2}</c>";   // and one of the next day
            Assert.Equal(R.DefaultLabelText, R.FormatFor(wider, true, false));
            Assert.Equal(R.SecurityLabelText, R.FormatFor(wider, true, true));
            Assert.Equal("<c=D08F70>Land {0}</c> <c=6EC6FF>Naval {1}</c> <c=F2C14E>Air {2}</c> <c=C9A0FF>Security {3}</c>", R.SecurityLabelText);
        }

        [Fact]
        public void TheDefaultPinOfAnEarlierBuildBecomesTodays_WithTheLandNumberInItsOwnColour()
        {
            const string earlier = "{0}\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>";   // as a config file of 2026-12-30 holds it
            Assert.Equal("<c=D08F70>{0}</c>\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>", R.FormatFor(earlier, false, false));
            Assert.Equal("<c=D08F70>{0}</c>  <c=C9A0FF>{3}</c>\n<c=6EC6FF>{1}</c>  <c=F2C14E>{2}</c>", R.FormatFor(earlier, false, true));
            Assert.Equal(earlier, R.FormatFor(earlier, true, false));                   // as a text for the popup it is somebody's own
            Assert.Equal("My " + earlier, R.FormatFor("My " + earlier, false, false));  // and so is one that was changed
        }

        [Theory]
        [InlineData("5 [StealthDetection]", "5")]
        [InlineData("12[StealthDetection]", "12")]
        [InlineData("5", "5")]
        [InlineData("", "")]
        [InlineData("[StealthDetection]", "[StealthDetection]")]   // nothing else in it: not taken away
        [InlineData("[StealthDetection] 5", "[StealthDetection] 5")]
        [InlineData("5]", "5]")]
        public void TheDetectionSignBehindTheGamesNumberGoesOnlyWhereOtherNumbersStandBesideIt(string game, string number)
        {
            Assert.Equal(number, R.WithoutSign(game));
            Assert.Equal("<c=D08F70>" + number + "</c>  <c=C9A0FF>1</c>\n<c=6EC6FF>3</c>  <c=F2C14E>2</c>", R.PinText(R.SecurityPinText, game, 3000, 2000, false, 1000));
            Assert.Equal(game, R.PinText(R.SecurityPinText, game, 0, 0));
        }

        const string LandIs = "<c=D08F70>Land</c> is the game's normal detection, from any unit or district.";
        const string NavalIs = "\n<c=6EC6FF>Naval</c> comes from ships.", AirIs = "\n<c=F2C14E>Air</c> comes from aircraft.";

        [Theory]
        [InlineData("\"land\"", "\"naval\"", "\"air\"", "", " It finds hidden land units.", " It finds hidden ships.", " It finds hidden aircraft." + Strikes)]
        [InlineData("\"land\"", "\"naval\"", "\"land\"", "", " It finds hidden land units and aircraft.", " It finds hidden ships.", "")]
        [InlineData("\"land\"", "[\"land\",\"naval\"]", "\"naval\"", "", " It finds hidden land units.", " It finds hidden aircraft.", "\nHidden ships are found by the highest of Land and Naval.")]
        [InlineData("\"naval\"", "\"naval\"", "\"naval\"", "", "", " It finds hidden land units, ships and aircraft.", "")]
        [InlineData("\"land\"", "\"land\"", "\"land\"", "\"NavalUnit_Submarine\": \"naval\"", " It finds hidden land units, ships and aircraft.", " It alone finds hidden Submarine.", "")]
        [InlineData("[\"air\",\"naval\"]", "\"naval\"", "[\"land\",\"naval\",\"air\"]", "", "", " It finds hidden ships.", Strikes + "\nHidden land units are found by the highest of Naval and Air.\nHidden aircraft are found by the highest of Land, Naval and Air.")]
        [InlineData("\"land\"", "\"naval\"", "\"land\"", "\"AirUnit_Bomber\": \"air\"", " It finds hidden land units and aircraft.", " It finds hidden ships.", " It alone finds hidden Bomber." + Strikes)]   // one unit is enough
        public void ThePopupSaysWhichValueFindsWhat(string land, string sea, string air, string units, string byLand, string byNaval, string rest) =>
            Assert.Equal(LandIs + byLand + NavalIs + byNaval + AirIs + rest, R.Explain(Read("{ \"revealedBy\": { \"land\": " + land + ", \"sea\": " + sea + ", \"air\": " + air + ", \"units\": { " + units + " } } }")));

        [Theory]
        [InlineData("\"shareOfRegular\": { \"sea\": 1 }, \"districts\": { \"Extension_Buoy\": 2 }", " comes from ships and certain districts.")]
        [InlineData("\"shareOfRegular\": { \"land\": 0.1, \"sea\": 0, \"air\": 1, \"districts\": 0.5 }, \"units\": { \"A\": 3 }, \"districts\": { \"B\": 2 }", " comes from land units, aircraft, certain units and districts.")]
        [InlineData("\"shareOfRegular\": { \"sea\": 1 }, \"units\": { \"A\": 0 }, \"districts\": { \"B\": 0 }, \"infrastructure\": { \"C\": 0 }", " comes from ships.")]   // a fixed 0 gives nothing
        [InlineData("\"shareOfRegular\": { \"sea\": 0 }, \"infrastructure\": { \"C\": 1 }", " comes from certain infrastructure.")]
        [InlineData("\"shareOfRegular\": { \"sea\": 0 }", " detection is given by nothing.")]
        public void ThePopupSaysWhereTheNavalValueComesFrom(string navalDetection, string said) =>
            Assert.Contains("\n<c=6EC6FF>Naval</c>" + said + " It finds hidden ships.", R.Explain(Read("{ \"navalDetection\": { " + navalDetection + " } }")));

        [Fact]
        public void WhereNothingGivesAirDetectionThePopupDoesNotSpeakOfStrikes()
        {
            string said = R.Explain(Read("{ \"airDetection\": { \"shareOfRegular\": { \"air\": 0 } } }"));
            Assert.Contains("Air</c> detection is given by nothing. It finds hidden aircraft.", said);
            Assert.DoesNotContain("strik", said);
        }

        [Fact]
        public void AFormatCannotLoseTheRegularValueOrThrow()
        {
            // without {0} the game's text still stands in front
            Assert.Equal("4 naval {2", R.PinText("naval {{1}", "4", 2000, 3000));
            Assert.Equal("4 ~2", R.PinText("~{1}", "4", 2000, 3000));
            // stray braces are text, and a game text that holds {1} is not filled in a second time
            Assert.Equal("{1} } 2 {", R.PinText("{0} } {1} {", "{1}", 2000, 3000));
            Assert.Equal("4 {9} 2", R.PinText("{0} {9} {1}", "4", 2000, 3000));
            Assert.Equal("4{", R.PinText("{0}{", "4", 2000, 3000));
        }

        // ---- the number of units ----

        [Theory]
        [InlineData("0.5", 500)]
        [InlineData("0", 0)]
        [InlineData("1", 1000)]
        [InlineData("0.333", 333)]
        [InlineData("0.0004", 0)]
        public void TheDiminishingFactorIsRead(string written, int thousandths)
        {
            var cfg = Read("{ \"unitQuantity\": { \"comment\": 1, \"diminishingFactor\": " + written + " } }");
            Assert.Equal(new[] { thousandths, thousandths, thousandths, thousandths }, cfg.QuantityFactor);   // one number is all four values
            Assert.Equal(thousandths, cfg.OneFactor);
            Assert.Equal(thousandths > 0, cfg.CountsLandQuantity);
            Assert.Equal(thousandths > 0, cfg.CountsQuantity);
        }

        [Theory]
        [InlineData(@"{ ""unitQuantity"": 0.5 }", "\"unitQuantity\" is not an object")]
        [InlineData(@"{ ""unitQuantity"": { ""diminishingFactor"": 1.001 } }", "unitQuantity.diminishingFactor: 1.001 is not a number from 0 to 1")]
        [InlineData(@"{ ""unitQuantity"": { ""diminishingFactor"": { ""naval"": 2 } } }", "unitQuantity.diminishingFactor.naval: 2 is not a number from 0 to 1")]
        [InlineData(@"{ ""unitQuantity"": { ""diminishingFactor"": { ""sea"": 0.5 } } }", "unitQuantity.diminishingFactor.sea is not a setting (the settings are land, naval, air and security, in lower case)")]
        [InlineData(@"{ ""unitQuantity"": { ""diminishingFactor"": -0.5 } }", "unitQuantity.diminishingFactor: -0.5 is not a number from 0 to 1")]
        [InlineData(@"{ ""unitQuantity"": { ""diminishingFactor"": ""0.5"" } }", "unitQuantity.diminishingFactor: \"0.5\" is not a number from 0 to 1")]
        [InlineData(@"{ ""unitQuantity"": { ""factor"": 0.5 } }", "unitQuantity.factor is not a setting")]
        [InlineData(@"{ ""UnitQuantity"": { ""diminishingFactor"": 0.5 } }", "\"UnitQuantity\" is not a setting")]
        public void AWrongDiminishingFactorSwitchesTheFileOff(string json, string said)
        {
            Assert.Null(R.Parse(json, out string problem));
            Assert.StartsWith(said, problem);
        }

        [Fact]
        public void AFileThatOnlyCountsTheNumberOfUnitsStillChangesTheGame()
        {
            const string vanilla = @"""revealedBy"": { ""sea"": ""land"", ""air"": ""land"" }";
            Assert.False(Read("{ " + vanilla + " }").Changes);
            Assert.False(Read("{ " + vanilla + @", ""unitQuantity"": { ""diminishingFactor"": 0 } }").Changes);
            var cfg = Read("{ " + vanilla + @", ""unitQuantity"": { ""diminishingFactor"": 0.5 } }");
            Assert.True(cfg.Changes);
            Assert.False(cfg.AnyTarget);
            Assert.True(Read("{}").Changes);
        }

        // the sum by its own definition, s1 + s2 r + s3 r^2 + ..., the strongest first, in exact decimals
        static decimal ByDefinition(int[] strengths, decimal r)
        {
            decimal sum = 0, weight = 1;
            foreach (int s in strengths.OrderByDescending(x => x)) { sum += s * weight; weight *= r; }
            return sum;
        }

        [Theory]
        [InlineData(500, 0)]
        [InlineData(500, 5000, 5000)]
        [InlineData(500, 7500, 5000, 5000)]
        [InlineData(500, 8750, 5000, 5000, 5000)]
        [InlineData(500, 6750, 3000, 1000, 5000)]           // 5 + 1.5 + 0.25, whatever order they stand in
        [InlineData(500, 6750, 5000, 3000, 1000)]
        [InlineData(500, 5000, 0, 5000, 0)]                 // a unit that detects nothing adds nothing and takes no place
        [InlineData(500, 1937, 1000, 1000, 1000, 1000, 1000)] // 1.9375: cut to thousandths once, at the end
        [InlineData(0, 5000, 3000, 5000, 5000)]             // the best alone
        [InlineData(1000, 13000, 3000, 5000, 5000)]         // the plain sum
        [InlineData(333, 1443, 1000, 1000, 1000)]           // 1 + 0.333 + 0.110889 = 1.443889
        public void ManyUnitsCountEachForLessThanTheOneBefore(int factor, int together, params int[] strengths)
        {
            if (factor > 0) Assert.Equal((int)Math.Floor(ByDefinition(strengths, factor / 1000m)), together);   // the row itself
            Assert.Equal(together, R.Together(strengths.Select(x => (long)x).ToArray(), strengths.Length, factor));
        }

        [Fact]
        public void ManyUnitsNeverGiveMoreThanTheStrongestDividedByOneMinusTheFactor_AndEveryOneHelps()
        {
            foreach (int factor in new[] { 100, 500, 800 })
            {
                long before = 0;
                for (int n = 1; n <= 200; n++)
                {
                    long now = R.Together(Enumerable.Repeat(5000L, n).ToArray(), n, factor);
                    Assert.True(n > 3 ? now >= before : now > before, $"{factor} {n}");
                    Assert.True(now <= 5000 * 1000 / (1000 - factor), $"{factor} {n}: {now}");
                    before = now;
                }
                Assert.InRange(before, 5000L * 1000 / (1000 - factor) - 2, 5000L * 1000 / (1000 - factor));   // and gets there
            }
        }

        [Fact]
        public void OnlyTheUnitsCountedAreLookedAt_AndHugeNumbersDoNotWrapAround()
        {
            Assert.Equal(1500, R.Together(new long[] { 1000, 1000, 9000 }, 2, 500));
            Assert.Equal(1500, R.Together(new long[] { 1000, 1000, 500 }, 2, 500));   // what a longer row left behind is not sorted in
            Assert.Equal(1000, R.Together(new long[] { 1000, 1000, 9000 }, 2, 0));
            Assert.Equal(0, R.Together(new long[4], 0, 500));
            Assert.Equal(0, R.Together(new long[] { -5000, -1 }, 2, 500));
            Assert.Equal(50L * int.MaxValue, R.Together(Enumerable.Repeat((long)int.MaxValue, 50).ToArray(), 50, 1000));   // cut behind the detection factor, not here
            Assert.Equal(long.MaxValue / 2000000, R.Together(Enumerable.Repeat(100L * int.MaxValue, 5000).ToArray(), 5000, 1000));
        }

        [Fact]
        public void TheLandValueIsTheGamesOwnWithTheFurtherUnitsOnTop_UnderTheSameFactor()
        {
            Assert.Equal(6000, R.Land(6000, 0, 0, 0, 1000));
            Assert.Equal(8000, R.Land(6000, 1500, 500, 0, 1000));
            Assert.Equal(12000, R.Land(9000, 1500, 500, 0, 1500));
            Assert.Equal(6000, R.Land(6000, 1500, 500, 0, 0));
            Assert.Equal(int.MaxValue, R.Land(int.MaxValue, int.MaxValue, int.MaxValue, 0, 1500));
            Assert.Equal(1500000000, R.Land(0, 1500000000, 1500000000, 0, 500));   // scaled first, cut to an int after
            Assert.Equal(9000, R.Land(6000, 0, 0, 3000, 1000));
            // a detector that failed takes away what it had given, and never more than all of it
            Assert.Equal(1000, R.Land(6000, -5000, 0, 0, 1000));
            Assert.Equal(1500, R.Land(9000, -5000, 1000, -1000, 1500));
            Assert.Equal(0, R.Land(6000, -5000, 0, -1000, 1000));
            Assert.Equal(0, R.Land(6000, -5000, -5000, -1000, 1000));
            Assert.Equal(0, R.Land(int.MaxValue, long.MinValue / 8, 0, 0, 1500));
            Assert.Equal(1500000000, R.Territory(R.Together(new[] { 1500000000L, 1500000000L }, 2, 1000), 0, 0, 0, 500));
        }

        [Theory]
        [InlineData("0.5", "\nMore units detect more: the strongest counts in full, the next for 50%, the one after for 25%, and so on.")]
        [InlineData("0.25", "\nMore units detect more: the strongest counts in full, the next for 25%, the one after for 6.25%, and so on.")]
        [InlineData("1", "\nEvery unit adds its full detection.")]
        [InlineData("0", "")]
        public void ThePopupSaysWhatMoreUnitsDo(string factor, string said)
        {
            string plain = R.Explain(Read("{}"));
            Assert.Equal(plain + said, R.Explain(Read("{ \"unitQuantity\": { \"diminishingFactor\": " + factor + " } }")));
        }

        // ---- the stealth threshold: how hard a hidden unit is to find ----

        const string Hard = @"{ ""stealthThreshold"": { ""comment"": ""x"", ""sea"": 1.5, ""units"": { ""comment"": ""x"", ""NavalUnit_Nuclear"": 5, "" NavalUnit_Steam "": 0 } } }";

        [Fact]
        public void AThresholdIsReadPerClassAndPerUnit_AndIsZeroUnlessTheFileSaysSo()
        {
            var cfg = Read(Hard);
            Assert.Equal(5000, R.ThresholdOf(cfg, "NavalUnit_Nuclear", R.UnitClass.Sea));
            Assert.Equal(0, R.ThresholdOf(cfg, "NavalUnit_Steam", R.UnitClass.Sea));    // its own line beats the class
            Assert.Equal(1500, R.ThresholdOf(cfg, "NavalUnit_Other", R.UnitClass.Sea));
            Assert.Equal(1500, R.ThresholdOf(cfg, null, R.UnitClass.Sea));
            Assert.Equal(0, R.ThresholdOf(cfg, "LandUnit_Spy", R.UnitClass.Land));
            Assert.Equal(0, R.ThresholdOf(cfg, "AirUnit_Ghost", R.UnitClass.Air));
            Assert.True(cfg.AnyThreshold);
            Assert.Equal("land 0, sea 1.5, air 0, 2 unit line(s)", R.ThresholdWords(cfg));
            foreach (string none in new[] { "{}", @"{ ""stealthThreshold"": {} }", @"{ ""stealthThreshold"": { ""land"": 0, ""units"": { ""NavalUnit_Nuclear"": 0 } } }" })
                Assert.False(Read(none).AnyThreshold);
        }

        [Fact]
        public void AFileWithOnlyAThresholdChangesTheGame()
        {
            const string vanilla = @"""revealedBy"": { ""land"": ""land"", ""sea"": ""land"", ""air"": ""land"" }";
            Assert.False(Read("{ " + vanilla + " }").Changes);
            Assert.True(Read("{ " + vanilla + @", ""stealthThreshold"": { ""units"": { ""NavalUnit_Nuclear"": 0.001 } } }").Changes);
        }

        [Theory]
        [InlineData(@"{ ""stealthThreshold"": 5 }", "\"stealthThreshold\" is not an object")]
        [InlineData(@"{ ""stealthThreshold"": { ""Sea"": 5 } }", "stealthThreshold.Sea is not a setting")]
        [InlineData(@"{ ""stealthThreshold"": { ""sea"": -1 } }", "stealthThreshold.sea: -1 is not a number from 0 to 10000")]
        [InlineData(@"{ ""stealthThreshold"": { ""air"": ""5"" } }", "stealthThreshold.air: \"5\" is not a number")]
        [InlineData(@"{ ""stealthThreshold"": { ""units"": 5 } }", "stealthThreshold.units is not an object")]
        [InlineData(@"{ ""stealthThreshold"": { ""units"": { "" "": 5 } } }", "stealthThreshold.units has a line with no unit name")]
        [InlineData(@"{ ""stealthThreshold"": { ""units"": { ""NavalUnit_Nuclear"": 10001 } } }", "stealthThreshold.units.NavalUnit_Nuclear: 10001 is not a number from 0 to 10000")]
        public void AWrongThresholdSwitchesTheFileOffByName(string json, string problem)
        {
            Assert.Null(R.Parse(json, out string said));
            Assert.Contains(problem, said);
        }

        [Theory]
        [InlineData(10000, 5000, 5000)]
        [InlineData(5000, 5000, 0)]        // as much as the threshold does not count
        [InlineData(5001, 5000, 1)]
        [InlineData(3000, 5000, 0)]        // never less than nothing
        [InlineData(3000, 0, 3000)]
        public void WhatADetectorHasLeftPastAThreshold(long detection, int threshold, long left) => Assert.Equal(left, R.Past(detection, threshold));

        [Fact]
        public void TheThresholdComesOffEveryDetectorBeforeTheSum()
        {
            Func<int, long, long> fleet = (ships, each) => R.Together(Enumerable.Range(0, ships).Select(_ => R.Past(each, 5000)).ToArray(), ships, 500);
            Assert.Equal(5000, fleet(1, 10000));      // the table in the guide
            Assert.Equal(7500, fleet(2, 10000));
            Assert.Equal(0, fleet(10, 5000));
        }

        [Fact]
        public void AGroupIsAsEasyToFindAsItsEasiestUnit_ForEachValueApart()
        {
            var group = new R.Hidden();
            Assert.False(group.AnyThreshold);
            group.Add(R.Kind.Naval, 5000);
            Assert.Equal(5000, group[R.NavalValue]);
            Assert.Equal(0, group[R.AirValue]);       // nothing in it is found by air
            group.Add(R.Kind.Naval | R.Kind.Air, 7000);
            Assert.Equal(5000, group[R.NavalValue]);  // the first one stays the easier
            Assert.Equal(7000, group[R.AirValue]);
            group.Add(R.Kind.Land, 2000);
            group.Add(R.Kind.Security, 3000);
            Assert.Equal(R.Kind.Land | R.Kind.Naval | R.Kind.Air | R.Kind.Security, group.Kind);
            Assert.Equal(new[] { 5000, 7000, 3000, 2000 }, new[] { group[R.NavalValue], group[R.AirValue], group[R.SecurityValue], group[R.LandValue] });
            group.Add(R.Kind.Naval, 0);
            Assert.Equal(0, group[R.NavalValue]);
            Assert.True(group.AnyThreshold);
            Assert.Equal(R.Hidden.Of(R.Kind.Air, 1000), R.Hidden.Of(R.Kind.Air, 1000));
            Assert.NotEqual(R.Hidden.Of(R.Kind.Air, 1000), R.Hidden.Of(R.Kind.Air, 2000));
            Assert.NotEqual(R.Hidden.Of(R.Kind.Air, 1000), R.Hidden.Of(R.Kind.Naval, 1000));
            Assert.NotEqual(R.Hidden.Of(R.Kind.Air, 0), R.Hidden.Of(R.Kind.Naval, 0));
        }

        [Theory]
        [InlineData(@"{ ""units"": { ""NavalUnit_Era6_Common_DieselSubmarine"": 2, ""NavalUnit_Era6_Common_NuclearSubmarines"": 5.5 } }", "Nuclear Submarines (5.5) and Diesel Submarine (2)")]
        [InlineData(@"{ ""sea"": 2 }", "ships (2)")]
        [InlineData(@"{ ""land"": 1, ""sea"": 2, ""units"": { ""NavalUnit_Nuclear"": 5 } }", "Nuclear (5), land units (1) and all other ships (2)")]   // a ship is no "other" of the land units
        [InlineData(@"{ ""sea"": 2, ""units"": { ""NavalUnit_Steam"": 0 } }", "ships (2), but not Steam")]
        [InlineData(@"{ ""sea"": 2, ""units"": { ""LandUnit_Era6_Common_SpecialForces"": 3 } }", "Special Forces (3) and ships (2)")]
        [InlineData(@"{ ""units"": { ""NavalUnit_Steam"": 0, ""NavalUnit_Nuclear"": 5 } }", "Nuclear (5)")]
        [InlineData(@"{ ""land"": 2, ""units"": { ""NavalUnit_Steam"": 0, ""LandUnit_Scout"": 0, ""Odd"": 0 } }", "land units (2), but not Scout")]   // a ship is no exception to the land units
        [InlineData(@"{ ""sea"": 2, ""units"": { ""NavalUnit_A"": 9, ""NavalUnit_B"": 8, ""NavalUnit_C"": 7, ""NavalUnit_D"": 6, ""NavalUnit_E"": 5, ""NavalUnit_F"": 4, ""NavalUnit_G"": 3, ""NavalUnit_H"": 2, ""NavalUnit_I"": 1 } }", "A (9), B (8), C (7), D (6), E (5), F (4), G (3), 2 other kinds of units and all other ships (2)")]
        public void ThePopupSaysWhoIsHarderToFind(string thresholds, string who)
        {
            string plain = R.Explain(Read("{}"));
            Assert.Equal(plain + "\nHarder to find: " + who + ". That much is taken off each detector first; one with nothing left finds nothing.", R.Explain(Read(@"{ ""stealthThreshold"": " + thresholds + " }")));
            Assert.Equal(plain, R.Explain(Read(@"{ ""stealthThreshold"": { ""sea"": 0, ""units"": { ""NavalUnit_Nuclear"": 0 } } }")));
        }

        [Theory]
        [InlineData(@"{ ""air"": 1 }", "up to that much")]
        [InlineData(@"{ ""units"": { ""AirUnit_Ghost"": 1 } }", "up to that much")]
        [InlineData(@"{ ""units"": { ""Ghost"": 1 } }", "up to that much")]                          // the name does not say what it is
        [InlineData(@"{ ""sea"": 1, ""units"": { ""AirUnit_Ghost"": 0, ""NavalUnit_Sub"": 2 } }", "lose that much")]
        public void WhatAStrikeCostsIsTheMostItCanBe(string thresholds, string says) => Assert.Contains(says + " stealth.", R.Explain(Read(@"{ ""stealthThreshold"": " + thresholds + " }")));

        const string SpiesBySecurity = @"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": ""security"" } }, ""securityDetection"": { ""units"": { ""LandUnit_Scout"": 1 }, ""infrastructure"": { ""Police"": 3 } }, ""stealthThreshold"": ";
        [Theory]
        [InlineData(SpiesBySecurity + @"{ ""units"": { ""LandUnit_Spy"": 2.999 } } }", null)]
        [InlineData(SpiesBySecurity + @"{ ""units"": { ""LandUnit_Spy"": 3 } } }", "LandUnit_Spy")]
        [InlineData(SpiesBySecurity + @"{ ""land"": 3 } }", "LandUnit_Spy")]                                                                        // by its class; the other land units are found by the land value
        [InlineData(SpiesBySecurity + @"{ ""land"": 3, ""units"": { ""LandUnit_Spy"": 0 } } }", null)]
        [InlineData(@"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": [ ""land"", ""security"" ] } }, ""securityDetection"": { ""infrastructure"": { ""Police"": 3 } }, ""stealthThreshold"": { ""land"": 3 } }", null)]   // the land value may still
        [InlineData(@"{ ""stealthThreshold"": { ""sea"": 9 } }", null)]                                                                             // ships give a share: the game's data decides
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""units"": { ""NavalUnit_Destroyer"": 5 } }, ""stealthThreshold"": { ""sea"": 5, ""units"": { ""NavalUnit_Old"": 4 } } }", "ships")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""districts"": { ""Buoy"": 5 } }, ""stealthThreshold"": { ""units"": { ""NavalUnit_Nuclear"": 5, ""Odd"": 9 } } }", "NavalUnit_Nuclear")]
        [InlineData(@"{ ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 } }, ""stealthThreshold"": { ""sea"": 1 } }", null)]                 // given by nothing: said by the other warning
        [InlineData(@"{ ""revealedBy"": { ""sea"": [ ""naval"", ""air"" ] }, ""navalDetection"": { ""shareOfRegular"": { ""sea"": 0 }, ""districts"": { ""Buoy"": 5 } }, ""stealthThreshold"": { ""sea"": 5 } }", null)]   // aircraft may still
        public void AThresholdThatNothingCanGetPastIsSaid(string json, string who) => Assert.Equal(who, Read(json).OutOfReach);

        // ---- security: police and secret services ----

        const string Police = @"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": ""security"", ""LandUnit_Commandos"": [ ""land"", ""security"" ] } },
            ""securityDetection"": { ""units"": { ""LandUnit_Agent"": 2 }, ""districts"": { ""Extension_Agency"": 5 }, ""infrastructure"": { ""Infrastructure_CityWatch"": 1, ""Infrastructure_Police"": 2.5 } } }";

        [Fact]
        public void SecurityIsGivenAndFindsOnlyWhatTheFileNames()
        {
            var cfg = Read(Police);
            Assert.True(cfg.UsesSecurity);
            Assert.True(cfg.AnyInfrastructure);
            Assert.Null(cfg.FoundByNothing);
            Assert.Equal(R.Kind.Security, R.RevealedBy(cfg, "LandUnit_Spy", R.UnitClass.Land));
            Assert.Equal(R.Kind.Land | R.Kind.Security, R.RevealedBy(cfg, "LandUnit_Commandos", R.UnitClass.Land));
            Assert.Equal(R.Kind.Land, R.RevealedBy(cfg, "LandUnit_Scout", R.UnitClass.Land));
            foreach (R.UnitClass c in Enum.GetValues(typeof(R.UnitClass))) Assert.Equal(0, R.UnitGives(cfg.Security, "SomeUnit", c, 9000));
            Assert.Equal(2000, R.UnitGives(cfg.Security, "LandUnit_Agent", R.UnitClass.Land, 9000));
            Assert.Equal(5000, R.DistrictGives(cfg.Security, "Extension_Agency", 0));
            Assert.Equal(0, R.DistrictGives(cfg.Security, "Extension_Other", 3000));
            Assert.Equal(2500, R.InfrastructureGives(cfg.Security, "Infrastructure_Police"));
            Assert.Equal(0, R.InfrastructureGives(cfg.Air, "Infrastructure_Police"));
            Assert.Equal(1500, R.UnitGives(Read(@"{ ""securityDetection"": { ""shareOfRegular"": { ""land"": 0.5 } } }").Security, "SomeUnit", R.UnitClass.Land, 3000));
        }

        [Fact]
        public void AFileWithoutSecurity_MeansWhatItMeant()
        {
            foreach (string json in new[] { "{}", @"{ ""securityDetection"": { ""comment"": """" } }", @"{ ""securityDetection"": { ""infrastructure"": { ""X"": 0 } } }" })
            {
                var cfg = Read(json);
                Assert.False(cfg.UsesSecurity);
                Assert.Equal(new[] { R.Kind.Land, R.Kind.Naval, R.Kind.Air }, cfg.RevealedBy);
                Assert.DoesNotContain("Security", R.Explain(cfg));
            }
        }

        [Fact]
        public void SpiesThatNothingCanFindAreSaid()
        {
            Assert.Equal("security", Read(@"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": ""security"" } } }").FoundByNothing);
            Assert.True(Read(@"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": ""security"" } } }").UsesSecurity);
            Assert.True(Read(@"{ ""revealedBy"": { ""land"": ""security"" } }").UsesSecurity);
        }

        [Theory]
        [InlineData(@"{ ""securityDetection"": 5 }", "\"securityDetection\" is not an object")]
        [InlineData(@"{ ""securityDetection"": { ""police"": 5 } }", "securityDetection.police is not a setting")]
        [InlineData(@"{ ""securityDetection"": { ""infrastructure"": { ""X"": -1 } } }", "securityDetection.infrastructure.X: -1 is not a number")]
        [InlineData(@"{ ""securityDetectoin"": {} }", "the settings are revealedBy, navalDetection, airDetection, securityDetection, unitQuantity, stealthThreshold and criticalDetection")]
        public void AWrongSecuritySettingIsRefused(string json, string says)
        {
            Assert.Null(R.Parse(json, out string problem));
            Assert.Contains(says, problem);
        }

        [Theory]
        [InlineData((int)R.Kind.Security, 4)]
        [InlineData((int)R.Kind.Land, 1)]
        [InlineData((int)(R.Kind.Land | R.Kind.Security), 4)]
        [InlineData((int)(R.Kind.Naval | R.Kind.Air), 3)]
        public void SecurityCountsForWhatItFinds(int kind, int against) => Assert.Equal(against, R.Against((R.Kind)kind, 1, 2, 3, 4));

        [Theory]
        [InlineData("LandUnit_Era6_Common_SpecialForces", "Special Forces")]
        [InlineData("LandUnit_Era5_AustriaHungary_EvidenzbureauAgents", "Evidenzbureau Agents")]
        [InlineData("LandUnit_Era5_Common_Partisans_02", "Partisans")]
        [InlineData("AirUnit_Era6_USA_B2Bombers", "B2Bombers")]
        [InlineData("Spies", "Spies")]
        [InlineData("_", "_")]
        public void AUnitIsNamedInWords(string name, string words) => Assert.Equal(words, R.UnitWords(name));

        [Fact]
        public void ThePopupNamesTheUnitsWithALineOfTheirOwn()
        {
            Func<string, string> said = units => R.Explain(Read(@"{ ""revealedBy"": { ""units"": { " + units + " } } }"));
            Assert.Contains("nothing. It alone finds hidden Spies, Special Forces and Commandos.", said(@"""L_Spies"": ""security"", ""L_SpecialForces"": ""security"", ""A_Commandos"": ""security"", ""B_Commandos_01"": ""security"""));   // one name once
            Assert.Contains("Air</c> comes from aircraft. It finds hidden aircraft. Hidden", said(@"""L_Spies"": ""security"""));
            string both = said(@"""L_Spies"": [ ""land"", ""security"" ], ""L_Agents"": [ ""security"", ""land"" ], ""N_Submarine"": [ ""naval"", ""air"" ]");
            Assert.EndsWith("\nHidden Spies and Agents are found by the highest of Land and Security.\nHidden Submarine are found by the highest of Naval and Air.", both);
            Assert.DoesNotContain("alone", both);
            Func<int, string> many = n => said(string.Join(", ", Enumerable.Range(0, n).Select(i => "\"L_Kind" + (char)('A' + i) + "\": \"security\"")));
            Assert.Contains("hidden Kind A, Kind B, Kind C, Kind D, Kind E, Kind F, Kind G and Kind H.", many(8));
            Assert.Contains("hidden Kind A, Kind B, Kind C, Kind D, Kind E, Kind F, Kind G and 2 other kinds of units.", many(9));
        }

        [Fact]
        public void ThePopupNamesTheFourthValueAndWhereItComesFrom()
        {
            string said = R.Explain(Read(Police));
            Assert.Contains("\n<c=C9A0FF>Security</c> comes from certain units, certain districts and certain infrastructure. It alone finds hidden Spy.", said);
            Assert.DoesNotContain("setting", said);   // the player reads which units, not that a file names some
            Assert.Contains("Hidden land units are found by the highest of Land and Security.", R.Explain(Read(@"{ ""revealedBy"": { ""land"": [ ""land"", ""security"" ] } }")));
        }

        [Fact]
        public void TheTextsGetAPlaceForTheFourthValue()
        {
            foreach (bool label in new[] { false, true })
            {
                string plain = label ? R.DefaultLabelText : R.DefaultPinText;
                Assert.Equal(plain, R.FormatFor(plain, label, false));
                Assert.Equal(label ? R.SecurityLabelText : R.SecurityPinText, R.FormatFor(plain, label, true));
                Assert.Equal("{3}/{0}", R.FormatFor("{3}/{0}", label, true));
                Assert.Equal("{0} my own" + (label ? " " : "  ") + "<c=C9A0FF>{3}</c>", R.FormatFor("{0} my own", label, true));
                Assert.Equal("", R.FormatFor("", label, true));     // switched off stays off
                Assert.Equal("", R.FormatFor(null, label, true));
            }
            Assert.Equal("<c=D08F70>6</c>  <c=C9A0FF>3</c>\n<c=6EC6FF>1</c>  <c=F2C14E>2</c>", R.PinText(R.SecurityPinText, "6", 1000, 2000, false, 2001));
            Assert.Equal("<c=D08F70>Land 6</c> <c=6EC6FF>Naval 0</c> <c=F2C14E>Air 0</c> <c=C9A0FF>Security 0</c>", R.PinText(R.SecurityLabelText, "6", 0, 0, true, 0));
            Assert.Equal("6", R.PinText(R.SecurityPinText, "6", 0, 0, false, 0));
            Assert.StartsWith("<c=D08F70>6</c>  <c=C9A0FF>1</c>", R.PinText(R.SecurityPinText, "6", 0, 0, false, 1));
        }

        // ---- a factor for each value ----

        [Fact]
        public void EveryValueCanHaveItsOwnFactor_AndOneThatIsNotNamedKeepsTheGamesRule()
        {
            var cfg = Read(@"{ ""unitQuantity"": { ""diminishingFactor"": { ""comment"": 1, ""land"": 0.1, ""naval"": 0.8, ""air"": 0.25, ""security"": 1 } } }");
            Assert.Equal(100, cfg.QuantityFactor[R.LandValue]);
            Assert.Equal(800, cfg.QuantityFactor[R.NavalValue]);
            Assert.Equal(250, cfg.QuantityFactor[R.AirValue]);
            Assert.Equal(1000, cfg.QuantityFactor[R.SecurityValue]);
            Assert.Equal(-1, cfg.OneFactor);
            Assert.Equal("land 0.1, naval 0.8, air 0.25", R.FactorWords(cfg));
            Assert.Equal("land 0, naval 0, air 0, security 0.5", R.FactorWords(Read(@"{ ""revealedBy"": { ""units"": { ""Spy"": ""security"" } }, ""unitQuantity"": { ""diminishingFactor"": { ""security"": 0.5 } } }")));

            var naval = Read(@"{ ""unitQuantity"": { ""diminishingFactor"": { ""naval"": 0.8 } } }");
            Assert.Equal(new[] { 800, 0, 0, 0 }, naval.QuantityFactor);
            Assert.True(naval.CountsQuantity);
            Assert.True(naval.Changes);
            Assert.False(naval.CountsLandQuantity);
            Assert.EndsWith("\nMore units detect more. Each one counts for this much of the one before it: Land 0%, Naval 80%, Air 0%.", R.Explain(naval));
            Assert.Equal("land 0, naval 0.8, air 0", R.FactorWords(naval));   // no security in the log of a file without it

            var idle = Read(@"{ ""unitQuantity"": { ""diminishingFactor"": { ""security"": 0.5 } } }");   // a factor for a value the file does not use
            Assert.False(idle.CountsQuantity);

            Assert.False(Read(@"{ ""unitQuantity"": { ""diminishingFactor"": {} } }").CountsQuantity);
            Assert.Equal("0.5", R.FactorWords(Read(@"{ ""unitQuantity"": { ""diminishingFactor"": 0.5 } }")));
        }

        [Theory]
        [InlineData("naval")]
        [InlineData("air")]
        [InlineData("security")]
        public void ACityIsLookedAtWhenOneOfTheValuesAloneNamesInfrastructure(string value)
        {
            Assert.True(Read(@"{ """ + value + @"Detection"": { ""infrastructure"": { ""Some_Building"": 4 } } }").AnyInfrastructure);
            Assert.False(Read(@"{ """ + value + @"Detection"": { ""units"": { ""Some_Unit"": 4 } } }").AnyInfrastructure);
        }

        [Fact]
        public void SecuritysFactorIsSpokenOfOnlyWhileTheFileUsesSecurity()
        {
            const string three = @"""unitQuantity"": { ""diminishingFactor"": { ""land"": 0.5, ""naval"": 0.5, ""air"": 0.5 } }";
            Assert.Equal(500, Read("{ " + three + " }").OneFactor);
            var cfg = Read(@"{ ""revealedBy"": { ""units"": { ""LandUnit_Spy"": ""security"" } }, " + three + " }");
            Assert.Equal(-1, cfg.OneFactor);
            Assert.EndsWith("Land 50%, Naval 50%, Air 50%, Security 0%.", R.Explain(cfg));
        }

        // ---- critical rolls ----

        const string TheTable = @"{ ""criticalDetection"": { ""comment"": """", ""failureChance"": 0.1, ""failureMultiplier"": 0, ""successChance"": 0.1, ""successMultiplier"": 2 } }";

        [Fact]
        public void EveryNumberOfTheCriticalRollsIsRead()
        {
            var cfg = Read(@"{ ""criticalDetection"": { ""failureChance"": 0.15, ""failureMultiplier"": 0.25, ""successChance"": 0.05, ""successMultiplier"": 3.5 } }");
            Assert.Equal(new[] { 150, 250, 50, 3500 }, new[] { cfg.FailureChance, cfg.FailureMultiplier, cfg.SuccessChance, cfg.SuccessMultiplier });
            Assert.True(cfg.RollsDice);
            Assert.Equal("failure 0.15 (x0.25), success 0.05 (x3.5)", R.CriticalWords(cfg));
            cfg = Read(@"{ ""criticalDetection"": { ""failureChance"": 0.1 } }");   // nothing and double, when only a chance is set
            Assert.Equal(new[] { 100, 0, 0, 2000 }, new[] { cfg.FailureChance, cfg.FailureMultiplier, cfg.SuccessChance, cfg.SuccessMultiplier });
            Assert.True(cfg.RollsDice);
            Assert.True(Read(@"{ ""criticalDetection"": { ""successChance"": 0.1 } }").RollsDice);
            Assert.False(Read(@"{ ""criticalDetection"": { ""failureMultiplier"": 0.5, ""successMultiplier"": 9 } }").RollsDice);
        }

        [Theory]
        [InlineData(@"{ ""criticalDetection"": true }", "\"criticalDetection\" is not an object")]
        [InlineData(@"{ ""criticalDetection"": { ""failureChance"": 10 } }", "criticalDetection.failureChance: 10 is not a number from 0 to 1")]
        [InlineData(@"{ ""criticalDetection"": { ""successChance"": -0.1 } }", "criticalDetection.successChance: -0.1 is not a number from 0 to 1")]
        [InlineData(@"{ ""criticalDetection"": { ""failureMultiplier"": ""half"" } }", "criticalDetection.failureMultiplier: \"half\" is not a number from 0 to 100")]
        [InlineData(@"{ ""criticalDetection"": { ""successMultiplier"": 101 } }", "criticalDetection.successMultiplier: 101 is not a number from 0 to 100")]
        [InlineData(@"{ ""criticalDetection"": { ""chance"": 0.1 } }", "criticalDetection.chance is not a setting")]
        [InlineData(@"{ ""criticalDetection"": { ""failureChance"": 0.6, ""successChance"": 0.401 } }", "criticalDetection: failureChance and successChance together are more than 1")]
        public void AWrongCriticalSettingSwitchesTheFileOff(string json, string said)
        {
            Assert.Null(R.Parse(json, out string problem));
            Assert.StartsWith(said, problem);
        }

        [Fact]
        public void AFileThatOnlyRollsStillChangesTheGame()
        {
            const string vanilla = @"{ ""revealedBy"": { ""sea"": ""land"", ""air"": ""land"" }, ""criticalDetection"": { ""failureChance"": ";
            Assert.True(Read(vanilla + "0.1 } }").Changes);
            Assert.False(Read(vanilla + "0 } }").Changes);
            Assert.NotNull(Read(@"{ ""criticalDetection"": { ""failureChance"": 0.5, ""successChance"": 0.5 } }"));   // together exactly 1: never an ordinary turn
        }

        [Fact]
        public void TheRollsComeAsOftenAsTheFileSays_OverDetectorsTurnsAndMaps()
        {
            var cfg = Read(TheTable);
            const int n = 40000;
            // neighbouring ids in one turn, one detector turn after turn, one detector on neighbouring maps, and strikes: every way a game walks
            var walks = new Func<int, int>[]
            {
                i => new R.Dice(cfg, 7, 100, 0).Roll((ulong)i + 5000),
                i => new R.Dice(cfg, 7, i, 0).Roll(5000),
                i => new R.Dice(cfg, i, 100, 0).Roll(5000),
                i => new R.Dice(cfg, 7, 100, (ulong)i + 1).Roll(5000),
            };
            foreach (var walk in walks)
            {
                var rolled = Enumerable.Range(0, n).Select(walk).ToArray();
                Assert.Equal(new[] { 0, 1000, 2000 }, rolled.Distinct().OrderBy(x => x));
                Assert.InRange(rolled.Count(x => x == 0), 3800, 4200);      // 10%: 4000, three standard deviations are 180
                Assert.InRange(rolled.Count(x => x == 2000), 3800, 4200);
                int runs = Enumerable.Range(1, n - 1).Count(i => rolled[i] == 0 && rolled[i - 1] == 0);
                Assert.InRange(runs, 330, 470);                              // two failures in a row: 1%, so no memory
            }
        }

        [Fact]
        public void TheSameRollIsTheSameOnEveryMachine_AndTwoDetectorsRollApart()
        {
            var cfg = Read(TheTable);
            var one = Enumerable.Range(0, 1000).Select(turn => new R.Dice(cfg, -5, turn, 0).Roll(77)).ToArray();
            var other = Enumerable.Range(0, 1000).Select(turn => new R.Dice(cfg, -5, turn, 0).Roll(78)).ToArray();
            int both = Enumerable.Range(0, 1000).Count(i => one[i] == 0 && other[i] == 0);
            Assert.InRange(both, 1, 25);    // each fails about 100 times, together about 10
            // written down once: a change of these numbers is a change of the simulation between two builds of HAF
            Assert.Equal("111111120211121112111211111112011101111201111111211001112101", string.Concat(one.Take(60).Select(x => x / 1000)));
        }

        [Fact]
        public void TheChancesAtTheirEnds()
        {
            var never = new R.Dice(Read("{}"), 1, 2, 3);
            Assert.False(never.Any);
            Assert.False(default(R.Dice).Any);
            Assert.Equal(1000, default(R.Dice).Roll(9));
            var fails = new R.Dice(Read(@"{ ""criticalDetection"": { ""failureChance"": 1, ""failureMultiplier"": 0.5 } }"), 1, 2, 3);
            var doubles = new R.Dice(Read(@"{ ""criticalDetection"": { ""successChance"": 1 } }"), 1, 2, 3);
            for (ulong id = 0; id < 3000; id++)
            {
                Assert.Equal(1000, never.Roll(id));
                Assert.Equal(500, fails.Roll(id));
                Assert.Equal(2000, doubles.Roll(id));
            }
        }

        [Fact]
        public void TheRollIsOfWhatTheThresholdLeft()
        {
            Assert.Equal(10000, R.Past(10000, 5000, 2000));   // a destroyer of 10 against a threshold of 5, doubled: 10, not 15
            Assert.Equal(5000, R.Past(10000, 5000, 1000));
            Assert.Equal(0, R.Past(10000, 5000, 0));
            Assert.Equal(0, R.Past(3000, 5000, 2000));        // outdated: nothing to double
            Assert.Equal(0, R.Past(5000, 5000, 100000));
            Assert.Equal(1125, R.Past(2250, 0, 500));
            Assert.Equal(3, R.Past(7, 0, 500));               // cut, as the game's own product
            Assert.Equal(1002, R.Past(1337, 0, 750));
            // the highest a fixed value (10000) or a share (a hundred times an int) and a multiplier (100) can make still fits
            Assert.Equal(100L * 100 * int.MaxValue, R.Past(100L * int.MaxValue, 0, 100000));
        }

        [Theory]
        [InlineData(@"""failureChance"": 0.1, ""successChance"": 0.1", "a 10% chance to detect nothing and a 10% chance to detect double.")]
        [InlineData(@"""failureChance"": 0.125, ""failureMultiplier"": 0.5", "a 12.5% chance to detect 0.5 times as much.")]
        [InlineData(@"""successChance"": 0.05, ""successMultiplier"": 3", "a 5% chance to detect 3 times as much.")]
        [InlineData(@"""failureChance"": 0.08, ""successChance"": 0.11", "an 8% chance to detect nothing and an 11% chance to detect double.")]
        [InlineData(@"""failureChance"": 0.18, ""successChance"": 0.8", "an 18% chance to detect nothing and an 80% chance to detect double.")]
        [InlineData(@"""failureChance"": 0.018", "a 1.8% chance to detect nothing.")]
        public void ThePopupSaysHowOftenADetectorFails(string settings, string said)
        {
            Assert.Equal(R.Explain(Read("{}")) + "\nEvery turn and at every air strike, each unit, aircraft and district has " + said + " The numbers shown here do not include that.",
                         R.Explain(Read("{ \"criticalDetection\": { " + settings + " } }")));
        }

        [Fact]
        public void ThePopupSpeaksOfAirStrikesOnlyWhereTheyAreLookedAt()
        {
            const string rolls = @", ""criticalDetection"": { ""failureChance"": 0.1 } }", each = "\nEvery turn each unit, aircraft and district has a 10% chance to detect nothing.";
            Assert.Contains(each, R.Explain(Read(@"{ ""revealedBy"": { ""air"": ""land"" }" + rolls)));                       // no aircraft is found by air detection
            Assert.Contains(each, R.Explain(Read(@"{ ""airDetection"": { ""shareOfRegular"": { ""air"": 0 } }" + rolls)));   // nothing gives it
            Assert.DoesNotContain(each, R.Explain(Read(@"{ ""version"": 1" + rolls)));
        }
    }
}
