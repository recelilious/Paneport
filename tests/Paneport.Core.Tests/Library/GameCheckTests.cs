// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Tests.Shared;
using Xunit;

namespace Paneport.Core.Tests.Library;

// S8.5.23: the check program is an ordinary title whose files stay in the app (docs/design/session-flow.md section 2.4).
public sealed class GameCheckTests : IDisposable
{
    private readonly ImportWorkspace _workspace = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public async Task TheReviewedProgramStartsFromTheFolderOfTheApp()
    {
        _workspace.ReviewGameCheck(_workspace.BringGameCheck());

        Assert.True(await _workspace.Importer.PlaceGameCheckAsync());

        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.Equal((GameCheck.Id, "Game check", true, false), (title.Id, title.Name, title.IsBuiltIn, title.Refused));
        Assert.Equal(InstallState.Installed, title.InstallState);
        Assert.Equal(_workspace.GameCheckFolder, _workspace.Importer.InstallFolderOf(GameCheck.Id));
        Assert.Empty(_workspace.Installed());
    }

    // The entry of the player's phone holds no name, so that the title has the one of the phone's language.
    [Fact]
    public async Task ItsNameIsChineseOnAChinesePhone()
    {
        using var chinese = EnglishTexts.Chinese();
        _workspace.BringGameCheck();
        await _workspace.Importer.PlaceGameCheckAsync();

        Assert.Equal("游戏自检", Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Name);
        Assert.Null((await _workspace.Device.LoadAsync(GameCheck.Id, Token)).Entry!.Name);
    }

    // C-0008 section 5: the title has no rule of its own, so another build than the reviewed one has no reviewed values
    // and starts like any program without a file of Steam's.
    [Fact]
    public async Task AProgramThatIsNotTheReviewedOneHasNoReviewedValuesAndStarts()
    {
        _workspace.ReviewGameCheck(new string('a', 64));
        _workspace.BringGameCheck();

        await _workspace.Importer.PlaceGameCheckAsync();

        var effective = (await _workspace.Compat.LoadAsync(GameCheck.Id, Token)).Effective;
        Assert.Equal(
            (ReviewedClassificationUse.UnreviewedBuild, LaunchDecision.Direct),
            (effective.ReviewedClassification, effective.Launch));
        Assert.False(Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).Refused);
    }

    [Fact]
    public async Task AnotherBuildOfTheAppRenewsItAndKeepsWhatThePlayerSet()
    {
        _workspace.BringGameCheck();
        await _workspace.Importer.PlaceGameCheckAsync();
        await _workspace.Device.UpdateAsync(GameCheck.Id, entry => entry! with { JitPoolMiB = 512 }, Token);
        var hash = _workspace.BringGameCheck(build: 2);
        _workspace.ReviewGameCheck(hash);

        Assert.True(await _workspace.Importer.PlaceGameCheckAsync());

        var entry = (await _workspace.Device.LoadAsync(GameCheck.Id, Token)).Entry!;
        Assert.Equal((hash, 512), (Assert.Single(entry.Id.ExeSha256!), entry.JitPoolMiB));
        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(GameCheck.Id));
    }

    // Such as after an older build was installed again. The new entry is the only way back to the title.
    [Fact]
    public async Task AnEntryThatThisBuildCannotReadIsReplacedWithOneWarning()
    {
        _workspace.BringGameCheck();
        await _workspace.Importer.PlaceGameCheckAsync();
        await _workspace.Device.UpdateAsync(GameCheck.Id, entry => entry! with { JitPoolMiB = 512 }, Token);
        var file = Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), GameCheck.Id + ".json");
        var newer = File.ReadAllText(file).Replace("\"schemaVersion\": 1", "\"schemaVersion\": 2", StringComparison.Ordinal);
        File.WriteAllText(file, newer);
        Assert.Equal(TitleEntryStatus.Rejected, (await _workspace.Device.LoadAsync(GameCheck.Id, Token)).Status);

        Assert.True(await _workspace.Importer.PlaceGameCheckAsync());

        Assert.Null((await _workspace.Device.LoadAsync(GameCheck.Id, Token)).Entry!.JitPoolMiB);
        Assert.Equal(
            "The check program's device entry is rejected, and a new one replaces it.",
            Assert.Single(_workspace.Log.Lines, line => line.Level == LogLevel.Warning).Message);
    }

    // An app without the check program gave a program of that name its identity. It stays the user's, also where the
    // reviewed entry of the check program lies under that identity now.
    [Fact]
    public async Task AProgramThatTheUserAddedUnderItsNameStaysTheUsers()
    {
        var id = await _workspace.AddUnderTheCheckProgramsNameAsync();
        _workspace.ReviewGameCheck(_workspace.BringGameCheck());
        var own = (await _workspace.Device.LoadAsync(id, Token)).Entry!.Id.ExeSha256;

        Assert.False(await _workspace.Importer.PlaceGameCheckAsync());

        var title = Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
        Assert.Equal((id, "Paneport check", false), (title.Id, title.Name, title.IsBuiltIn));
        Assert.StartsWith(_workspace.Storage.PathOf(StorageLayout.Library), _workspace.Importer.InstallFolderOf(id), StringComparison.Ordinal);
        Assert.Equal(own, (await _workspace.Device.LoadAsync(id, Token)).Entry!.Id.ExeSha256);
        Assert.Single(
            _workspace.Log.Lines, line => line.Message.Contains("has the check program's identity", StringComparison.Ordinal));

        Assert.Equal(LaunchDecision.Direct, await _workspace.DecisionAsync(id));

        // Once it is removed, the next start of the app has the check program.
        await _workspace.Importer.RemoveAsync(id, Token);
        _workspace.StartAgain();
        Assert.True(await _workspace.Importer.PlaceGameCheckAsync());
        Assert.True(Assert.Single(await _workspace.Library.GetTitlesAsync(Token)).IsBuiltIn);
    }

    // Nothing in the app removes this title, so nothing would remove Windows files of its own.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ItStartsInTheSharedWindowsFilesWhateverTheDefaultOrItsEntrySays(bool noted)
    {
        _workspace.ReviewGameCheck(_workspace.BringGameCheck());
        _workspace.UserDefaults.Saved = new UserDefaults { Prefix = PrefixMode.Isolated };
        await _workspace.Importer.PlaceGameCheckAsync();
        if (noted)
        {
            await _workspace.Device.UpdateAsync(
                GameCheck.Id, entry => entry! with { Prefix = PrefixMode.Isolated }, Token);
            await _workspace.Importer.PlaceGameCheckAsync();
        }

        var title = await _workspace.Compat.LoadAsync(GameCheck.Id, Token);
        var (config, _) = GameSessionConfig.Create(title.Effective, _workspace.GameCheckFolder, "en-US", "/caches", 120, default);

        Assert.Equal(PrefixMode.Isolated, title.Defaults.Prefix);
        Assert.Equal("shared", config!.PrefixName);
    }

    [Theory]
    [InlineData("the program is gone")]
    [InlineData("its entry cannot be written")]
    public async Task WhenItHasNoPlaceTheOtherTitlesAreStillListed(string what)
    {
        var id = await _workspace.ImportAsync("Orchard", "clean");
        _workspace.BringGameCheck();
        if (what == "the program is gone")
        {
            // The entry of the build before stays on the phone.
            await _workspace.Importer.PlaceGameCheckAsync();
            File.Delete(Path.Combine(_workspace.GameCheckFolder, GameCheck.Program));
        }
        else
        {
            Directory.CreateDirectory(Path.Combine(_workspace.Storage.PathOf(StorageLayout.Compat), GameCheck.Id + ".json"));
        }

        Assert.False(await _workspace.Importer.PlaceGameCheckAsync());

        Assert.Equal([id], (await _workspace.Library.GetTitlesAsync(Token)).Select(title => title.Id));
    }

    [Fact]
    public async Task ItCannotBeRemovedAndItsProgramStays()
    {
        _workspace.BringGameCheck();
        await _workspace.Importer.PlaceGameCheckAsync();
        var importer = _workspace.Importer;

        await Assert.ThrowsAsync<ArgumentException>(() => importer.RemoveAsync(GameCheck.Id, Token));
        await Assert.ThrowsAsync<ArgumentException>(
            () => importer.RemoveWithWindowsFilesAsync(GameCheck.Id, _ => Task.FromResult(true), Token));
        await Assert.ThrowsAsync<ArgumentException>(
            () => importer.ChangeProgramAsync(GameCheck.Id, GameCheck.Program, Token));

        Assert.True(File.Exists(Path.Combine(_workspace.GameCheckFolder, GameCheck.Program)));
        Assert.Single(await _workspace.Library.GetTitlesAsync(Token));
    }

    // Also in a build that holds no check program, whose folder is not there then.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnImportOfThatNameTakesAnotherIdentity(bool brought)
    {
        if (brought)
        {
            _workspace.BringGameCheck();
        }

        var id = await _workspace.ImportAsync("Paneport check", "clean");

        Assert.NotEqual(GameCheck.Id, id);
        Assert.StartsWith(_workspace.Storage.PathOf(StorageLayout.Library), _workspace.Importer.InstallFolderOf(id), StringComparison.Ordinal);
    }
}
