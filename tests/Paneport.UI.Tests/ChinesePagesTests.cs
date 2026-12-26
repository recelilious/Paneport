// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Paneport.Core.Diagnostics;
using Paneport.Core.Hosting;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Tests.Fakes;
using Paneport.Tests.Shared;
using Paneport.UI.Views;
using Xunit;

namespace Paneport.UI.Tests;

// Opens the pages that a player sees with Chinese texts, over sample data, and fails on a text that
// still holds two English words in a row, which is what a sentence that nobody put into the table
// looks like (docs/design/app-shell.md section 5.1). The developer mode's pages stay English and are not
// looked at here. A single word left in English passes that rule, so a shown text that is the English of
// a text in the table fails too.
public sealed partial class ChinesePagesTests
{
    // Names that the sample data and other products give, which a Chinese page shows as they are.
    private static readonly string[] s_data =
    [
        "Test App", "Test Tool", "Sample controller", "Sample Component", "Example Library", "Another Component",
        "Steam Guard", "Steam API",

        // What the sample notices say of their components.
        "Portions of this software are the work of the Cedar Sample authors.", "The Cedar text.", "Alder Sample", "Birch Sample", "Cedar Sample",
    ];

    // The English of each text without arguments that has another Chinese version.
    private static readonly HashSet<string> s_english = EnglishOfTheTable();

    // The name of a developer's page in the shell, which stays English; the native developer mode has a row of
    // the same name in both languages.
    private const string DeveloperSection = "Diagnostics";

    [AvaloniaFact]
    public async Task EveryPlayerPageSaysItsOwnSentencesInChinese()
    {
        using var chinese = EnglishTexts.Chinese();
        var findings = new SortedSet<string>(StringComparer.Ordinal);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var shown = new HashSet<string>(StringComparer.Ordinal);
        var renders = new PageRenders((name, root) =>
        {
            seen.Add(name);
            shown.UnionWith(Texts(root).SelectMany(text => text.Split('\n')));
            Look(name, root, findings);
        });

        await renders.RendersThePagesToPngFilesWhenAFolderIsNamed();
        await renders.RendersTheAboutAndLicensesPagesToPngFilesWhenAFolderIsNamed();
        await renders.RendersTheInputCheckPageToPngFilesWhenAFolderIsNamed();
        await renders.RendersTheSettingsGraphicsAndOverlayToPngFilesWhenAFolderIsNamed();

        Assert.True(seen.Count > 40, $"Only {seen.Count} states were looked at.");
        Assert.True(findings.Count == 0, "English on a Chinese page:\n" + string.Join('\n', findings));

        // The lines and messages that only one state shows were among them.
        string[] expected =
        [
            OverlayTexts.Interrupted(1), OverlayTexts.LimitOwnRate(60), OverlayTexts.LimitPreset(60), OverlayTexts.Now(OverlayTexts.NoFrames),
            OverlayTexts.MemoryNotRead, GraphicsTexts.RecordUnreadable, GraphicsTexts.SaveFailed, GraphicsTexts.FrameRateNotUsed(50),
            SettingsTexts.SaveFailed, SettingsTexts.SignOutFailed,
        ];
        Assert.Empty(expected.Except(shown));
    }

    // The pages of an imported program, the notices of the Library and the prompt after a session.
    [AvaloniaFact]
    public async Task TheImportPagesAndTheNoticesSayTheirOwnSentencesInChinese()
    {
        using var chinese = EnglishTexts.Chinese();
        var findings = new SortedSet<string>(StringComparer.Ordinal);

        using (var game = new GameFixture())
        {
            game.Workspace.InImport("Orchard Test App", "clean");
            using var harness = ShellHarness.Show(game.Fakes);
            harness.Click(Find<Button>(harness.View, "AddGame"));
            var import = harness.Page<ImportPage>();
            Look("import", harness.Window, findings);
            Press(Find<ItemsControl>(import, "Folders").GetVisualDescendants().OfType<Button>().Single());
            await WaitAsync(harness, () => Find<Control>(import, "Candidate").IsVisible);
            Look("import-candidate", harness.Window, findings);
            Press(Find<Button>(import, "ImportButton"));
            await WaitAsync(harness, () => Find<Button>(import, "OpenImported").IsVisible);
            Look("import-done", harness.Window, findings);

            Press(Find<Button>(import, "OpenImported"));
            await WaitAsync(harness, () => harness.Shell.CurrentPage is TitleDetailsViewModel { IsLoading: false });
            var page = harness.Page<TitleDetailsPage>();
            Look("imported-title", harness.Window, findings);
            Press(Find<Button>(page, "Remove"));
            harness.Settle();
            Look("imported-title-removal", harness.Window, findings);
            Press(Find<Button>(page, "KeepTitle"));

            Press(Find<Button>(page, "Declare"));
            await WaitAsync(harness, () => Find<Button>(page, "Launch").IsEffectivelyEnabled);
            Look("imported-title-declared", harness.Window, findings);
            Press(Find<Button>(page, "Launch"));
            await WaitAsync(harness, () => game.Controller.Phase == GameLaunchPhase.Running);
            game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.ProcessExited, 0xC0000005, 7, 0));
            game.Fakes.Host.Raise(new HostEventInfo(SessionEvents.SessionEnded, 0, 0, 0, LeftBehind: 1));
            game.Dispatcher.RunPending();
            harness.Settle();
            Assert.True(Find<Control>(harness.View, "Relaunch").IsVisible);
            Look("relaunch", harness.Window, findings);
        }

        using (var game = new GameFixture())
        {
            await GamePageTests.WriteCutOffSessionAsync(game);
            using var harness = ShellHarness.Show(game.Fakes);
            await harness.StartedAsync();
            Assert.True(Find<TextBlock>(harness.Page<LibraryPage>(), "SessionNotice").IsVisible);
            Look("session-notice", harness.Window, findings);
        }

        using (var game = new GameFixture())
        {
            var files = new FakeFileSystem();
            await files.WriteAllBytesAsync(
                Path.Combine("crash", CrashRecordStore.FileName), CrashRecordBytes.Build(), TestContext.Current.CancellationToken);
            game.Fakes.CrashRecords = await GamePageTests.LaunchAsync(files, game);
            using var harness = ShellHarness.Show(game.Fakes);
            await harness.StartedAsync();
            Assert.True(Find<TextBlock>(harness.Page<LibraryPage>(), "CrashNotice").IsVisible);
            Look("crash-notice", harness.Window, findings);
        }

        Assert.True(findings.Count == 0, "English on a Chinese page:\n" + string.Join('\n', findings));
    }

    private static T Find<T>(Control root, string name)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    // Runs a button's command; a button below the fold takes no mouse click.
    private static void Press(Button button) => button.Command!.Execute(button.CommandParameter);

    private static async Task WaitAsync(ShellHarness harness, Func<bool> done)
    {
        for (var attempt = 0; attempt < 500 && !done(); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            harness.Settle();
        }

        Assert.True(done(), "The page did not get there in time.");
    }

    private static void Look(string state, Visual root, SortedSet<string> findings)
    {
        foreach (var text in Texts(root))
        {
            var rest = s_data.Aggregate(text, static (left, name) => left.Replace(name, "|", StringComparison.Ordinal));
            if (EnglishWords().IsMatch(rest) || (s_english.Contains(text) && text != DeveloperSection))
            {
                findings.Add($"{state}: {text}");
            }
        }
    }

    // What a page shows or reads out: its text blocks, placeholders, tooltips and accessible names.
    private static IEnumerable<string> Texts(Visual root)
    {
        // The scroll bars' buttons have names of Avalonia's theme, which the app does not write.
        foreach (var control in root.GetVisualDescendants().OfType<Control>()
            .Where(control => control.IsEffectivelyVisible && control is not { TemplatedParent: ScrollBar }))
        {
            string?[] texts =
            [
                (control as TextBlock)?.Text,
                (control as TextBox)?.PlaceholderText,
                ToolTip.GetTip(control) as string,
                AutomationProperties.GetName(control),
                (control as ToggleSwitch)?.OnContent as string,
                (control as ToggleSwitch)?.OffContent as string,
            ];
            foreach (var text in texts)
            {
                if (!string.IsNullOrEmpty(text))
                {
                    yield return text;
                }
            }
        }
    }

    private static HashSet<string> EnglishOfTheTable()
    {
        var english = new HashSet<string>(StringComparer.Ordinal);
        foreach (var table in EnglishTexts.Tables())
        {
            var texts = table.GetProperties(BindingFlags.Public | BindingFlags.Static)
                .Where(property => property.PropertyType == typeof(string))
                .Select(property => (Func<string>)(() => (string)property.GetValue(null)!));
            foreach (var text in texts)
            {
                var said = UiLanguage.InEnglish(text);
                using var chinese = EnglishTexts.Chinese();
                if (text() != said)
                {
                    english.Add(said);
                }
            }
        }

        return english;
    }

    [GeneratedRegex(@"[A-Za-z]{1,}(?:['’][a-z]+)?[,:;]? +[A-Za-z]{2,}")]
    private static partial Regex EnglishWords();
}
