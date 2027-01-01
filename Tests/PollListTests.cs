using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Xunit;

namespace HumankindAssetFramework.Tests
{
    // The per-frame polls are two hand-lists in Plugin.cs: the cached delegates (pRearm, pCameraPersist, ...) and the
    // Poll(...) lines in Update that run them. A delegate without its line is a feature that silently does nothing:
    // no compiler warning, no log line, and every unit test of the feature itself still passes. This is the same
    // fault HookListTests pins for the Harmony hooks.
    public class PollListTests
    {
        static readonly Regex PollLine = new Regex(@"^[^/]*\bPoll\(\s*FrameCost\.(\w+)\s*,\s*""(\w+)""\s*,\s*(\w+)\s*\)\s*;", RegexOptions.Multiline);

        static string[] Delegates() =>
            typeof(Plugin).GetFields(BindingFlags.Static | BindingFlags.NonPublic)
                .Where(f => f.FieldType == typeof(Action) && f.IsInitOnly && Regex.IsMatch(f.Name, "^p[A-Z]"))
                .Select(f => f.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();

        // Update's body only: a Poll line in a method nobody calls would prove nothing.
        static Match[] PollLines()
        {
            string src = File.ReadAllText(RepoFile("Plugin.cs")).Replace("\r\n", "\n");
            int from = src.IndexOf("\n        private void Update()\n", StringComparison.Ordinal);
            Assert.True(from > 0, "Plugin.Update was not found in Plugin.cs");
            int to = src.IndexOf("\n        }\n", from, StringComparison.Ordinal);
            Assert.True(to > from, "the end of Plugin.Update was not found in Plugin.cs");
            return PollLine.Matches(src.Substring(from, to - from)).Cast<Match>().ToArray();
        }

        [Fact]
        public void EveryCachedPollDelegateIsRunByUpdateOnce()
        {
            var delegates = Delegates();
            Assert.True(delegates.Length >= 25, "only " + delegates.Length + " poll delegates found; 25 on 2027-01-01");
            var run = PollLines().Select(m => m.Groups[3].Value).ToArray();
            var never = delegates.Except(run).ToArray();
            Assert.True(never.Length == 0, "poll(s) Update never runs, so their feature does nothing: " + string.Join(", ", never));
            var twice = run.GroupBy(n => n).Where(g => g.Count() > 1).Select(g => g.Key).ToArray();
            Assert.True(twice.Length == 0, "poll(s) Update runs twice: " + string.Join(", ", twice));
            var unknown = run.Except(delegates).ToArray();
            Assert.True(unknown.Length == 0, "Update polls something that is not a cached delegate: " + string.Join(", ", unknown));
        }

        [Fact]
        public void EveryPollHasItsOwnCostBucketAndName()
        {
            var lines = PollLines();
            foreach (int group in new[] { 1, 2 })
            {
                var shared = lines.GroupBy(m => m.Groups[group].Value).Where(g => g.Count() > 1)
                    .Select(g => g.Key + " (" + string.Join(", ", g.Select(m => m.Groups[3].Value)) + ")").ToArray();
                Assert.True(shared.Length == 0, "polls that share a cost bucket or a name: " + string.Join("; ", shared));
            }
        }

        static string RepoFile(string rel)
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (File.Exists(Path.Combine(d.FullName, rel))) return Path.Combine(d.FullName, rel);
            throw new FileNotFoundException(rel);
        }
    }
}
