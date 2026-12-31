// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.DeviceTest.NativePages;

// The page of a game that may be tried without Steam (docs/design/start-without-steam.md section
// 6): Start asks first, a cancel leaves all as it was, and the switch turns on through the same
// question and off without one.
internal sealed partial class NativePageWalk
{
    public async Task RunWithoutSteamAsync()
    {
        await UntilAsync(ShelfDiffers, "The shelf");

        // Start on the shelf opens the page, which asks.
        TapButton(ShelfAction.Start, SampleTitles.Triable);
        await UntilAsync(
            () => PagesDiffer(2) ?? (TitlePage().Header == SampleTitles.Triable ? null : "another page opened"),
            "The page after a start on the shelf");
        await AnswerAsync(TitlePage(), yes: false);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page of a game that may be tried");
        Start();
        await AnswerAsync(TitlePage(), yes: false);
        await UntilAsync(() => ChoiceDiffers(on: false), "The page after a start that was cancelled");

        foreach (var yes in (bool[])[false, true])
        {
            SwitchTo(true);
            await AnswerAsync(TitlePage(), yes);
            await UntilAsync(() => ChoiceDiffers(on: yes), $"The switch after the answer {(yes ? "yes" : "no")}");
        }

        SwitchTo(false);
        await UntilAsync(
            () => TitlePage().Question is not null ? "it asks" : ChoiceDiffers(on: false), "The switch turned off");
        Navigation().PopViewController(true);
        await UntilAsync(() => PagesDiffer(1) ?? StripDiffers(true) ?? ShelfDiffers(), "The shelf after the way back");
        if (_differences > 0)
        {
            throw Differs();
        }
    }

    // The page offers Start, the switch and the view model agree, and nothing has begun.
    private string? ChoiceDiffers(bool on) =>
        PagesDiffer(2) ?? SheetIsLeft()
        ?? (Launches.Phase != GameLaunchPhase.Idle ? $"the launch is at {Launches.Phase}"
            : TitlePage() is not { Action: TitleAction.Start, CanAct: true } ? "the page offers no start"
            : !TitlePage().OffersSwitch ? "the page has no switch"
            : TitlePage().IsSwitchOn != on ? "the view model says otherwise"
            : Switch().On != on ? "the switch shows otherwise"

            // SwitchTo sends its event also to a switch that the player cannot touch.
            : !Switch().Enabled ? "the switch cannot be touched"
            : Switch().AccessibilityLabel != TitlePage().SwitchText ? "the switch has another label"
            : TitleDiffers());
}
