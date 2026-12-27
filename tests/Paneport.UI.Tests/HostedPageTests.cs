// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S8.5.4: a page without the shell around it, as the iOS head puts it into its native frame.
public sealed class HostedPageTests
{
    [AvaloniaFact]
    public async Task APageSaysThatItLoadsAndThenShowsItsView()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = new FakeServices();
        var gate = fakes.Settings.LoadGate = new TaskCompletionSource();
        var page = Settings(fakes);
        var (window, view) = Show(page);

        var load = page.LoadAsync(CancellationToken.None);
        Settle(window);
        Assert.True(view.FindControl<ProgressBar>("Loading")!.IsEffectivelyVisible);

        gate.SetResult();
        await load;
        Settle(window);
        Assert.False(view.FindControl<ProgressBar>("Loading")!.IsEffectivelyVisible);
        Assert.False(view.FindControl<TextBlock>("LoadError")!.IsEffectivelyVisible);
        var shown = view.GetVisualDescendants().OfType<SettingsPage>().Single();
        Assert.Same(page, shown.DataContext);
        Assert.NotEmpty(ShellHarness.TextsIn(shown));
        window.Close();
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task APageThatCannotLoadSaysSo()
    {
        var fakes = new FakeServices();
        fakes.Settings.LoadGate = new TaskCompletionSource();
        fakes.Settings.LoadGate.SetException(new IOException("Made up."));
        var page = Settings(fakes);
        var (window, view) = Show(page);

        await page.LoadAsync(CancellationToken.None);
        Settle(window);

        var error = view.FindControl<TextBlock>("LoadError")!;
        Assert.True(error.IsEffectivelyVisible);
        Assert.Equal(page.LoadError, error.Text);
        window.Close();
    }

    private static SettingsViewModel Settings(FakeServices fakes)
    {
        var services = fakes.ToAppServices();
        return new SettingsViewModel(
            services.Settings,
            services.UserDefaults,
            services.Steam,
            services.Jit,
            services.Diagnostics,
            new ShellViewModel(services),
            services.Log);
    }

    // As wide as a phone, and as high as what its bars leave free.
    private static (Window Window, HostedPage View) Show(PageViewModel page)
    {
        var view = new HostedPage { DataContext = page };
        var window = new Window { Width = 390, Height = 660, Content = view };
        window.Show();
        Settle(window);
        return (window, view);
    }

    private static void Settle(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
