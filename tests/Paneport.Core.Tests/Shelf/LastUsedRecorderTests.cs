// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>What counts as an arrival, and what a sign-out forgets (<c>docs/design/native-pages.md</c> section 7).</summary>
public sealed class LastUsedRecorderTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private readonly FakeSteamLibrary _library = new();
    private readonly FileLastUsedStore _store = new("synthetic", new FakeFileSystem(), new FakeTimeProvider(), new RecordingLog());

    public void Dispose() => _store.Dispose();

    private static SteamTitle Absent(uint id) => SteamSamples.Owned(id, $"Title {id}");

    private static SteamTitle Present(uint id) => SteamSamples.Installed(id, $"Title {id}");

    private void Publish(params SteamTitle[] titles) => _library.Publish(SteamSamples.State(titles));

    [Fact]
    public void TheFirstListsAfterTheStartAreNoArrival()
    {
        _ = new LastUsedRecorder(_store, _library);

        _library.Publish(SteamLibraryState.Empty);
        Publish(Present(Id), Present(Id + 1));

        Assert.Empty(_store.Snapshot);
    }

    [Fact]
    public void TheEndOfAnInstallIsAnArrivalAlsoWhenTheListChangedItsOrder()
    {
        Publish(Absent(Id), Absent(Id + 1));
        _ = new LastUsedRecorder(_store, _library);

        Publish(Absent(Id) with { Install = InstallState.Downloading(0.5) }, Absent(Id + 1));
        Assert.Empty(_store.Snapshot);
        Publish(Absent(Id + 1), Present(Id));

        Assert.Equal([TitleId.Steam(Id)], _store.Snapshot.Keys);
        Assert.NotNull(_store.Snapshot[TitleId.Steam(Id)].Arrived);
    }

    [Fact]
    public void TheEndOfAnUpdateIsNoArrival()
    {
        var updating = Present(Id) with { IsUpdatePending = true, Install = InstallState.Downloading(0.5) };
        Publish(updating);
        _ = new LastUsedRecorder(_store, _library);

        Publish(Present(Id));

        Assert.Empty(_store.Snapshot);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASignOutAndAnotherAccountForgetTheSteamGamesThatAreNotOnThePhone(bool anotherAccount)
    {
        var steam = new FakeSteamService();
        Publish(Present(Id), Absent(Id + 1));
        _ = new LastUsedRecorder(_store, _library, steam: steam);
        await _store.PlayedAsync(TitleId.Steam(Id));
        await _store.PlayedAsync(TitleId.Steam(Id + 1));
        await _store.PlayedAsync(TitleId.Steam(Id + 2));
        await _store.PlayedAsync(TitleId.Local("orchard"));

        if (anotherAccount)
        {
            steam.RaiseAccountChanged();
        }
        else
        {
            await _library.SignOutAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(
            ["local-orchard", $"steam-{Id}"],
            _store.Snapshot.Keys.Select(id => id.ToString()).Order(StringComparer.Ordinal));
    }
}
