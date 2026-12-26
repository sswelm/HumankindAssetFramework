using System;
using System.IO;
using System.Linq;
using Xunit;

// GitStamp (editor/GitStamp.cs): the commit a checkout is at, from git's files alone - a plain .git directory, a
// worktree's .git FILE with its common dir, packed refs, a detached HEAD, and no git at all. A golden's header
// names this commit (BakeGoldenRules.Compose), so a moved count is attributed to the commits since.
public class GitStampTests
{
    sealed class Temp : IDisposable
    {
        public readonly string Dir = Path.Combine(Path.GetTempPath(), "haf-gitstamp-" + Guid.NewGuid().ToString("N"));
        public Temp() { Directory.CreateDirectory(Dir); }
        public string Sub(params string[] p) { string d = Path.Combine(new[] { Dir }.Concat(p).ToArray()); Directory.CreateDirectory(d); return d; }
        public void Dispose() { try { Directory.Delete(Dir, true); } catch { } }
    }

    [Fact]
    public void A_plain_checkout_reads_HEAD_then_the_branch_ref()
    {
        using (var t = new Temp())
        {
            string git = t.Sub(".git"); t.Sub(".git", "refs", "heads");
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/master\n");
            File.WriteAllText(Path.Combine(git, "refs", "heads", "master"), "1b5f9c5e0d4c3b2a1908f7e6d5c4b3a291807f6e\n");
            Assert.Equal("1b5f9c5", GitStamp.ShortHead(t.Sub("editor")));   // from a subdirectory, walking up
            Assert.Equal("1b5f9c5", GitStamp.ShortHead(t.Dir));
        }
    }

    [Fact]
    public void A_packed_ref_and_a_detached_head_are_read_too()
    {
        using (var t = new Temp())
        {
            string git = t.Sub(".git");
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/fix/x\n");
            File.WriteAllText(Path.Combine(git, "packed-refs"), "# pack-refs with: peeled fully-peeled sorted \nabcdef0123456789abcdef0123456789abcdef01 refs/heads/master\n0123456789abcdef0123456789abcdef01234567 refs/heads/fix/x\n");
            Assert.Equal("0123456", GitStamp.ShortHead(t.Dir));
            File.WriteAllText(Path.Combine(git, "HEAD"), "fedcba9876543210fedcba9876543210fedcba98\n");
            Assert.Equal("fedcba9", GitStamp.ShortHead(t.Dir));
        }
    }

    [Fact]
    public void A_worktree_reads_its_gitdir_file_and_the_common_dirs_refs()
    {
        using (var t = new Temp())
        {
            string main = t.Sub("main", ".git"); t.Sub("main", ".git", "refs", "heads", "fix");
            File.WriteAllText(Path.Combine(main, "refs", "heads", "fix", "y"), "9999999aaaaaaa000000000000000000000000ff\n");
            string wtGit = t.Sub("main", ".git", "worktrees", "y");
            File.WriteAllText(Path.Combine(wtGit, "HEAD"), "ref: refs/heads/fix/y\n");
            File.WriteAllText(Path.Combine(wtGit, "commondir"), "../..\n");
            string wt = t.Sub("wt-y");
            File.WriteAllText(Path.Combine(wt, ".git"), "gitdir: " + wtGit + "\n");
            Assert.Equal("9999999", GitStamp.ShortHead(t.Sub("wt-y", "editor")));
        }
    }

    [Fact]
    public void No_git_or_a_broken_one_is_unknown_never_a_throw()
    {
        using (var t = new Temp())
        {
            Assert.Equal("unknown", GitStamp.ShortHead(t.Sub("plain")));
            string git = t.Sub("broken", ".git");
            File.WriteAllText(Path.Combine(git, "HEAD"), "ref: refs/heads/nowhere\n");
            Assert.Equal("unknown", GitStamp.ShortHead(t.Sub("broken")));
            File.WriteAllText(Path.Combine(t.Sub("file"), ".git"), "not a gitdir line\n");
            Assert.Equal("unknown", GitStamp.ShortHead(t.Sub("file")));
            Assert.Equal("unknown", GitStamp.ShortHead(Path.Combine(t.Dir, "does-not-exist")));
        }
    }

    // ---- the FULL id (2026-12-26, ninth review): what a bake records as `bakedRev` ----------------------------------
    // 40 lowercase hex characters, or "" - never "unknown", never a throw. The same reading as ShortHead above.

    const string A = "1b5f9c5e0d4c3b2a1908f7e6d5c4b3a291807f6e", B = "0123456789abcdef0123456789abcdef01234567", C = "fedcba9876543210fedcba9876543210fedcba98";

    static string Checkout(Temp t, string name, string head)
    {
        string git = t.Sub(name, ".git");
        File.WriteAllText(Path.Combine(git, "HEAD"), head);
        return git;
    }

    [Fact]
    public void The_full_id_of_a_plain_checkout_is_the_loose_ref_HEAD_names()
    {
        using (var t = new Temp())
        {
            string git = Checkout(t, "repo", "ref: refs/heads/master\n");
            Directory.CreateDirectory(Path.Combine(git, "refs", "heads"));
            File.WriteAllText(Path.Combine(git, "refs", "heads", "master"), A + "\n");
            // another branch and a packed line for the SAME branch: the loose file is the newer one and wins, as in git
            File.WriteAllText(Path.Combine(git, "refs", "heads", "other"), B + "\n");
            File.WriteAllText(Path.Combine(git, "packed-refs"), C + " refs/heads/master\n");
            Assert.Equal(A, GitStamp.FullHead(t.Sub("repo", "editor", "Plugins")));   // from two folders down, walking up
            Assert.Equal(A, GitStamp.FullHead(t.Sub("repo")));
            Assert.Equal("1b5f9c5", GitStamp.ShortHead(t.Sub("repo")));              // the goldens' stamp is its first seven
        }
    }

    [Fact]
    public void The_full_id_is_read_from_packed_refs_when_the_branch_has_no_loose_file()
    {
        using (var t = new Temp())
        {
            string git = Checkout(t, "repo", "ref: refs/heads/master\n");
            // a branch whose name ENDS in the wanted one, a peeled tag line and a tag stand beside it: none of them is the answer
            File.WriteAllText(Path.Combine(git, "packed-refs"),
                "# pack-refs with: peeled fully-peeled sorted \n" + B + " refs/heads/old/refs/heads/master\n" + C + " refs/tags/v1\n^" + B + "\n" + A + " refs/heads/master\n");
            Assert.Equal(A, GitStamp.FullHead(t.Sub("repo")));
        }
    }

    [Fact]
    public void A_detached_HEAD_is_its_own_id_and_upper_case_comes_out_lower()
    {
        using (var t = new Temp())
        {
            Checkout(t, "detached", C + "\n");
            Assert.Equal(C, GitStamp.FullHead(t.Sub("detached")));
            Checkout(t, "upper", "FEDCBA9876543210FEDCBA9876543210FEDCBA98\n");
            Assert.Equal(C, GitStamp.FullHead(t.Sub("upper")));
            Checkout(t, "nonewline", "  " + B + "  ");
            Assert.Equal(B, GitStamp.FullHead(t.Sub("nonewline")));
        }
    }

    [Fact]
    public void A_branch_name_with_slashes_is_read_loose_and_packed()
    {
        using (var t = new Temp())
        {
            string loose = Checkout(t, "loose", "ref: refs/heads/fix/review9/editor\n");
            Directory.CreateDirectory(Path.Combine(loose, "refs", "heads", "fix", "review9"));
            File.WriteAllText(Path.Combine(loose, "refs", "heads", "fix", "review9", "editor"), A + "\n");
            File.WriteAllText(Path.Combine(loose, "refs", "heads", "fix", "review9", "plugin"), B + "\n");
            Assert.Equal(A, GitStamp.FullHead(t.Sub("loose")));
            string packed = Checkout(t, "packed", "ref: refs/heads/fix/review9/editor\n");
            File.WriteAllText(Path.Combine(packed, "packed-refs"), B + " refs/heads/fix/review9/plugin\n" + C + " refs/heads/fix/review9/editor\n" + A + " refs/heads/fix/review9\n");
            Assert.Equal(C, GitStamp.FullHead(t.Sub("packed")));
        }
    }

    [Fact]
    public void A_worktree_reads_its_own_HEAD_and_the_branch_from_the_common_dir()
    {
        using (var t = new Temp())
        {
            // the main checkout is on master (A); the worktree is on fix/y (B), a loose ref of the COMMON dir
            string main = Checkout(t, "main", "ref: refs/heads/master\n");
            Directory.CreateDirectory(Path.Combine(main, "refs", "heads", "fix"));
            File.WriteAllText(Path.Combine(main, "refs", "heads", "master"), A + "\n");
            File.WriteAllText(Path.Combine(main, "refs", "heads", "fix", "y"), B + "\n");
            string wtGit = t.Sub("main", ".git", "worktrees", "y");
            File.WriteAllText(Path.Combine(wtGit, "HEAD"), "ref: refs/heads/fix/y\n");
            File.WriteAllText(Path.Combine(wtGit, "commondir"), "../..\n");
            File.WriteAllText(Path.Combine(t.Sub("wt-y"), ".git"), "gitdir: " + wtGit + "\n");
            Assert.Equal(B, GitStamp.FullHead(t.Sub("wt-y", "editor")));
            Assert.Equal(A, GitStamp.FullHead(t.Sub("main", "editor")));

            // a second worktree: a gitdir written RELATIVE to the worktree, its branch only in the common dir's packed-refs
            string wtGit2 = t.Sub("main", ".git", "worktrees", "z");
            File.WriteAllText(Path.Combine(wtGit2, "HEAD"), "ref: refs/heads/fix/z\n");
            File.WriteAllText(Path.Combine(wtGit2, "commondir"), "../..\n");
            File.WriteAllText(Path.Combine(main, "packed-refs"), C + " refs/heads/fix/z\n");
            File.WriteAllText(Path.Combine(t.Sub("wt-z"), ".git"), "gitdir: ../main/.git/worktrees/z\n");
            Assert.Equal(C, GitStamp.FullHead(t.Sub("wt-z", "editor")));

            // a worktree with a detached HEAD
            File.WriteAllText(Path.Combine(wtGit2, "HEAD"), A + "\n");
            Assert.Equal(A, GitStamp.FullHead(t.Sub("wt-z")));
        }
    }

    [Fact]
    public void No_checkout_a_missing_or_a_garbled_HEAD_is_empty_never_a_throw()
    {
        using (var t = new Temp())
        {
            Assert.Equal("", GitStamp.FullHead(t.Sub("plain")));
            Assert.Equal("", GitStamp.FullHead(Path.Combine(t.Dir, "does-not-exist")));
            Assert.Equal("", GitStamp.FullHead(""));
            Assert.Equal("", GitStamp.FullHead(null));
            t.Sub("nohead", ".git");                                             // a .git folder without a HEAD file
            Assert.Equal("", GitStamp.FullHead(t.Sub("nohead")));
            Checkout(t, "empty", "");
            Assert.Equal("", GitStamp.FullHead(t.Sub("empty")));
            Checkout(t, "garbled", "<<<<<<< HEAD\n");
            Assert.Equal("", GitStamp.FullHead(t.Sub("garbled")));
            Checkout(t, "nowhere", "ref: refs/heads/nowhere\n");                 // a branch without a commit (a fresh `git init`)
            Assert.Equal("", GitStamp.FullHead(t.Sub("nowhere")));
            string bad = Checkout(t, "badref", "ref: refs/heads/master\n");      // the ref file holds no commit id
            Directory.CreateDirectory(Path.Combine(bad, "refs", "heads"));
            File.WriteAllText(Path.Combine(bad, "refs", "heads", "master"), "not a commit\n");
            Assert.Equal("", GitStamp.FullHead(t.Sub("badref")));
            File.WriteAllText(Path.Combine(t.Sub("file"), ".git"), "not a gitdir line\n");
            Assert.Equal("", GitStamp.FullHead(t.Sub("file")));
            File.WriteAllText(Path.Combine(t.Sub("gone"), ".git"), "gitdir: " + Path.Combine(t.Dir, "no-such-gitdir") + "\n");
            Assert.Equal("", GitStamp.FullHead(t.Sub("gone")));
            // a short id is a stamp for a golden's header, not a full id; nor is a SHA-256 one or forty characters that are not hex
            Checkout(t, "short", "1b5f9c5\n");
            Assert.Equal("1b5f9c5", GitStamp.ShortHead(t.Sub("short")));
            Assert.Equal("", GitStamp.FullHead(t.Sub("short")));
        }
    }

    // A bake records its commit only when the id read at the load and the id read at the bake are the same full id.
    [Theory]
    [InlineData("0123456789abcdef0123456789abcdef01234567", "0123456789abcdef0123456789abcdef01234567", "0123456789abcdef0123456789abcdef01234567")]   // nothing moved
    [InlineData("0123456789abcdef0123456789abcdef01234567", "fedcba9876543210fedcba9876543210fedcba98", "")]   // the checkout moved since the load
    [InlineData("fedcba9876543210fedcba9876543210fedcba98", "0123456789abcdef0123456789abcdef01234567", "")]   // ... either way round
    [InlineData("", "0123456789abcdef0123456789abcdef01234567", "")]                                           // nothing read at the load
    [InlineData("0123456789abcdef0123456789abcdef01234567", "", "")]                                           // nothing read at the bake
    [InlineData("", "", "")]
    [InlineData(null, null, "")]
    [InlineData("0123456", "0123456", "")]                                                                      // two short ids that agree are still no full id
    [InlineData("0123456789ABCDEF0123456789ABCDEF01234567", "0123456789abcdef0123456789abcdef01234567", "0123456789abcdef0123456789abcdef01234567")]   // one commit, two spellings
    public void A_bake_records_its_commit_only_when_the_load_and_the_bake_read_the_same_one(string atLoad, string atBake, string expected)
        => Assert.Equal(expected, GitStamp.Agreed(atLoad, atBake));

    [Fact]
    public void A_full_id_is_forty_hex_characters_and_nothing_else()
    {
        Assert.Equal(A, GitStamp.FullId(A));
        Assert.Equal(A, GitStamp.FullId("  " + A.ToUpperInvariant() + "\r\n"));
        Assert.Equal("", GitStamp.FullId(null));
        Assert.Equal("", GitStamp.FullId(""));
        Assert.Equal("", GitStamp.FullId(A.Substring(1)));                       // 39
        Assert.Equal("", GitStamp.FullId(A + "0"));                              // 41
        Assert.Equal("", GitStamp.FullId(A + A.Substring(0, 24)));               // 64: a SHA-256 id is not what the key promises
        Assert.Equal("", GitStamp.FullId("g" + A.Substring(1)));                 // forty characters, one not hex
        Assert.Equal("", GitStamp.FullId("unknown"));
    }

    [Fact]
    public void An_installed_package_is_at_the_commit_its_kind_of_install_says()
    {
        using (var t = new Temp())
        {
            // a checkout at A, with the package folder inside it
            string git = Checkout(t, "repo", "ref: refs/heads/master\n");
            Directory.CreateDirectory(Path.Combine(git, "refs", "heads"));
            File.WriteAllText(Path.Combine(git, "refs", "heads", "master"), A + "\n");
            string editor = t.Sub("repo", "editor");
            File.WriteAllText(Path.Combine(t.Sub("repo"), "HumankindAssetFramework.csproj"), "");

            // A file: dependency on HAF's editor/ or a package that has a checkout of its own.
            Assert.Equal(A, GitStamp.OfPackage("Local", null, editor));
            string embeddedPath = t.Sub("repo", "Packages", "com.sswelm.haf-authoring");
            Assert.Equal("", GitStamp.OfPackage("Embedded", null, embeddedPath));
            Assert.Equal("", GitStamp.OfPackage("Local", null, embeddedPath));
            Checkout(t, Path.Combine("repo", "Packages", "com.sswelm.haf-authoring"), B + "\n");
            Assert.Equal(B, GitStamp.OfPackage("Embedded", null, embeddedPath));

            Checkout(t, "host", B + "\n");
            Assert.Equal("", GitStamp.OfPackage("Local", null, t.Sub("host", "editor")));
            Assert.Equal("", GitStamp.OfPackage("Embedded", null, t.Sub("host", "Packages", "com.sswelm.haf-authoring")));
            Assert.Equal(A, GitStamp.OfPackage("Local", B, editor));             // a hash is not asked of a working copy
            Assert.Equal("", GitStamp.OfPackage("Local", B, null));
            Assert.Equal("", GitStamp.OfPackage("Local", B, ""));
            Assert.Equal("", GitStamp.OfPackage("Local", null, t.Sub("elsewhere")));

            // a git install: the commit the Package Manager resolved - NOT the checkout the cached copy happens to lie in
            // (that is the host project's repository, at a commit of its own)
            string cache = t.Sub("repo", "Library", "PackageCache", "com.sswelm.haf-authoring@0123456789");
            Assert.Equal(B, GitStamp.OfPackage("Git", B, cache));
            Assert.Equal(B, GitStamp.OfPackage("Git", B.ToUpperInvariant(), null));
            Assert.Equal("", GitStamp.OfPackage("Git", null, cache));
            Assert.Equal("", GitStamp.OfPackage("Git", "main", cache));

            // every other kind has no commit that names its code, wherever it lies
            foreach (string source in new[] { "Registry", "LocalTarball", "BuiltIn", "Unknown", "", null, "local", "git" })
                Assert.Equal("", GitStamp.OfPackage(source, B, editor));
        }
    }

    // THE WIRING, which only the source can show here (the Unity side runs it: Bake Tests, "a bake records the commit of
    // the editor code beside its date ..."). The registry is written by Unity's JsonUtility from ModelDef's public
    // fields, so the KEY is the field's name: `bakedRev`, on the object that has `bakedUtc`. The one writer of the bake's
    // guids (the Factory, the Animation Lab and the CLI all call it) stamps it, a clone starts without it, and
    // "Save settings" keeps the registry's.
    [Fact]
    public void A_bake_writes_the_full_id_as_bakedRev_beside_bakedUtc()
    {
        string registry = Source("editor", "ModelRegistry.cs");
        int def = registry.IndexOf("public class ModelDef", StringComparison.Ordinal), end = registry.IndexOf("public class OverrideRef", StringComparison.Ordinal);
        Assert.True(def > 0 && end > def);
        string modelDef = registry.Substring(def, end - def);
        Assert.Equal(1, Live(modelDef, "    public string bakedUtc = \"\";"));
        Assert.Equal(1, Live(modelDef, "    public string bakedRev = \"\";"));

        // every count below is of LIVE code: a line that was commented out does not count (the first plants of these
        // lines, `//` in front, passed a test that only looked for the text)
        string window = Source("editor", "ModelFactoryWindow.cs");
        int apply = window.IndexOf("internal static void ApplyBakeGuids(ModelDef d, BakeConfig cfg, BakeResult r)", StringComparison.Ordinal);
        int next = window.IndexOf("internal static BakeConfig ConfigFor(ModelDef cur)", apply, StringComparison.Ordinal);
        Assert.True(apply > 0 && next > apply);
        string applyBody = window.Substring(apply, next - apply);
        Assert.Equal(1, Live(applyBody, "d.bakedUtc = DateTime.UtcNow.ToString("));
        Assert.Equal(1, Live(applyBody, "d.bakedRev = HafPackageContext.BakedRev();"));
        Assert.Equal(1, Live(window, "clone.bakedUtc = \"\";"));
        Assert.Equal(1, Live(window, "clone.bakedRev = \"\";"));
        Assert.Equal(1, Live(window, "cur.bakedUtc = regE.bakedUtc; cur.bakedRev = regE.bakedRev;"));
        // every writer of the date writes the commit: three places name bakedUtc on the left of an assignment, three bakedRev
        Assert.Equal(3, Live(window, ".bakedUtc = "));
        Assert.Equal(3, Live(window, ".bakedRev = "));
        foreach (string other in new[] { "AnimationLabWindow.cs", "HafCli.cs" })
        {
            string text = Source("editor", other);
            Assert.Equal(1, Live(text, "ModelFactoryWindow.ApplyBakeGuids(cur, cfg, res);"));
            Assert.Equal(0, Live(text, ".bakedUtc = "));
            Assert.Equal(0, Live(text, ".bakedRev = "));
        }

        // the id is the package's own commit, never thrown - read once per domain load (every recompile reloads the
        // domain) AND at the bake:
        string context = Source("editor", "HafPackageContext.cs");
        Assert.Equal(1, Live(context, "[UnityEditor.InitializeOnLoadMethod]"));
        Assert.Equal(1, Live(context, "static void RememberLoadedRev() { loadedRev = ReadRev(); }"));
        // ... and written only when that id and the one read at the bake agree (GitStamp.Agreed, tested below)
        Assert.Equal(1, Live(context, "if (string.IsNullOrEmpty(loadedRev)) return \"\";"));
        Assert.Equal(1, Live(context, "loadedRev = ReadRev();"));    // only the load hook may establish the revision
        Assert.Equal(1, Live(context, "string now = ReadRev();"));
        Assert.Equal(1, Live(context, "string agreed = GitStamp.Agreed(loadedRev, now);"));
        Assert.Equal(1, Live(context, "return agreed;"));
        int baked = context.IndexOf("static string ReadRev()", StringComparison.Ordinal);
        Assert.True(baked > 0);
        string bakedBody = context.Substring(baked, context.IndexOf("\n    }", baked, StringComparison.Ordinal) - baked);
        Assert.Equal(1, Live(bakedBody, "return GitStamp.OfPackage(info.source.ToString(), info.git != null ? info.git.hash : null, info.resolvedPath);"));
        Assert.Equal(1, Live(bakedBody, "catch { return \"\"; }"));
    }

    // how often `part` stands in LIVE code: an occurrence behind a `//` on its line is a comment and does not count
    static int Live(string text, string part)
    {
        int n = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + part.Length, StringComparison.Ordinal))
        {
            int lineStart = text.LastIndexOf('\n', at) + 1;
            if (text.IndexOf("//", lineStart, at - lineStart, StringComparison.Ordinal) < 0) n++;
        }
        return n;
    }

    static string Source(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "editor", "GitStamp.cs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray()));
    }
}
