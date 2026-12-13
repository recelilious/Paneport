// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Paneport.Core.Library;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// S7.1.7 and S7.1.8: every new page has its view in the application's templates, and shows in the
// light and in the dark theme, on a phone upright and on its side, with every text visible, readable
// against the page's background, and inside the width of the window.
public sealed class SteamPageThemeTests
{
    private const uint Id = SteamSamples.FirstId;

    public enum PageKind
    {
        LibrarySignedOut,
        LibraryWithTitles,
        TitleNotInstalled,
        TitlePausedWithQuestion,
        TitleFailed,
        TitleUpdatePending,
        Downloads,
        SignInForm,
        SignInError,
        SettingsSignedIn,
        SettingsSignOutQuestion,
    }

    [AvaloniaFact]
    public void EveryNewPageViewModelHasItsView()
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes();
        using var harness = SteamPageKit.Show(fakes);
        var services = fakes.ToSteamLibraryServices()!;
        PageViewModel[] pages =
        [
            new SteamTitleDetailsViewModel(Id, "Lantern Test App", services, fakes.Log),
            new DownloadsViewModel(services, harness.Shell, fakes.Log),
            new SignInViewModel(fakes.Steam, fakes.Dispatcher, harness.Shell, fakes.Log),
        ];
        Type[] views = [typeof(SteamTitleDetailsPage), typeof(DownloadsPage), typeof(SignInPage)];

        var templates = Application.Current!.DataTemplates;
        Assert.Equal(views, pages.Select(page => templates.Single(template => template.Match(page)).Build(page)?.GetType()));
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaTheory]
    [MemberData(nameof(Cases))]
    public async Task EveryPageIsReadableInBothThemesAndBothOrientations(PageKind kind, bool dark, bool landscape)
    {
        using var warnings = AvaloniaWarnings.Record();
        var fakes = SteamPageKit.Fakes(signedIn: kind is PageKind.SettingsSignedIn or PageKind.SettingsSignOutQuestion or PageKind.Downloads or PageKind.LibraryWithTitles);
        using var harness = landscape
            ? SteamPageKit.Show(fakes, SteamPageKit.PhoneHeight, SteamPageKit.PhoneWidth)
            : SteamPageKit.Show(fakes);
        harness.Window.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        harness.Settle();

        var page = await OpenAsync(kind, harness, fakes);

        Assert.Equal(dark ? ThemeVariant.Dark : ThemeVariant.Light, harness.Window.ActualThemeVariant);
        var background = ((ISolidColorBrush)harness.Window.Background!).Color;
        // A box's placeholder is the theme's own dim text, and the locale box is the Settings page's own.
        var texts = page.GetVisualDescendants().OfType<TextBlock>()
            .Where(text => text.IsEffectivelyVisible && !string.IsNullOrEmpty(text.Text) && !text.GetVisualAncestors().Any(ancestor => ancestor is TextBox or ComboBox))
            .ToList();
        Assert.NotEmpty(texts);
        foreach (var text in texts)
        {
            Assert.True(text.Bounds.Width > 0 && text.Bounds.Height > 0, $"'{text.Text}' has no size.");
            var origin = text.TranslatePoint(default, harness.Window)!.Value;
            Assert.True(origin.X >= 0 && origin.X + text.Bounds.Width <= harness.Window.Bounds.Width + 0.5, $"'{text.Text}' leaves the window.");
            var ratio = Contrast(text, background);
            Assert.True(ratio >= 4.5, $"'{text.Text}' has a contrast of {ratio:0.0} to 1.");
        }

        Assert.Empty(warnings.Entries);
    }

    public static TheoryData<PageKind, bool, bool> Cases()
    {
        var data = new TheoryData<PageKind, bool, bool>();
        foreach (var kind in Enum.GetValues<PageKind>())
        {
            foreach (var dark in new[] { false, true })
            {
                data.Add(kind, dark, false);
                if (kind is PageKind.LibraryWithTitles or PageKind.Downloads)
                {
                    data.Add(kind, dark, true);
                }
            }
        }

        return data;
    }

    private static async Task<Control> OpenAsync(PageKind kind, ShellHarness harness, FakeServices fakes)
    {
        var title = SteamSamples.Owned(Id, "Lantern Test App", size: 12_400_000_000);
        var services = fakes.ToSteamLibraryServices()!;
        switch (kind)
        {
            case PageKind.LibrarySignedOut:
                return harness.Page<LibraryPage>();
            case PageKind.LibraryWithTitles:
                fakes.SteamLibrary.Publish(SteamSamples.State(
                    [SteamSamples.WithState(title, InstallState.Downloading(0.42)), SteamSamples.Installed(Id + 1, "Harbor Test App"), SteamSamples.Owned(Id + 2, "Quill Test App")],
                    SteamSamples.Download(Id, title.Name, InstallStatus.Downloading, 0.42)));
                harness.Flush();
                return harness.Page<LibraryPage>();
            case PageKind.TitleNotInstalled:
                fakes.SteamLibrary.Publish(SteamSamples.State([title]));
                await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, services, fakes.Log));
                return harness.Page<SteamTitleDetailsPage>();
            case PageKind.TitlePausedWithQuestion:
                fakes.SteamLibrary.Publish(SteamSamples.State([SteamSamples.WithState(title, InstallState.Paused(0.4))], SteamSamples.Download(Id, title.Name, InstallStatus.Paused, 0.4)));
                var paused = new SteamTitleDetailsViewModel(Id, title.Name, services, fakes.Log);
                await SteamPageKit.PushAsync(harness, paused);
                await paused.AskCancelCommand.ExecuteAsync(null);
                harness.Flush();
                return harness.Page<SteamTitleDetailsPage>();
            case PageKind.TitleFailed:
                fakes.SteamLibrary.Publish(SteamSamples.State(
                    [SteamSamples.WithState(title, InstallState.Failed(0.4))],
                    SteamSamples.Download(Id, title.Name, InstallStatus.Failed, 0.4) with { Note = "Steam's servers sent damaged data." }));
                await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, services, fakes.Log));
                return harness.Page<SteamTitleDetailsPage>();
            case PageKind.TitleUpdatePending:
                fakes.SteamLibrary.Publish(SteamSamples.State([SteamSamples.WithState(SteamSamples.Installed(Id, title.Name), InstallState.UpdatePending) with { IsUpdatePending = true }]));
                await SteamPageKit.PushAsync(harness, new SteamTitleDetailsViewModel(Id, title.Name, services, fakes.Log));
                return harness.Page<SteamTitleDetailsPage>();
            case PageKind.Downloads:
                fakes.SteamLibrary.Publish(SteamSamples.State(
                    [],
                    SteamSamples.Download(Id, "Lantern Test App", InstallStatus.Downloading, 0.4),
                    SteamSamples.Download(Id + 1, "Harbor Test App", InstallStatus.Paused, 0.2),
                    SteamSamples.Download(Id + 2, "Quill Test App", InstallStatus.Failed, 0.1) with { Note = "Steam's servers sent damaged data." }) with
                {
                    HoldReason = "A game is running.",
                    RunsInBackground = false,
                });
                await SteamPageKit.PushAsync(harness, new DownloadsViewModel(services, harness.Shell, fakes.Log));
                return harness.Page<DownloadsPage>();
            case PageKind.SignInForm:
            case PageKind.SignInError:
                await SteamPageKit.PushAsync(harness, new SignInViewModel(fakes.Steam, fakes.Dispatcher, harness.Shell, fakes.Log));
                var form = harness.Page<SignInPage>();
                if (kind == PageKind.SignInError)
                {
                    harness.Click(SteamPageKit.Button(form, "SignIn"));
                }

                return form;
            default:
                harness.OpenSection(ShellSection.Settings);
                var settings = harness.Page<SettingsPage>();
                if (kind == PageKind.SettingsSignOutQuestion)
                {
                    harness.Click(SteamPageKit.Button(settings, "SignOutOfSteam"));
                }

                return settings;
        }
    }

    // The contrast ratio of WCAG 2: a text over the background, with the text's own alpha and the
    // opacity of its parents blended in.
    private static double Contrast(TextBlock text, Color background)
    {
        var foreground = text.Foreground is ISolidColorBrush brush ? brush.Color : Colors.Black;
        var opacity = foreground.A / 255.0;
        for (Visual? visual = text; visual is not null; visual = visual.GetVisualParent())
        {
            opacity *= visual.Opacity;
        }

        var blended = Color.FromRgb(
            (byte)Math.Round((foreground.R * opacity) + (background.R * (1 - opacity))),
            (byte)Math.Round((foreground.G * opacity) + (background.G * (1 - opacity))),
            (byte)Math.Round((foreground.B * opacity) + (background.B * (1 - opacity))));
        var first = Luminance(blended);
        var second = Luminance(background);
        return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
    }

    private static double Luminance(Color color)
    {
        static double linear(byte value)
        {
            var scaled = value / 255.0;
            return scaled <= 0.03928 ? scaled / 12.92 : Math.Pow((scaled + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * linear(color.R)) + (0.7152 * linear(color.G)) + (0.0722 * linear(color.B));
    }
}
