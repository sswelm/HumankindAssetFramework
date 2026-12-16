using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;
using R = NationFlagRules;
using S = NationFlagStore;

namespace HumankindAssetFramework.Tests
{
    // The Nation Flags window's rules and files (editor/NationFlagRules.cs, NationFlagStore.cs; 2026-12-16): which names
    // are nations, where a nation's picture is kept, how large it may be, and the folder that is the whole store.
    public class NationFlagRulesTests
    {
        [Fact]
        public void TheBuiltInNationsAreTheGames_EachOnce_ByEraThenName()
        {
            Assert.Equal(87, R.BuiltIn.Length);
            Assert.Equal(R.BuiltIn.Length, R.BuiltIn.Distinct().Count());
            Assert.All(R.BuiltIn, id => Assert.True(R.IsNationId(id), id));
            Assert.Equal(R.BuiltIn, R.Nations(null));                       // the table is already in the list's order
            Assert.Contains("Civilization_Era4_Holland", R.BuiltIn); Assert.Contains("Civilization_Era5_RussianEmpire", R.BuiltIn);
            Assert.Equal("Civilization_Era0_DefaultTribe", R.BuiltIn[0]);
            Assert.Equal(new[] { 1, 14, 14, 15, 15, 14, 14 }, Enumerable.Range(0, 7).Select(era => R.BuiltIn.Count(id => R.EraOf(id) == era)));
            // every era the table holds has a name
            Assert.All(R.BuiltIn, id => Assert.InRange(R.EraOf(id), 0, R.EraNames.Length - 1));
            // The table as it was read from the game's CivilizationDefinition assets on 2026-12-16 (the review of PR #380
            // held all 87 against those assets, each with a title in the game). A slip of the hand in it - one id misspelt,
            // one swapped for another - changes this digest; a deliberate change is made against the game's data again.
            using (var sha = System.Security.Cryptography.SHA256.Create())
                Assert.Equal("63d3d1762b739dda9e1008bfbc76f3f7a38121e977a42cbe357d478737c61cbe",
                    BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(string.Join("\n", R.BuiltIn)))).Replace("-", "").ToLowerInvariant());
        }

        [Theory]
        [InlineData("Civilization_Era4_Holland", true)]
        [InlineData("Civilization_Era0_DefaultTribe", true)]
        [InlineData("Civilization_Era6_USA", true)]
        [InlineData("Civilization_Era2_DLC1_Foo9", true)]
        [InlineData("Civilization_Era4_", false)]                  // no name
        [InlineData("Civilization_Era4", false)]
        [InlineData("Civilization_EraX_Foo", false)]
        [InlineData("Civilization_Era10_Foo", false)]              // one digit of era, then the underscore
        [InlineData("Civilization_Era4_Hol.land", false)]          // the id becomes a file name: no dot,
        [InlineData("Civilization_Era4_Hol land", false)]          // no space,
        [InlineData("Civilization_Era4_..\\Holland", false)]       // no way out of the folder
        [InlineData("Civilization_Era4_Hol/land", false)]
        [InlineData("Civilization_Era4_Höland", false)]
        [InlineData("Civilization_Era4_Hol:land", false)]          // nor a colon (a stream of the file), nor a hyphen
        [InlineData("Civilization_Era4_Hol-land", false)]
        [InlineData("Civilization_Era4__", false)]                 // a name starts with a letter or a digit
        [InlineData("Civilization_Era4__Holland", false)]
        [InlineData("Civilization_Era4_9Lives", true)]
        [InlineData("civilization_era4_holland", false)]           // the game's spelling, to the letter
        [InlineData("Era4_Common_SailFrigate_01", false)]
        [InlineData("", false)]
        [InlineData(null, false)]
        public void ANationIdIsTheGamesSpelling_AndSafeAsAFileName(string id, bool yes)
        {
            Assert.Equal(yes, R.IsNationId(id));
            Assert.Equal(yes ? id[16] - '0' : -1, R.EraOf(id));
            if (yes) { Assert.Equal(id + ".png", R.FileOf(id)); Assert.Equal(id, R.IdOfFile(R.FileOf(id))); }
            else Assert.Throws<ArgumentException>(() => R.FileOf(id));
        }

        [Theory]
        [InlineData("Civilization_Era4_Holland", "Holland")]
        [InlineData("Civilization_Era4_TokugawaShogunate", "Tokugawa Shogunate")]
        [InlineData("Civilization_Era5_FrenchRepublic", "French Republic")]
        [InlineData("Civilization_Era1_ZhouChina", "Zhou China")]
        [InlineData("Civilization_Era6_USA", "USA")]
        [InlineData("Civilization_Era6_USSR", "USSR")]
        [InlineData("Civilization_Era6_USAir", "US Air")]            // a capital a small letter follows starts a word
        [InlineData("Civilization_Era2_DLC1_Foo", "DLC1 Foo")]
        [InlineData("Civilization_Era3_Area51Base", "Area51 Base")]
        [InlineData("Civilization_Era3_Odd__Name_", "Odd Name")]
        [InlineData("NotANation", "NotANation")]
        [InlineData(null, "")]
        public void ANationsPlainNameIsItsIdInWords(string id, string name) => Assert.Equal(name, R.PlainName(id));

        [Theory]
        [InlineData(0, "Era 0 - Neolithic")]
        [InlineData(4, "Era 4 - Early Modern")]
        [InlineData(6, "Era 6 - Contemporary")]
        [InlineData(8, "Era 8")]
        public void AnEraHasTheGamesName_OrItsNumber(int era, string title) => Assert.Equal(title, R.EraTitle(era));

        [Theory]
        [InlineData("Civilization_Era4_Holland.png", "Civilization_Era4_Holland")]
        [InlineData("Civilization_Era4_Holland.PNG", "Civilization_Era4_Holland")]
        [InlineData("civilization_era4_holland.PNG", "Civilization_Era4_holland")]
        [InlineData("Civilization_Era4_Holland.png.meta", null)]
        [InlineData("Civilization_Era4_Holland.jpg", null)]          // the store holds PNGs
        [InlineData("Civilization_Era4_Holland", null)]
        [InlineData("Flag_of_the_Netherlands.png", null)]
        [InlineData(".png", null)]
        [InlineData(null, null)]
        public void AFileInTheFolderIsANationsFlagByItsName(string file, string id) => Assert.Equal(id, R.IdOfFile(file));

        [Fact]
        public void AProjectsOwnNationsJoinTheList_OnceAndInTheirEra()
        {
            var all = R.Nations(new[] { "Civilization_Era4_HOLLAND", "Civilization_Era4_Atlantis", "Civilization_Era4_ATLANTIS", "Civilization_Era9_Future", "not a nation", null, "Civilization_Era4_Bad.Name" });
            Assert.Equal(R.BuiltIn.Length + 2, all.Count);
            Assert.Equal(all.Count, all.Distinct().Count());
            int atlantis = all.IndexOf("Civilization_Era4_Atlantis");
            Assert.Equal(4, R.EraOf(all[atlantis - 1]) <= 4 ? 4 : -1); Assert.Equal("Civilization_Era4_CaribbeanPirates", all[atlantis + 1]);   // by id inside the era
            Assert.Equal("Civilization_Era9_Future", all[all.Count - 1]);
            Assert.DoesNotContain("not a nation", all); Assert.DoesNotContain("Civilization_Era4_Bad.Name", all);
            for (int i = 1; i < all.Count; i++) Assert.True(R.EraOf(all[i - 1]) <= R.EraOf(all[i]));
        }

        [Theory]
        [InlineData(960, 640, 960, 640)]
        [InlineData(1024, 1024, 1024, 1024)]         // at the limit: as it is
        [InlineData(1024, 1, 1024, 1)]
        [InlineData(1920, 1280, 1024, 683)]          // 682.67 rounds up
        [InlineData(1025, 1025, 1024, 1024)]
        [InlineData(1280, 1920, 683, 1024)]
        [InlineData(4000, 3, 1024, 1)]               // no side falls to nothing
        [InlineData(1, 5000, 1, 1024)]
        [InlineData(5000, 1, 1024, 1)]               // either way
        [InlineData(8192, 4096, 1024, 512)]
        public void APictureIsStoredAtItsSize_OrScaledToTheLimit(int width, int height, int storedWidth, int storedHeight)
        {
            R.Fit(width, height, out int w, out int h);
            Assert.Equal(storedWidth, w); Assert.Equal(storedHeight, h);
            Assert.True(Math.Max(w, h) <= R.MaxSide);
        }

        [Fact]
        public void APictureWithNoPixelsIsRefused()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => R.Fit(0, 5, out _, out _));
            Assert.Throws<ArgumentOutOfRangeException>(() => R.Fit(5, -1, out _, out _));
        }

        [Theory]
        [InlineData("", true)]
        [InlineData("   ", true)]
        [InlineData("dutch", true)]                  // the title in the game
        [InlineData("DUTCH", true)]
        [InlineData("holland", true)]                // the id's own name
        [InlineData("era4 holl", true)]              // every word, anywhere
        [InlineData("civilization_era4", true)]
        [InlineData("dutch era5", false)]
        [InlineData("belgium", false)]
        public void TheSearchBoxFindsANationByItsTitleItsNameOrItsId(string typed, bool found)
            => Assert.Equal(found, R.Matches(typed, "Civilization_Era4_Holland", "Dutch"));

        [Fact]
        public void TheSearchReadsThePlainName_AndLivesWithoutATitle()
        {
            Assert.True(R.Matches("tokugawa shogun", "Civilization_Era4_TokugawaShogunate", null));
            Assert.True(R.Matches("shogunate", "Civilization_Era4_TokugawaShogunate", "Edo Japanese"));
            Assert.True(R.Matches("japanese", "Civilization_Era4_TokugawaShogunate", "Edo Japanese"));
            Assert.False(R.Matches("japanese", "Civilization_Era4_TokugawaShogunate", null));
        }

        [Fact]
        public void AFilesIdIsTheListedNationsWhateverItsLetterCase_OrItsOwn()
        {
            var known = R.Nations(null);
            Assert.Equal("Civilization_Era4_Holland", R.Canonical("Civilization_Era4_Holland", known));
            Assert.Equal("Civilization_Era4_Holland", R.Canonical("Civilization_Era4_HOLLAND", known));    // one file on Windows
            Assert.Equal("Civilization_Era4_Hollland", R.Canonical("Civilization_Era4_Hollland", known));  // a misspelt file: a nation no list knows
            Assert.Null(R.Canonical(null, known)); Assert.Equal("x", R.Canonical("x", null));
        }

        [Fact]
        public void TheFilterShowsAllTheFlaggedOrTheRest()
        {
            Assert.True(R.Shown(R.ShowAll, true)); Assert.True(R.Shown(R.ShowAll, false));
            Assert.True(R.Shown(R.ShowWithFlag, true)); Assert.False(R.Shown(R.ShowWithFlag, false));
            Assert.False(R.Shown(R.ShowWithoutFlag, true)); Assert.True(R.Shown(R.ShowWithoutFlag, false));
            Assert.True(R.Shown(99, true)); Assert.True(R.Shown(99, false));   // a value the popup cannot give shows all
        }

        // ---- the folder that is the store ----

        const string Dutch = "Civilization_Era4_Holland", Russia = "Civilization_Era5_RussianEmpire";

        static void InFolders(Action<string, string> run)
        {
            string root = Path.Combine(Path.GetTempPath(), "nation-flag-test-" + Guid.NewGuid().ToString("N"));
            try { run(Path.Combine(root, "pack", "flags"), Path.Combine(root, "game", "flags")); }
            finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        }

        [Fact]
        public void AFolderThatIsNotThereHoldsNoFlag_AndReadingMakesNone()
            => InFolders((pack, game) =>
            {
                Assert.Empty(S.Read(pack)); Assert.Empty(S.Read(null)); Assert.Empty(S.Read(""));
                Assert.False(Directory.Exists(pack));
                Assert.False(S.Remove(pack, Dutch)); Assert.False(S.Remove(null, Dutch));
                Assert.False(Directory.Exists(pack));                       // neither does asking to remove
            });

        [Fact]
        public void PutWritesTheFlag_ReplacesItWhole_AndLeavesNothingBeside()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1, 2, 3 });
                Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(pack, Dutch + ".png")));
                S.Put(pack, Dutch, new byte[] { 9, 8, 7, 6 });
                Assert.Equal(new byte[] { 9, 8, 7, 6 }, File.ReadAllBytes(Path.Combine(pack, Dutch + ".png")));
                Assert.Equal(new[] { Dutch + ".png" }, Directory.GetFiles(pack).Select(Path.GetFileName));   // no .tmp, no backup
                var flags = S.Read(pack);
                var entry = Assert.Single(flags).Value;
                Assert.Equal(Dutch, entry.Id); Assert.Equal(4, entry.Bytes); Assert.Equal(Path.Combine(pack, Dutch + ".png"), entry.Path);
                Assert.Throws<ArgumentException>(() => S.Put(pack, Dutch, new byte[0]));
                Assert.Throws<ArgumentException>(() => S.Put(pack, "..\\escape", new byte[] { 1 }));
                Assert.Equal(new byte[] { 9, 8, 7, 6 }, File.ReadAllBytes(Path.Combine(pack, Dutch + ".png")));   // a refused write changed nothing
            });

        [Fact]
        public void WhatLiesInTheFolderAndIsNoFlagIsNamed_UnitysMetaFilesAside()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1 });
                File.WriteAllBytes(Path.Combine(pack, Dutch + ".png.meta"), new byte[] { 0 });
                File.WriteAllBytes(Path.Combine(pack, "Flag_of_Russia.png"), new byte[] { 2 });
                File.WriteAllBytes(Path.Combine(pack, Russia + ".jpg"), new byte[] { 3 });
                File.WriteAllBytes(Path.Combine(pack, "notes.txt"), new byte[] { 4 });
                var strangers = new List<string>();
                var flags = S.Read(pack, strangers);
                Assert.Equal(new[] { Dutch }, flags.Keys);
                Assert.Equal(new[] { Russia + ".jpg", "Flag_of_Russia.png", "notes.txt" }, strangers);
                // a flag of no bytes is no picture: named, and never a flag (a copy to the game could not write it)
                File.WriteAllBytes(Path.Combine(pack, Russia + ".png"), new byte[0]);
                strangers.Clear(); flags = S.Read(pack, strangers);
                Assert.Equal(new[] { Dutch }, flags.Keys); Assert.Contains(Russia + ".png", strangers);
                Assert.Equal(1, S.Mirror(pack, game));                                    // the copy goes through with it lying there
                Assert.Equal(new[] { Dutch + ".png" }, Directory.GetFiles(game).Select(Path.GetFileName));
            });

        // Windows holds one file for HOLLAND.png and Holland.png: one nation's flag here too, or a copy to the game
        // would write the one spelling and then remove the other - the same file.
        [Fact]
        public void AFlagIsItsNationsWhateverTheLetterCaseOfItsFileName()
            => InFolders((pack, game) =>
            {
                Directory.CreateDirectory(pack);
                File.WriteAllBytes(Path.Combine(pack, "Civilization_Era4_HOLLAND.png"), new byte[] { 1, 2 });
                var flags = S.Read(pack);
                Assert.True(flags.ContainsKey(Dutch)); Assert.Single(flags);
                S.Put(game, Dutch, new byte[] { 1, 2 });
                var write = new List<string>(); var remove = new List<string>();
                S.Compare(pack, game, write, remove);
                Assert.Empty(write); Assert.Empty(remove);                               // in step, the spelling aside
                File.WriteAllBytes(Path.Combine(game, Dutch + ".png"), new byte[] { 3, 4, 5 });
                var written = new List<string>(); var removed = new List<string>();
                Assert.Equal(1, S.Mirror(pack, game, written, removed));
                Assert.Single(written); Assert.Empty(removed);
                Assert.Equal(new byte[] { 1, 2 }, File.ReadAllBytes(Path.Combine(game, Dutch + ".png")));   // written, and still there
                Assert.Single(Directory.GetFiles(game));
            });

        [Fact]
        public void ChangesUseTheExistingSpellingInBothFolders()
            => InFolders((pack, game) =>
            {
                Directory.CreateDirectory(pack);
                Directory.CreateDirectory(game);
                string source = Path.Combine(pack, "civilization_era4_holland.PNG");
                string deployed = Path.Combine(game, "Civilization_Era4_HOLLAND.PNG");
                File.WriteAllBytes(source, new byte[] { 1 });
                File.WriteAllBytes(deployed, new byte[] { 2 });
                File.WriteAllText(source + ".meta", "source GUID");

                Assert.Equal(1, S.Mirror(pack, game));
                Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(deployed));
                Assert.Equal(deployed, Assert.Single(Directory.GetFiles(game)));

                S.Put(pack, Dutch, new byte[] { 3 });
                Assert.Equal(new byte[] { 3 }, File.ReadAllBytes(source));
                Assert.Equal("source GUID", File.ReadAllText(source + ".meta"));
                Assert.True(S.Remove(pack, Dutch));
                Assert.Empty(Directory.GetFiles(pack));
                Assert.Equal(1, S.Mirror(pack, game));
                Assert.Empty(Directory.GetFiles(game));
            });

        [Fact]
        public void AnUnavailableOrEmptySourceDoesNotDeleteADeployedFlag()
            => InFolders((pack, game) =>
            {
                S.Put(game, Dutch, new byte[] { 1 });
                string deployed = Path.Combine(game, Dutch + ".png");
                Assert.Throws<ArgumentException>(() => S.Mirror(null, game));
                Assert.ThrowsAny<IOException>(() => S.Mirror(pack, game));
                Directory.CreateDirectory(Path.GetDirectoryName(pack));
                File.WriteAllText(pack, "a file where the flags folder should be");
                Assert.ThrowsAny<IOException>(() => S.Mirror(pack, game));
                Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(deployed));

                File.Delete(pack);
                Directory.CreateDirectory(pack);
                File.WriteAllBytes(Path.Combine(pack, Dutch + ".png"), new byte[0]);
                Assert.ThrowsAny<IOException>(() => S.Mirror(pack, game));
                Assert.Equal(new byte[] { 1 }, File.ReadAllBytes(deployed));
            });

        [Fact]
        public void AWriteThatFailsLeavesTheFlagThatWasThere_AndNothingBeside()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1, 2, 3 });
                string target = Path.Combine(pack, Dutch + ".png");
                using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))   // another program holds it
                    Assert.ThrowsAny<IOException>(() => S.Put(pack, Dutch, new byte[] { 9 }));
                Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(target));
                Assert.Equal(new[] { Dutch + ".png" }, Directory.GetFiles(pack).Select(Path.GetFileName));   // the pending file is gone
            });

        [Fact]
        public void RemoveTakesTheFlagAndItsMeta_AndNothingElse()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1 }); S.Put(pack, Russia, new byte[] { 2 });
                File.WriteAllBytes(Path.Combine(pack, Dutch + ".png.meta"), new byte[] { 0 });
                File.WriteAllBytes(Path.Combine(pack, Russia + ".png.meta"), new byte[] { 0 });
                Assert.True(S.Remove(pack, Dutch));
                Assert.Equal(new[] { Russia + ".png", Russia + ".png.meta" }, Directory.GetFiles(pack).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal));
                Assert.False(S.Remove(pack, Dutch));
            });

        [Fact]
        public void TheGamesCopyIsBroughtInStep_WrittenWhereItDiffers_ClearedOfFlagsThePackDropped_ItsStrangersLeft()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1, 1 }); S.Put(pack, Russia, new byte[] { 2, 2 });
                S.Put(game, Russia, new byte[] { 2, 9 });                                   // the same length, another picture
                S.Put(game, "Civilization_Era6_USA", new byte[] { 3 });                     // the pack no longer has it
                File.WriteAllBytes(Path.Combine(game, "readme.txt"), new byte[] { 7 });     // not this window's
                var write = new List<string>(); var remove = new List<string>();
                S.Compare(pack, game, write, remove);
                Assert.Equal(new[] { Dutch, Russia }, write); Assert.Equal(new[] { "Civilization_Era6_USA" }, remove);
                Assert.Equal(3, S.Mirror(pack, game));
                Assert.Equal(new byte[] { 1, 1 }, File.ReadAllBytes(Path.Combine(game, Dutch + ".png")));
                Assert.Equal(new byte[] { 2, 2 }, File.ReadAllBytes(Path.Combine(game, Russia + ".png")));
                Assert.False(File.Exists(Path.Combine(game, "Civilization_Era6_USA.png")));
                Assert.True(File.Exists(Path.Combine(game, "readme.txt")));
                Assert.Equal(0, S.Mirror(pack, game));                                      // in step: nothing to do
                write.Clear(); remove.Clear(); S.Compare(pack, game, write, remove);
                Assert.Empty(write); Assert.Empty(remove);
                // the pack is never written by a copy to the game
                Assert.Equal(new[] { Dutch + ".png", Russia + ".png" }, Directory.GetFiles(pack).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal));
            });

        [Fact]
        public void TwoFilesAreTheSameByTheirBytes()
            => InFolders((pack, game) =>
            {
                S.Put(pack, Dutch, new byte[] { 1, 2 }); S.Put(game, Dutch, new byte[] { 1, 2 }); S.Put(game, Russia, new byte[] { 1, 3 });
                string a = Path.Combine(pack, Dutch + ".png");
                Assert.True(S.Same(a, Path.Combine(game, Dutch + ".png")));
                Assert.False(S.Same(a, Path.Combine(game, Russia + ".png")));
                Assert.False(S.Same(a, Path.Combine(game, "missing.png"))); Assert.False(S.Same(Path.Combine(pack, "missing.png"), a));
                // a longer copy that starts with the same bytes is another file
                S.Put(game, Dutch, new byte[] { 1, 2, 0 });
                Assert.False(S.Same(a, Path.Combine(game, Dutch + ".png")));
                // An external writer can preserve both attributes. Compare the bytes even in that case.
                string b = Path.Combine(game, Dutch + ".png");
                var instant = new DateTime(2026, 12, 16, 0, 0, 0, DateTimeKind.Utc);
                S.Put(game, Dutch, new byte[] { 1, 2 });
                File.SetLastWriteTimeUtc(a, instant); File.SetLastWriteTimeUtc(b, instant);
                Assert.True(S.Same(a, b));
                File.WriteAllBytes(b, new byte[] { 1, 7 });
                File.SetLastWriteTimeUtc(b, instant);
                Assert.False(S.Same(a, b));
                Assert.True(S.Remove(game, Dutch));
                File.WriteAllBytes(b, new byte[] { 1, 2 }); File.SetLastWriteTimeUtc(b, instant);   // back by another hand, after a Remove
                Assert.True(S.Same(a, b));
            });
    }
}
