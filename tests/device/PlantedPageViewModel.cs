// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.UI;

namespace Paneport.DeviceTest;

// The pages that eng/mac/walk-pages.sh plants to check that a broken page fails the simulator walk.
// A launch that asks for one opens only that page, and no menu lists it.
internal sealed class PlantedPageViewModel : PageViewModel
{
    private readonly string _plant;

    public PlantedPageViewModel(string plant, ILog log)
        : base(log)
    {
        _plant = plant;
    }

    public override string Header => $"Planted {_plant}";

    // The planted page, or for the plant creation-error a developer menu whose one entry cannot make
    // its page.
    public static PageViewModel Create(string plant, INavigator navigator, ILog log) => plant == "creation-error"
        ? new DeveloperMenuViewModel(
            navigator,
            [new DeveloperEntry($"Planted {plant}", "Throws.", () => throw new InvalidOperationException("Planted."))],
            log)
        : new PlantedPageViewModel(plant, log);

    // The planted page's view template, which the plant no-view leaves out.
    public static void Register(Application application, string plant)
    {
        if (plant != "no-view")
        {
            application.DataTemplates.Add(ViewTemplates.For<PlantedPageViewModel>(
                page => page._plant == "layout-throw" ? new ThrowingView() : new TextBlock { Text = page.Header }));
        }
    }

    protected override Task OnLoadAsync(CancellationToken cancellationToken)
    {
        switch (_plant)
        {
            case "load-error":
                throw new InvalidOperationException("Planted.");
            case "early-end":
                // With the exit status of success, which the walk's verdict must not trust.
                Environment.Exit(0);
                break;
            case "hang":
                Thread.Sleep(Timeout.Infinite);
                break;
            default:
                break;
        }

        return Task.CompletedTask;
    }

    // A view that throws when it is measured, as the Settings page did on the device (#42). Nothing
    // handles an exception of a layout pass, so it ends the app.
    private sealed class ThrowingView : Control
    {
        protected override Size MeasureOverride(Size availableSize) =>
            throw new InvalidOperationException("Planted.");
    }
}
