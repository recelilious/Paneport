// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S7.1.9: the desktop head's --folder argument and its refusal of a git working tree.
public sealed class DesktopFolderChoiceTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void NoArgumentIsNeitherRequestedNorAProblem()
    {
        var choice = DesktopFolderChoice.Parse(["--other", "x"], _folder.Path);

        Assert.False(choice.IsRequested);
        Assert.Null(choice.Problem);
        Assert.Null(choice.LibraryFolder);
    }

    [Fact]
    public void AFolderGivesTheThreeFoldersBelowIt()
    {
        var root = Path.Combine(_folder.Path, "steam");

        var choice = DesktopFolderChoice.Parse(["--folder", root], _folder.Path);

        Assert.True(choice.IsRequested);
        Assert.Null(choice.Problem);
        Assert.Equal(root, choice.Root);
        Assert.Equal(Path.Combine(root, "library"), choice.LibraryFolder);
        Assert.Equal(Path.Combine(root, "downloads"), choice.DownloadsFolder);
        Assert.Equal(Path.Combine(root, "cache"), choice.CacheFolder);
    }

    [Fact]
    public void TheEqualsFormIsRead()
    {
        var choice = DesktopFolderChoice.Parse(["--folder=" + Path.Combine(_folder.Path, "steam")], _folder.Path);

        Assert.Equal(Path.Combine(_folder.Path, "steam"), choice.Root);
    }

    [Fact]
    public void ARelativePathIsMadeFullAgainstTheCurrentDirectory()
    {
        var choice = DesktopFolderChoice.Parse(["--folder", Path.Combine("data", "steam")], _folder.Path);

        Assert.Equal(Path.Combine(_folder.Path, "data", "steam"), choice.Root);
    }

    [Fact]
    public void AMissingValueIsAProblem()
    {
        var choice = DesktopFolderChoice.Parse(["--folder"], _folder.Path);

        Assert.False(choice.IsRequested);
        Assert.NotNull(choice.Problem);
    }

    [Fact]
    public void AFolderInsideAGitWorkingTreeIsRefusedWithoutNamingThePath()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "repo", ".git"));
        var inside = Path.Combine(_folder.Path, "repo", "deep", "steam");

        var choice = DesktopFolderChoice.Parse(["--folder", inside], _folder.Path);

        Assert.False(choice.IsRequested);
        Assert.Contains("git working tree", choice.Problem, StringComparison.Ordinal);
        Assert.DoesNotContain(_folder.Path, choice.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void AGitFileOfAWorktreeCountsToo()
    {
        var tree = Path.Combine(_folder.Path, "worktree");
        Directory.CreateDirectory(tree);
        File.WriteAllText(Path.Combine(tree, ".git"), "gitdir: elsewhere");

        var choice = DesktopFolderChoice.Parse(["--folder", Path.Combine(tree, "steam")], _folder.Path);

        Assert.False(choice.IsRequested);
        Assert.NotNull(choice.Problem);
    }

    [Fact]
    public void AFolderBesideAWorkingTreeIsFine()
    {
        Directory.CreateDirectory(Path.Combine(_folder.Path, "repo", ".git"));

        var choice = DesktopFolderChoice.Parse(["--folder", Path.Combine(_folder.Path, "steam")], _folder.Path);

        Assert.True(choice.IsRequested);
    }
}
