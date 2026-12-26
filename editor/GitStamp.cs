// GitStamp.cs — the commit a directory's git checkout is at, read from git's own files, no git process (2026-10-12).
// A golden's header names the editor commit it was captured at (BakeGoldenRules.Compose), so a moved count can be
// attributed to the commits since. The package lives in a plain checkout or in a worktree (whose .git is a FILE naming
// the gitdir, with refs in the common dir); either is read here. Never throws, never launches anything.
//
// THE FULL ID TOO (2026-12-26, ninth review): seven models were baked while the editor's checkout held an unmerged
// branch, and a bake recorded only its date - nothing could find those bakes afterwards. A bake now records the commit
// the editor package was compiled from (the registry's `bakedRev`, written beside `bakedUtc` by
// ModelFactoryWindow.ApplyBakeGuids): FullHead is the same reading as ShortHead, all forty characters, and OfPackage
// says which commit an installed package is at. What it cannot say: edits that were never committed.
using System;
using System.IO;
using System.Linq;

public static class GitStamp
{
    /// The short (7) commit hash of the checkout containing `startDir`, or "unknown".
    public static string ShortHead(string startDir) => Short(Head(startDir));

    /// The full commit id of the checkout containing `startDir`: 40 lowercase hex characters, or "" when it cannot be
    /// read (no checkout, a broken one, a ref that names no commit).
    public static string FullHead(string startDir) => FullId(Head(startDir));

    /// `text` as a full commit id - 40 hex characters, lowercase - or "" when it is not one.
    public static string FullId(string text)
    {
        string sha = (text ?? "").Trim();
        return sha.Length == 40 && sha.All(Uri.IsHexDigit) ? sha.ToLowerInvariant() : "";
    }

    /// <summary>The commit a bake may record: the id read when the editor LOADED its code and the id read AT THE BAKE,
    /// when both are the same full id; "" otherwise. Neither read is right alone (the two reviews of `bakedRev`,
    /// 2026-12-26). Read at the bake only: the checkout moves under a running editor and Unity compiles the new files
    /// at its next refresh, so a bake that runs meanwhile runs the old code under the new id. Read at the load only: a
    /// commit or a merge that changes no compiled file reloads nothing, and an edit Unity compiled and that was then
    /// committed in place is the commit AFTER the one read - the id stays one behind. When the two agree no such move
    /// happened since the code was loaded; when they differ the bake's commit is not known, and an empty stamp is
    /// honest where either id would be a guess.</summary>
    public static string Agreed(string atLoad, string atBake)
    {
        string a = FullId(atLoad);
        return a != "" && a == FullId(atBake) ? a : "";
    }

    /// The commit an installed editor package is compiled from, for a bake's `bakedRev`; "" when no commit names that
    /// code. `source` is the Package Manager's word for how the package got there (PackageSource, as text):
    ///   Git               the commit the Package Manager resolved (`gitHash`). The copy it compiles lies in the HOST
    ///                     project's package cache without a .git of its own, so walking up from it would find the
    ///                     host project's checkout - somebody else's commit;
    ///   Local, Embedded   HEAD of a checkout rooted at the package itself or the HAF repo containing editor/.
    ///   anything else     (a registry, a tarball, built in, unknown, or null = compiled out of Assets/) "".
    public static string OfPackage(string source, string gitHash, string resolvedPath)
    {
        if (source == "Git") return FullId(gitHash);
        if ((source != "Local" && source != "Embedded") || string.IsNullOrEmpty(resolvedPath)) return "";
        try
        {
            var package = new DirectoryInfo(resolvedPath);
            if (HasGitEntry(package.FullName)) return FullHead(package.FullName);
            var parent = package.Parent;
            // Embedded and local packages can be copies inside the host project. Only walk up for the HAF layout.
            if (parent != null && package.Name == "editor" && HasGitEntry(parent.FullName)
                && File.Exists(Path.Combine(parent.FullName, "HumankindAssetFramework.csproj")))
                return FullHead(parent.FullName);
        }
        catch { }
        return "";
    }

    static bool HasGitEntry(string root)
    {
        string path = Path.Combine(root, ".git");
        return Directory.Exists(path) || File.Exists(path);
    }

    // what HEAD of the checkout containing `startDir` names, as git wrote it (not validated), or null
    static string Head(string startDir)
    {
        try
        {
            string dir = Path.GetFullPath(startDir);
            while (!string.IsNullOrEmpty(dir))
            {
                string dotGit = Path.Combine(dir, ".git");
                if (Directory.Exists(dotGit)) return Resolve(dotGit, dotGit);
                if (File.Exists(dotGit))
                {
                    string first = File.ReadLines(dotGit).FirstOrDefault() ?? "";
                    if (!first.StartsWith("gitdir:", StringComparison.Ordinal)) return null;
                    string gitdir = first.Substring(7).Trim();
                    if (!Path.IsPathRooted(gitdir)) gitdir = Path.GetFullPath(Path.Combine(dir, gitdir));
                    string common = gitdir, commonFile = Path.Combine(gitdir, "commondir");
                    if (File.Exists(commonFile))
                    {
                        string c = (File.ReadLines(commonFile).FirstOrDefault() ?? "").Trim();
                        if (c.Length > 0) common = Path.IsPathRooted(c) ? c : Path.GetFullPath(Path.Combine(gitdir, c));
                    }
                    return Resolve(gitdir, common);
                }
                dir = Path.GetDirectoryName(dir);
            }
        }
        catch { }
        return null;
    }

    static string Resolve(string gitdir, string common)
    {
        string head = (File.ReadLines(Path.Combine(gitdir, "HEAD")).FirstOrDefault() ?? "").Trim();
        if (!head.StartsWith("ref:", StringComparison.Ordinal)) return head;
        string refName = head.Substring(4).Trim();
        foreach (string root in new[] { gitdir, common })
        {
            string refFile = Path.Combine(root, refName.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(refFile)) return (File.ReadLines(refFile).FirstOrDefault() ?? "").Trim();
        }
        string packed = Path.Combine(common, "packed-refs");
        if (File.Exists(packed))
            foreach (string line in File.ReadLines(packed))
                if (line.EndsWith(" " + refName, StringComparison.Ordinal) && line.IndexOf(' ') > 0)
                    return line.Substring(0, line.IndexOf(' '));
        return null;
    }

    static string Short(string sha) => sha != null && sha.Length >= 7 && sha.All(Uri.IsHexDigit) ? sha.Substring(0, 7).ToLowerInvariant() : "unknown";
}
