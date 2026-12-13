// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Storage;

// S7.1.4 and S7.1.9: the free-space question of the library is asked about an existing folder.
public sealed class NearestFolderTests : IDisposable
{
    private readonly TemporaryFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void AnExistingFolderIsItsOwnNearest() =>
        Assert.Equal(_folder.Path, NearestFolder.Of(_folder.Path));

    [Fact]
    public void AFolderThatDoesNotExistYetGivesItsNearestAncestor()
    {
        var missing = Path.Combine(_folder.Path, "library", "steamapps");

        Assert.Equal(_folder.Path, NearestFolder.Of(missing));
    }

    [Fact]
    public void AFileCountsAsMissingAndGivesItsFolder()
    {
        var file = Path.Combine(_folder.Path, "file.bin");
        File.WriteAllBytes(file, [1]);

        Assert.Equal(_folder.Path, NearestFolder.Of(file));
    }
}
