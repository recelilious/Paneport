// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Dock;
using Xunit;

namespace Paneport.Core.Tests.Dock;

// S8.2.2: the verifier accepts a package only for a pinned build and file with the pinned size and hash.
public sealed class ClientPackageVerifierTests
{
    private const string Hash = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    private static ClientPackageVerifier Verifier() => new(ClientPinReader.Read(Encoding.UTF8.GetBytes(
        $$"""{"schema":1,"updateServer":"https://example.com/","builds":[{"id":"b","packages":[{"file":"f","size":10,"sha256":"{{Hash}}"}],"library":{"file":"steamclient64.dll","size":1,"sha256":"{{Hash}}"},"unpackedListSha256":"{{Hash}}"}]}""")).Table!);

    [Fact]
    public void PinnedPackageWithMatchingSizeAndHashIsAccepted() =>
        Assert.Null(Verifier().Check("b", "f", 10, Hash));

    [Fact]
    public void UnknownBuildIsRefused() =>
        Assert.Equal(ClientPackageRefusal.UnknownBuild, Verifier().Check("x", "f", 10, Hash));

    [Fact]
    public void UnknownFileIsRefused() =>
        Assert.Equal(ClientPackageRefusal.UnknownFile, Verifier().Check("b", "g", 10, Hash));

    [Fact]
    public void SizeMismatchIsRefused() =>
        Assert.Equal(ClientPackageRefusal.SizeMismatch, Verifier().Check("b", "f", 11, Hash));

    [Fact]
    public void HashMismatchIsRefused() =>
        Assert.Equal(ClientPackageRefusal.HashMismatch, Verifier().Check("b", "f", 10, new string('0', 64)));

    [Fact]
    public void EmptyTableHasNoSupportedBuild() =>
        Assert.Equal(ClientPackageRefusal.NoSupportedBuild, new ClientPackageVerifier(ClientPinTable.Empty).Check("b", "f", 10, Hash));

    [Fact]
    public void EveryRefusalHasItsOwnReason()
    {
        var texts = Enum.GetValues<ClientPackageRefusal>().Select(ClientPackageTexts.Describe).ToList();

        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
    }
}
