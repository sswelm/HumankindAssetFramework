using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using BepInEx;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // Paths.ConfigPath and the plugin's dialog state are process-wide. These file-only entry points use no
    // Unity native API; run them against a temporary config folder with other tests stopped, then restore both.
    [CollectionDefinition("Yield icon settings I/O", DisableParallelization = true)]
    public class YieldIconSettingsCollection { }

    [Collection("Yield icon settings I/O")]
    public class YieldIconStyleFileTests : IDisposable
    {
        readonly string dir = Path.Combine(Path.GetTempPath(), "haf-yield-style-" + Guid.NewGuid().ToString("N"));
        readonly string originalConfig = Paths.ConfigPath;
        readonly Dictionary<FieldInfo, object> originalState = new Dictionary<FieldInfo, object>();
        string SettingsPath => Path.Combine(dir, YieldIconRules.FileName);

        public YieldIconStyleFileTests()
        {
            foreach (string name in new[] { "Live", "Unsaved", "FileStatus", "IconRequest", "fileRead", "fileHadProblems", "fileVersion", "dirty", "readIconsAgain" })
            {
                var field = typeof(YieldIconStyle).GetField(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic);
                originalState.Add(field, field.GetValue(null));
            }
            Directory.CreateDirectory(dir);
            typeof(Paths).GetProperty(nameof(Paths.ConfigPath)).SetValue(null, dir);
        }

        public void Dispose()
        {
            typeof(Paths).GetProperty(nameof(Paths.ConfigPath)).SetValue(null, originalConfig);
            foreach (var state in originalState) state.Key.SetValue(null, state.Value);
            Directory.Delete(dir, true);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Reading_then_saving_problem_settings_keeps_the_authors_bytes_once(bool invalidUtf8)
        {
            byte[] original = invalidUtf8
                ? new byte[] { (byte)'{', (byte)'"', (byte)'x', (byte)'"', (byte)':', (byte)'"', 0xe9, (byte)'"', (byte)'}' }
                : Encoding.UTF8.GetBytes("{\"enabled\":true,\"enabeld\":false}");
            File.WriteAllBytes(SettingsPath, original);
            YieldIconStyle.Unsaved = true;
            int request = YieldIconStyle.IconRequest;
            YieldIconStyle.ReadFile();
            Assert.Equal(!invalidUtf8, YieldIconStyle.Live.Enabled);
            Assert.False(YieldIconStyle.Unsaved);
            Assert.Equal(request + 1, YieldIconStyle.IconRequest);
            Assert.Contains(invalidUtf8 ? "could not be read" : "enabeld", YieldIconStyle.FileStatus);

            YieldIconStyle.Live.Enabled = true;
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.False(YieldIconStyle.Unsaved);
            Assert.Equal(original, File.ReadAllBytes(SettingsPath + ".bak"));
            Assert.True(YieldIconFile.Load(SettingsPath).Settings.Enabled);
            Assert.Contains(".bak", YieldIconStyle.FileStatus);

            // The preservation flag is consumed only by a successful Save; the next edit keeps that backup.
            YieldIconStyle.Live.Enabled = false;
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.Equal(original, File.ReadAllBytes(SettingsPath + ".bak"));
            Assert.False(YieldIconFile.Load(SettingsPath).Settings.Enabled);
            Assert.Equal("saved " + YieldIconRules.FileName, YieldIconStyle.FileStatus);
        }

        [Fact]
        public void Reading_a_good_file_clears_an_earlier_problem_before_the_next_save()
        {
            File.WriteAllText(SettingsPath, "{\"enabeld\":true}");
            YieldIconStyle.ReadFile();
            File.WriteAllText(SettingsPath, "{\"enabled\":true}");
            YieldIconStyle.ReadFile();
            Assert.True(YieldIconStyle.Live.Enabled);
            Assert.Equal("read " + YieldIconRules.FileName, YieldIconStyle.FileStatus);
            YieldIconStyle.SaveFile();
            Assert.False(File.Exists(SettingsPath + ".bak"));
        }

        // Two dialogs save this file: the game's and the editor's Yield Icons window. The game's has no question to
        // ask in the middle of a game, so a file saved elsewhere since it read is written over AND kept.
        [Fact]
        public void A_file_saved_elsewhere_since_the_read_is_kept_as_bak_by_the_games_save()
        {
            File.WriteAllText(SettingsPath, "{\"enabled\":true}");
            YieldIconStyle.ReadFile();
            byte[] editors = Encoding.UTF8.GetBytes("{\"enabled\":true,\"clusters\":{\"enabled\":true,\"max\":3}}");
            File.WriteAllBytes(SettingsPath, editors);          // the editor's window saves while the game's dialog is open

            YieldIconStyle.Live.SheetScale = 2;
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.False(YieldIconStyle.Unsaved);
            Assert.Equal(editors, File.ReadAllBytes(SettingsPath + ".bak"));
            Assert.Contains("saved elsewhere", YieldIconStyle.FileStatus);
            Assert.Equal(2, YieldIconFile.Load(SettingsPath).Settings.SheetScale);

            // its own Save is not "elsewhere": the next one keeps that backup and says nothing of one
            YieldIconStyle.Live.SheetScale = 1;
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.Equal(editors, File.ReadAllBytes(SettingsPath + ".bak"));
            Assert.Equal("saved " + YieldIconRules.FileName, YieldIconStyle.FileStatus);
        }

        [Fact]
        public void A_first_save_where_no_file_was_keeps_nothing_and_one_that_appeared_since_is_kept()
        {
            YieldIconStyle.ReadFile();                           // no file yet
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.False(File.Exists(SettingsPath + ".bak"));
            Assert.Equal("saved " + YieldIconRules.FileName, YieldIconStyle.FileStatus);

            File.Delete(SettingsPath);
            YieldIconStyle.ReadFile();                           // none again
            byte[] appeared = Encoding.UTF8.GetBytes("{\"enabled\":true}");
            File.WriteAllBytes(SettingsPath, appeared);
            YieldIconStyle.Changed();
            YieldIconStyle.SaveFile();
            Assert.Equal(appeared, File.ReadAllBytes(SettingsPath + ".bak"));
        }

        [Fact]
        public void A_failed_save_retains_the_backup_requirement_for_the_retry()
        {
            byte[] original = Encoding.UTF8.GetBytes("{\"enabeld\":true}");
            File.WriteAllBytes(SettingsPath, original);
            YieldIconStyle.ReadFile();
            YieldIconStyle.Changed();
            using (var locked = new FileStream(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                YieldIconStyle.SaveFile();
            Assert.StartsWith("NOT saved:", YieldIconStyle.FileStatus);
            Assert.True(YieldIconStyle.Unsaved);
            Assert.Equal(original, File.ReadAllBytes(SettingsPath));
            Assert.False(File.Exists(SettingsPath + ".bak"));
            YieldIconStyle.SaveFile();
            Assert.False(YieldIconStyle.Unsaved);
            Assert.Equal(original, File.ReadAllBytes(SettingsPath + ".bak"));
        }
    }
}
