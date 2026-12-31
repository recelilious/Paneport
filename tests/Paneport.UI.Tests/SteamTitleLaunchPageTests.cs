// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.2.4: the launch state on the page of a Steam title on a phone-sized window: a Dock title has no
// Launch button, a Direct title has Play at a touch size that reaches the launch flow, a title that
// is not classified has Check again, and a head that does not classify offers no button.
public sealed class SteamTitleLaunchPageTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;
    private static readonly string s_bullet = ((char)0x2022).ToString();

    private readonly GameFixture _games = new();
    private readonly SteamCompatFiles _files;

    public SteamTitleLaunchPageTests()
    {
        _files = new SteamCompatFiles(_games.Workspace);
    }

    public void Dispose() => _games.Dispose();

    private static SteamTitle Installed => SteamSamples.Installed(Id, "Lantern Test App");

    private async Task<(ShellHarness Harness, SteamTitleDetailsPage Page)> OpenAsync(SteamTitle title, bool classifies = true)
    {
        var fakes = _games.Fakes;
        fakes.UseSteamLibrary = true;
        fakes.UseSteamClassification = classifies;
        fakes.Compat = _files.Database;
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(SteamSamples.State([title]));
        var harness = SteamPageKit.Show(fakes);
        var viewModel = new SteamTitleDetailsViewModel(Id, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log);

        // The shell's PushAsync ends when the page's own load has ended, and that load reads the
        // title's entries through real file IO, so the page shows its decision once this returns. The
        // check below turns a shell that stopped waiting into a failure here, not into a flaky one later.
        await SteamPageKit.PushAsync(harness, viewModel);
        Assert.False(viewModel.IsLoading, "The page should have loaded before a test looks at it.");
        await EndOfLookAsync(viewModel);
        harness.Flush();
        return (harness, harness.Page<SteamTitleDetailsPage>());
    }

    // The page of a title that cannot start has the files looked at by itself before it says why, and
    // reads the entries again through real file IO. Its load does not wait for that.
    private static async Task EndOfLookAsync(SteamTitleDetailsViewModel page)
    {
        for (var attempt = 0; attempt < 1000 && page.LaunchText == SteamTitleDetailsViewModel.Checking; attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.NotEqual(SteamTitleDetailsViewModel.Checking, page.LaunchText);
    }

    private static SteamTitleDetailsViewModel ViewModelOf(SteamTitleDetailsPage page) =>
        (SteamTitleDetailsViewModel)page.DataContext!;

    // The task of the command that a tap started. It ends when the command's work has ended and the
    // page has shown the outcome, which one Flush does not wait for where the work goes through real
    // file IO. A tap that started no command fails here, instead of an assertion on a page that
    // never changed.
    private static Task EndOfAsync(IAsyncRelayCommand command) =>
        command.ExecutionTask ?? throw new InvalidOperationException("The tap did not start the command.");

    private static string[] LaunchButtons(SteamTitleDetailsPage page) =>
        [.. SteamPageKit.Named<WrapPanel>(page, "LaunchActions").GetVisualDescendantsOf<Button>()
            .Where(button => button.IsEffectivelyVisible)
            .Select(button => (string)button.Content!)];

    // The reasons as the page lists them: one text per item, without the bullets.
    private static string[] Reasons(SteamTitleDetailsPage page) =>
        [.. SteamPageKit.Named<ItemsControl>(page, "LaunchReasons").GetVisualDescendantsOf<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.Text != s_bullet)
            .Select(text => text.Text!)];

    [AvaloniaFact]
    public async Task ADockTitleShowsTheDockTextAndItsReasonsAndNoLaunchButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        await _files.DockAsync(Id);
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains(SteamTitleDetailsViewModel.NeedsDock, texts);
        Assert.Equal(
            [
                SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound),
                SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown),
            ],
            Reasons(page));
        Assert.False(SteamPageKit.IsShown(page, "Play"));
        Assert.Empty(LaunchButtons(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ADirectTitleShowsPlayAtATouchSizeAndTappingItReachesTheLaunchFlow()
    {
        using var warnings = AvaloniaWarnings.Record();
        await _files.DirectAsync(Id);
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;

        Assert.Contains(SteamTitleDetailsViewModel.StartsDirectly, ShellHarness.TextsIn(page));
        Assert.Equal(["Play", "Graphics settings"], LaunchButtons(page));
        Assert.True(SteamPageKit.Button(page, "Play").Bounds.Height >= 44);

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Play"));

        // The tap started the launch flow, which reads the title's entries again through real file IO
        // before it refuses, so the test waits for the command that the tap ran.
        await EndOfAsync(ViewModelOf(page).LaunchCommand);
        harness.Flush();

        // The launch flow of this fixture has no Steam launch source, so it refuses, and the page says so.
        Assert.Equal(TitleId.Steam(Id), _games.Controller.Title);
        Assert.Equal(GameLaunchPhase.Refused, _games.Controller.Phase);
        var status = SteamPageKit.Named<TextBlock>(page, "LaunchStatus").Text!;
        Assert.Equal("This build of Paneport cannot start Steam games.", status);
        Assert.Contains(SteamTitleDetailsViewModel.NotStarted, ShellHarness.TextsIn(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATitleThatIsNotClassifiedShowsCheckAgainAndTappingItAsksTheClassifier()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;
        var classification = _games.Fakes.SteamClassification;

        Assert.Contains(SteamTitleDetailsViewModel.NotClassifiedYet, ShellHarness.TextsIn(page));
        Assert.Equal(["Check again"], LaunchButtons(page));
        Assert.True(SteamPageKit.Button(page, "CheckAgain").Bounds.Height >= 44);

        await _files.DockAsync(Id);
        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "CheckAgain"));
        await classification.Entered.Task;

        // Entered only says that the classifier was asked. The check then reads the entries again
        // through real file IO, which one Flush does not wait for, so the test waits for the check.
        await EndOfAsync(ViewModelOf(page).CheckAgainCommand);
        harness.Flush();

        Assert.Equal([Id], classification.Calls);
        Assert.Contains(SteamTitleDetailsViewModel.NeedsDock, ShellHarness.TextsIn(page));
        Assert.Empty(LaunchButtons(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task AHeadThatDoesNotClassifySaysSoAndOffersNoLaunchButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (harness, page) = await OpenAsync(Installed, classifies: false);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains(SteamTitleDetailsViewModel.NotClassifiedYet, texts);
        Assert.Equal([SteamTitleDetailsViewModel.DoesNotClassify], Reasons(page));
        Assert.Empty(LaunchButtons(page));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ATitleThatIsNotInstalledShowsNoLaunchBlock()
    {
        using var warnings = AvaloniaWarnings.Record();
        var (harness, page) = await OpenAsync(SteamSamples.Owned(Id, "Lantern Test App"));
        using var _ = harness;

        Assert.False(SteamPageKit.IsShown(page, "Launch"));
        Assert.Equal(["Install"], [.. page.GetVisualDescendantsOf<Button>().Where(button => button.IsEffectivelyVisible).Select(button => (string)button.Content!)]);
        Assert.Empty(warnings.Entries);
    }
}
