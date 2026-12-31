// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Paneport.Core.Compat;
using Paneport.Core.Launch;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// The title page of a Steam game while the launch flow is real (a Steam source in the game fixture):
// Play keeps its place, disabled, while a launch of the title runs, nothing else takes that place,
// and the reasons of a Dock title are listed one item each.
public sealed class SteamTitleLaunchFlowPageTests : IDisposable
{
    private const uint Id = SteamSamples.FirstId;

    private static readonly string s_bullet = ((char)0x2022).ToString();

    private readonly GameFixture _games = new(steamSource: true);
    private readonly SteamCompatFiles _files;

    public SteamTitleLaunchFlowPageTests()
    {
        _files = new SteamCompatFiles(_games.Workspace);
    }

    public void Dispose() => _games.Dispose();

    private static SteamTitle Installed => SteamSamples.Installed(Id, "Lantern Test App");

    private async Task<(ShellHarness Harness, SteamTitleDetailsPage Page)> OpenAsync(SteamTitle title)
    {
        var fakes = _games.Fakes;
        fakes.UseSteamLibrary = true;
        fakes.UseSteamClassification = true;
        fakes.Compat = _files.Database;
        SteamPageKit.SignIn(fakes);
        fakes.SteamLibrary.Publish(SteamSamples.State([title]));
        var harness = SteamPageKit.Show(fakes);
        await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, fakes.ToSteamLibraryServices()!, fakes.Log));
        return (harness, harness.Page<SteamTitleDetailsPage>());
    }

    private static string[] Reasons(SteamTitleDetailsPage page) =>
        [.. SteamPageKit.Named<ItemsControl>(page, "LaunchReasons").GetVisualDescendantsOf<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && text.Text != s_bullet)
            .Select(text => text.Text!)];

    [AvaloniaFact]
    public async Task PlayStaysShownButDisabledWhileTheTitleLaunchesAndNothingTakesItsPlace()
    {
        using var warnings = AvaloniaWarnings.Record();
        await _files.DirectAsync(Id);
        await _games.PrepareSteamDirectAsync(Id);
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;
        var play = SteamPageKit.Button(page, "Play");
        var remove = SteamPageKit.Button(page, "Remove");
        Assert.True(play.IsEffectivelyEnabled);
        Assert.True(remove.IsEffectivelyVisible);
        var playCentre = play.TranslatePoint(new Point(play.Bounds.Width / 2, play.Bounds.Height / 2), page)!.Value;
        var playTop = playCentre.Y - play.Bounds.Height / 2;

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _games.Prefixes.Gate = gate;
        SteamPageKit.Tap(harness, play);
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                harness.Flush();
                return _games.Controller.Phase == GameLaunchPhase.Preparing;
            },
            TimeSpan.FromSeconds(10)));
        harness.Settle();

        Assert.True(play.IsEffectivelyVisible);
        Assert.False(play.IsEffectivelyEnabled);
        Assert.Contains("Preparing the Windows files.", ShellHarness.TextsIn(page));

        // Remove is not offered while the game's files are in use, and the place where Play was holds no
        // button that a second tap could reach, nor does Play move up.
        Assert.False(SteamPageKit.IsShown(page, "Remove"));
        var after = play.TranslatePoint(new Point(play.Bounds.Width / 2, play.Bounds.Height / 2), page)!.Value;
        Assert.True(after.Y - play.Bounds.Height / 2 >= playTop - 0.5);
        foreach (var button in page.GetVisualDescendantsOf<Button>().Where(button => button != play && button.IsEffectivelyVisible && button.IsEffectivelyEnabled))
        {
            var origin = button.TranslatePoint(default, page)!.Value;
            var area = new Rect(origin, button.Bounds.Size);
            Assert.False(area.Contains(playCentre) && area.Contains(after), $"{button.Content} lies where Play was.");
        }

        gate.SetResult();
        Assert.True(SpinWait.SpinUntil(
            () =>
            {
                harness.Flush();
                return _games.Controller.Phase == GameLaunchPhase.Running;
            },
            TimeSpan.FromSeconds(10)));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task EveryReasonOfADockTitleIsOneItemOfItsOwn()
    {
        using var warnings = AvaloniaWarnings.Record();
        var finding = new Paneport.Core.Classification.ClassificationFinding(
            Paneport.Core.Classification.ClassificationMarker.SteamStub,
            Paneport.Core.Classification.ClassificationReason.UnreadableMainProgram,
            "Orchard.exe",
            false);
        _games.Fakes.SteamClassification.SetLatest(
            Id,
            new SteamScan(
                Id,
                "content",
                new Paneport.Core.Classification.ClassificationResult(
                    new DrmClassification { SteamApi = true, SteamStub = true },
                    [finding],
                    null)));
        _files.Bundled(Id, CegStatus.Unknown);
        await _files.DeviceAsync(Id, steamApi: true, steamStub: true, program: "Launcher.exe");
        var (harness, page) = await OpenAsync(Installed);
        using var _ = harness;

        Assert.Equal(
            [
                SteamLaunchDecision.TextOf(SteamLaunchReason.SteamApiFound),
                SteamLaunchDecision.TextOf(SteamLaunchReason.SteamStubNotRuledOut),
                SteamLaunchDecision.TextOf(SteamLaunchReason.CegUnknown),
                SteamLaunchDecision.TextOf(SteamLaunchReason.NoSteamFacts),
                SteamLaunchDecision.TextOf(SteamLaunchReason.OtherProgram),
            ],
            Reasons(page));
        Assert.Equal(5, page.GetVisualDescendantsOf<TextBlock>().Count(text => text.Text == s_bullet && text.IsEffectivelyVisible));
        Assert.False(SteamPageKit.IsShown(page, "Play"));
        Assert.Empty(warnings.Entries);
    }
}
