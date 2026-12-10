using System;
using System.IO;
using System.Text;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    public class YieldIconFileTests : IDisposable
    {
        readonly string dir = Path.Combine(Path.GetTempPath(), "haf-yield-settings-" + Guid.NewGuid().ToString("N"));
        string SettingsPath => Path.Combine(dir, YieldIconRules.FileName);

        public YieldIconFileTests() { Directory.CreateDirectory(dir); }
        public void Dispose() { Directory.Delete(dir, true); }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void A_failed_write_keeps_the_existing_settings(bool preserveOriginal)
        {
            const string original = "{\"enabled\":true,\"sheetScale\":2}";
            File.WriteAllText(SettingsPath, original);
            Assert.Throws<IOException>(() => YieldIconFile.Save(SettingsPath, "{\"enabled\":false}", preserveOriginal, (path, text) =>
            {
                File.WriteAllText(path, "{\"enabled\":"); // a write that starts, then runs out of space or loses its device
                throw new IOException("injected interrupted write");
            }));
            Assert.Equal(original, File.ReadAllText(SettingsPath));
            Assert.Single(Directory.GetFiles(dir)); // no incomplete file remains or replaces a previous backup
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void Invalid_UTF8_is_reported_instead_of_silently_changing_an_authored_folder(bool bom)
        {
            var prefix = Encoding.ASCII.GetBytes("{\"iconFolder\":\"caf");
            using (var file = File.Create(SettingsPath))
            {
                if (bom) { file.WriteByte(0xef); file.WriteByte(0xbb); file.WriteByte(0xbf); }
                file.Write(prefix, 0, prefix.Length);
                file.WriteByte(0xe9); // an ANSI e-acute, not a valid UTF-8 sequence
                var suffix = Encoding.ASCII.GetBytes("\"}"); file.Write(suffix, 0, suffix.Length);
            }
            Assert.Throws<DecoderFallbackException>(() => YieldIconFile.Read(SettingsPath));
        }

        [Fact]
        public void A_failed_first_save_does_not_leave_an_incomplete_settings_file()
        {
            Assert.Throws<IOException>(() => YieldIconFile.Save(SettingsPath, "{}", false, (path, text) =>
            {
                File.WriteAllText(path, "{");
                throw new IOException("injected interrupted write");
            }));
            Assert.Empty(Directory.GetFiles(dir));
        }

        [Fact]
        public void An_interrupted_write_does_not_overwrite_an_earlier_backup()
        {
            File.WriteAllText(SettingsPath, "current");
            File.WriteAllText(SettingsPath + ".bak", "earlier");
            Assert.Throws<IOException>(() => YieldIconFile.Save(SettingsPath, "{}", true, (path, text) =>
            {
                File.WriteAllText(path, "{");
                throw new IOException("injected interrupted write");
            }));
            Assert.Equal("current", File.ReadAllText(SettingsPath));
            Assert.Equal("earlier", File.ReadAllText(SettingsPath + ".bak"));
            Assert.Equal(2, Directory.GetFiles(dir).Length);
        }

        [Fact]
        public void Failure_to_replace_a_locked_destination_preserves_settings_and_cleans_staging()
        {
            File.WriteAllText(SettingsPath, "current");
            using (var locked = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Assert.Throws<IOException>(() => YieldIconFile.Save(SettingsPath, "{}", false));
            Assert.Equal("current", File.ReadAllText(SettingsPath));
            Assert.Single(Directory.GetFiles(dir));
        }

        [Fact]
        public void Save_replaces_valid_settings_and_creates_a_new_file()
        {
            Assert.False(YieldIconFile.Save(SettingsPath, "{\"enabled\":true}", false));
            Assert.False(YieldIconFile.Save(SettingsPath, "{\"enabled\":false}", false));
            Assert.Equal("{\"enabled\":false}", YieldIconFile.Read(SettingsPath));
            Assert.Single(Directory.GetFiles(dir));
        }

        [Fact]
        public void Saving_after_a_problem_keeps_the_original_bytes_even_with_an_existing_backup()
        {
            var bytes = new byte[] { 0xff, 0xfe, 0x7b, 0, 0xe9, 0 }; // keep even an unreadable or malformed file verbatim
            File.WriteAllBytes(SettingsPath, bytes);
            File.WriteAllText(SettingsPath + ".bak", "an older backup");
            Assert.True(YieldIconFile.Save(SettingsPath, "{}", true));
            Assert.Equal(bytes, File.ReadAllBytes(SettingsPath + ".bak"));
            Assert.Equal("{}", YieldIconFile.Read(SettingsPath));
            Assert.Equal(2, Directory.GetFiles(dir).Length);
        }

        [Fact]
        public void UTF8_and_BOM_encoded_files_keep_their_text()
        {
            const string text = "{\"iconFolder\":\"caf\u00e9\"}";
            foreach (var encoding in new Encoding[] { new UTF8Encoding(false), new UTF8Encoding(true), Encoding.Unicode, Encoding.BigEndianUnicode, new UTF32Encoding(false, true), new UTF32Encoding(true, true) })
            {
                File.WriteAllText(SettingsPath, text, encoding);
                Assert.Equal(text, YieldIconFile.Read(SettingsPath));
            }
        }

        [Fact]
        public void Malformed_UTF16_and_UTF32_are_reported_with_either_byte_order()
        {
            foreach (var bytes in new[]
            {
                new byte[] { 0xff, 0xfe, 0x00, 0xd8 }, // unpaired UTF-16 surrogate
                new byte[] { 0xfe, 0xff, 0xd8, 0x00 },
                new byte[] { 0xff, 0xfe, 0x00, 0x00, 0x00, 0x00, 0x11, 0x00 }, // UTF-32 beyond U+10FFFF
                new byte[] { 0x00, 0x00, 0xfe, 0xff, 0x00, 0x11, 0x00, 0x00 },
            })
            {
                File.WriteAllBytes(SettingsPath, bytes);
                Assert.Throws<DecoderFallbackException>(() => YieldIconFile.Read(SettingsPath));
            }
        }
        // Load is ReadFile's file half (YieldIconStyle.ReadFile assigns its fields and logs). A file that is not UTF-8 must
        // come back unread, with the defaults and KeepOriginal - read leniently, its U+FFFD text would be parsed, then saved
        // over the author's (review 7, 2026-12-10: that plant at the call site passed the whole suite)
        [Fact]
        public void Load_leaves_a_file_that_is_not_UTF8_unread_and_keeps_it_for_the_first_save()
        {
            var bytes = new System.Collections.Generic.List<byte>(Encoding.ASCII.GetBytes("{\"enabled\":true,\"iconFolder\":\"caf"));
            bytes.Add(0xe9); bytes.AddRange(Encoding.ASCII.GetBytes("\"}"));
            File.WriteAllBytes(SettingsPath, bytes.ToArray());
            var loaded = YieldIconFile.Load(SettingsPath);
            Assert.True(loaded.Exists);
            Assert.IsType<DecoderFallbackException>(loaded.Error);
            Assert.True(loaded.KeepOriginal);
            Assert.False(loaded.Settings.Enabled);   // the game's own look, not the half-understood file
            Assert.StartsWith(YieldIconRules.FileName + " could not be read: ", loaded.Status);
        }

        // the path itself is asked inside the read (YieldIconStyle passes () => FilePath): a config folder that cannot make
        // a path is an unread file, the game's own look and the file kept - not an exception out of ReadFile (review)
        [Fact]
        public void Load_takes_a_path_that_cannot_be_made_for_an_unread_file()
        {
            var loaded = YieldIconFile.Load(() => throw new ArgumentException("Illegal characters in path."));
            Assert.IsType<ArgumentException>(loaded.Error); Assert.True(loaded.KeepOriginal); Assert.False(loaded.Exists);
            Assert.Equal(YieldIconRules.FileName + " could not be read: Illegal characters in path.", loaded.Status);
        }

        [Fact]
        public void Load_reads_a_good_file_a_file_with_a_problem_and_no_file()
        {
            var none = YieldIconFile.Load(SettingsPath);
            Assert.False(none.Exists); Assert.Null(none.Error); Assert.False(none.KeepOriginal); Assert.False(none.Settings.Enabled);
            Assert.Equal("no " + YieldIconRules.FileName + " yet: the game's own look", none.Status);

            File.WriteAllText(SettingsPath, "{\"enabled\":true}", new UTF8Encoding(false));
            var good = YieldIconFile.Load(SettingsPath);
            Assert.True(good.Exists); Assert.Null(good.Error); Assert.False(good.KeepOriginal); Assert.True(good.Settings.Enabled);
            Assert.Empty(good.Problems); Assert.Equal("read " + YieldIconRules.FileName, good.Status);

            File.WriteAllText(SettingsPath, "{\"enabled\":true,\"enabeld\":false}", new UTF8Encoding(false));
            var typo = YieldIconFile.Load(SettingsPath);
            Assert.Null(typo.Error); Assert.True(typo.Settings.Enabled);
            Assert.NotEmpty(typo.Problems); Assert.True(typo.KeepOriginal);   // the first Save keeps the author's text as .bak
            Assert.StartsWith(YieldIconRules.FileName + ": ", typo.Status);
        }
    }
}
