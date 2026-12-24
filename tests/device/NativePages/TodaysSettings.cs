// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.VisualTree;
using Paneport.Core.ViewModels;
using Paneport.UI.Views;

namespace Paneport.DeviceTest.NativePages;

// Today's Settings page, which Avalonia draws. The app carries no font with Chinese letters, so Avalonia looks for
// one of iOS's for them, and a letter that it finds in none shows as a box. The picture shows that only to
// somebody who looks at it, so the line that says that the page is ready gives the number of boxes too. No number
// fails the launch.
internal static class TodaysSettings
{
    // Where the Chinese letters and signs begin in Unicode, and a number among them that no letter has.
    private const char FirstLetter = '\u2E80';
    private const string NoLetter = "\u2FEF";

    // Opens the page once the shell is on the screen, and returns what it found out about the page's Chinese letters.
    public static async Task<string> OpenAsync()
    {
        var loaded = new TaskCompletionSource<MainView>();
        Control.LoadedEvent.AddClassHandler<MainView>((view, _) => loaded.TrySetResult(view));
        var view = await loaded.Task;
        var shell = view.DataContext as ShellViewModel
            ?? throw new InvalidOperationException("The shell's view has no shell.");
        await NativePageShow.UntilAsync(() => shell.StartCommand.ExecutionTask is { IsCompleted: true }, "The shell");
        await shell.OpenSectionCommand.ExecuteAsync(ShellSection.Settings);
        SettingsPage? page() => view.GetVisualDescendants().OfType<SettingsPage>().FirstOrDefault();
        await NativePageShow.UntilAsync(() => page() is { IsArrangeValid: true }, "The page");

        // The number of boxes says something only when the count sees one where there is one.
        using var planted = new TextLayout(NoLetter, Typeface.Default, 16, Brushes.Black);
        var sees = Count([planted]).Boxes == 1;
        var (letters, boxes, fonts) = Count(Layouts(page()!));
        return $"letters={letters} boxes={(sees ? $"{boxes}" : "unknown")} fonts={string.Join('+', fonts)}";
    }

    private static IEnumerable<TextLayout> Layouts(Visual view) => view.GetVisualDescendants()
        .OfType<TextBlock>()
        .Where(text => text.IsEffectivelyVisible)
        .Select(text => text.TextLayout);

    private static (int Letters, int Boxes, SortedSet<string> Fonts) Count(IEnumerable<TextLayout> layouts)
    {
        var (letters, boxes) = (0, 0);
        SortedSet<string> fonts = [];
        var runs = layouts.SelectMany(layout => layout.TextLines).SelectMany(line => line.TextRuns);
        foreach (var run in runs.OfType<ShapedTextRun>())
        {
            var inRun = run.Text.ToString().Count(letter => letter >= FirstLetter);
            if (inRun == 0)
            {
                continue;
            }

            // iOS's font of last resort has a box for every letter.
            var font = run.GlyphRun.GlyphTypeface.FamilyName;
            letters += inRun;
            boxes += font.Contains("LastResort", StringComparison.Ordinal)
                ? inRun
                : run.GlyphRun.GlyphInfos.Count(glyph => glyph.GlyphIndex == 0);
            fonts.Add(font);
        }

        return (letters, boxes, fonts);
    }
}
