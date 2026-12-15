// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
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
        await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log));
        return (harness, harness.Page<SteamTitleDetailsPage>());
    }

    private static string[] LaunchButtons(SteamTitleDetailsPage page) =>
        [.. SteamPageKit.Named<WrapPanel>(page, "LaunchActions").GetVisualDescendantsOf<Button>()
            .Where(button => button.IsEffectivelyVisible)
            .Select(button => (string)button.Content!)];

    [AvaloniaFact]
    public async Task ADockTitleShowsTheDockTextAndItsReasonsAndNoLaunchButton()
    {
        using var warnings = AvaloniaWarnings.Record();
        await _files.DockAsync(Id);
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;

        var texts = ShellHarness.TextsIn(page);
        Assert.Contains(SteamTitleDetailsViewModel.NeedsDock, texts);
        var reasons = SteamPageKit.Named<TextBlock>(page, "LaunchReasons").Text;
        Assert.Contains(SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound), reasons, StringComparison.Ordinal);
        Assert.Contains(SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown), reasons, StringComparison.Ordinal);
        Assert.DoesNotContain(SteamLaunchDecision.TextOf(SteamLaunchReason.NeedsDockPath), reasons, StringComparison.Ordinal);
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
        Assert.Equal(["Play"], LaunchButtons(page));
        Assert.True(SteamPageKit.Button(page, "Play").Bounds.Height >= 44);

        SteamPageKit.Tap(harness, SteamPageKit.Button(page, "Play"));
        harness.Flush();

        // The launch flow of this fixture has no Steam launch source, so it refuses, and the page says so.
        Assert.Equal(TitleId.Steam(Id), _games.Controller.Title);
        Assert.Equal(GameLaunchPhase.Refused, _games.Controller.Phase);
        Assert.Contains("This build of Paneport cannot start Steam games.", ShellHarness.TextsIn(page));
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
        Assert.Equal(SteamTitleDetailsViewModel.DoesNotClassify, SteamPageKit.Named<TextBlock>(page, "LaunchReasons").Text);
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
