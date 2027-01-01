// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Steam;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;

namespace Paneport.Core.Tests.Shelf;

// The frame over fakes: a Steam library that the test publishes to, added programs that the test lists,
// a real store of the times over a file system in memory, and a clock in UTC that starts on Sunday,
// 15 November 2026, at noon. Not a test.
internal sealed class ShelfFixture
{
    public const string Folder = "/container/settings";

    private FrameViewModel? _frame;
    private AppServices? _services;

    public ShelfFixture()
    {
        Fakes.UseSteamLibrary = true;
        Fakes.Time.Zone = TimeZoneInfo.Utc;
        Fakes.ImportedTitles = Programs = new FakeLibraryService(Added);
        Store = new FileLastUsedStore(Folder, Files, Fakes.Time, Fakes.Log);
        Fakes.LastUsed = Store;
    }

    public FakeServices Fakes { get; } = new();

    public List<Title> Added { get; } = [];

    public FakeLibraryService Programs { get; }

    public FakeFileSystem Files { get; } = new();

    public FileLastUsedStore Store { get; }

    public FakeSteamLibrary Library => Fakes.SteamLibrary;

    public FrameViewModel Frame => _frame ??= new FrameViewModel(Services, Fakes.Dispatcher, Fakes.Time);

    // The services of the frame, made once, so that a test reaches what the pages share.
    public AppServices Services => _services ??= Fakes.ToAppServices();

    public ShelfViewModel Shelf => Frame.Shelf;

    public IEnumerable<string> OnDevice => Names(ShelfTexts.GroupOnDevice);

    public IEnumerable<string> NotDownloaded => Names(ShelfTexts.GroupNotDownloaded);

    // The check program, which a phone has from the start.
    public static Title Check { get; } =
        new(GameCheck.Id, "Game check", InstallState.Installed, LaunchPath.Direct) { IsBuiltIn = true };

    public static Title Program(string slug, string name, bool gone = false) => new(
        TitleId.Local(slug), name, gone ? InstallState.NotInstalled : InstallState.Installed, LaunchPath.Direct);

    public void SignedIn()
    {
        Fakes.Steam.SignInState = SteamSignInState.SignedIn;
        Fakes.Steam.Status = new SteamSessionStatus(SteamSessionState.LoggedOn, SignInSaved: true, SteamTransport.None, Problem: null);
    }

    public LastUsedRecorder Record(GameSessionController? controller = null) => new(Store, Library, controller);

    public async Task ShowAsync()
    {
        await Frame.ShowAsync();
        Run();
    }

    public async Task SelectAsync(FrameTabKind tab)
    {
        await Frame.SelectAsync(tab);
        Run();
    }

    public void Publish(IEnumerable<SteamTitle> titles, params SteamDownload[] downloads)
    {
        Library.Publish(SteamSamples.State(titles, downloads));
        Run();
    }

    public void Run() => Fakes.Dispatcher.RunPending();

    public void Advance(TimeSpan time)
    {
        Fakes.Time.Advance(time);
        Run();
    }

    public ShelfRowViewModel Row(string name) =>
        Shelf.Groups.SelectMany(group => group.Rows).Single(row => row.Name == name);

    private IEnumerable<string> Names(string title) =>
        Shelf.Groups.Where(group => group.Title == title).SelectMany(group => group.Rows).Select(row => row.Name);
}
