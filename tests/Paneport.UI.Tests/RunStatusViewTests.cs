// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Embedding;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.VisualTree;
using Paneport.Core.Jit;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.DeviceTest;
using Paneport.Tests.Fakes;
using Paneport.UI.Input;
using Xunit;

namespace Paneport.UI.Tests;

// S5.0.1: the status line over the running game (tests/device/RunStatusView.cs) on a phone 402
// points wide, in both turns, with the long text that a run with a finding and failed scans makes.
// The button must lie wholly inside the safe area and take the touch; the text and the plate
// around it must pass every touch to the game view.
public sealed class RunStatusViewTests
{
    private static readonly Thickness s_portraitSafe = new(0, 62, 0, 34);
    private static readonly Thickness s_landscapeSafe = new(62, 0, 62, 21);

    public static TheoryData<double, double, bool> Sizes() => new()
    {
        { 402, 874, false },
        { 874, 402, true },
    };

    [AvaloniaTheory]
    [MemberData(nameof(Sizes))]
    public async Task TheButtonLiesInsideTheSafeAreaAndTakesTheTouchAndTheTextAndPlatePassIt(double width, double height, bool landscape)
    {
        using var warnings = AvaloniaWarnings.Record();
        using var rig = await Rig.CreateAsync();
        var safe = landscape ? s_landscapeSafe : s_portraitSafe;
        using var root = rig.Show(width, height, safe);
        var button = rig.View.GetVisualDescendants().OfType<Button>().Single();
        var text = rig.View.GetVisualDescendants().OfType<TextBlock>().First(block => block.Text?.Contains("scans failed", StringComparison.Ordinal) == true);
        Assert.Contains("2 scans failed", text.Text, StringComparison.Ordinal);

        var area = new Rect(safe.Left, safe.Top, width - safe.Left - safe.Right, height - safe.Top - safe.Bottom);
        var buttonBox = Box(button, root);
        Assert.True(buttonBox.Width > 40 && buttonBox.Height > 10, $"{buttonBox}");
        Assert.True(area.Contains(buttonBox.TopLeft) && area.Contains(buttonBox.BottomRight - new Vector(0.01, 0.01)), $"{buttonBox} in {area}");

        // The text wraps in what the button leaves, so it is more than one line and ends before the button.
        var textBox = Box(text, root);
        Assert.True(textBox.Right <= buttonBox.Left + 0.01, $"{textBox} {buttonBox}");
        Assert.True(textBox.Height > text.FontSize * 2, $"{textBox}");

        var hit = root.InputHitTest(buttonBox.Center, enabledElementsOnly: false) as Visual;
        Assert.NotNull(hit);
        Assert.Same(button, hit.GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault());
        Assert.True(TouchPassThrough.Keeps(root, buttonBox.Center));

        // The middle of the text, and the plate's own margin at its left edge and above the text.
        var plate = Box((Visual)rig.View.Child!, root);
        Assert.False(TouchPassThrough.Keeps(root, textBox.Center));
        Assert.False(TouchPassThrough.Keeps(root, new Point(plate.X + 3, plate.Center.Y)));
        Assert.False(TouchPassThrough.Keeps(root, new Point(plate.Center.X, plate.Y + 1.5)));
        Assert.True(plate.Left >= area.Left && plate.Right <= area.Right && plate.Top >= area.Top, $"{plate} in {area}");
        Assert.Empty(warnings.Entries);
    }

    [AvaloniaFact]
    public async Task ThePlateTakesNoTouchOfItsOwnAndTheButtonEndsTheProgram()
    {
        using var rig = await Rig.CreateAsync();
        using var root = rig.Show(402, 874, s_portraitSafe);
        var button = rig.View.GetVisualDescendants().OfType<Button>().Single();
        Assert.Equal(rig.Status.EndProgramCommand, button.Command);
        Assert.False(button.Command!.CanExecute(null));
        Assert.True(button.IsHitTestVisible);
        Assert.All(
            rig.View.GetVisualDescendants().OfType<Border>(),
            border => Assert.False(border.IsHitTestVisible, "a border of the view takes touches"));
    }

    private static Rect Box(Visual visual, Visual root)
    {
        var origin = visual.TranslatePoint(new Point(0, 0), root);
        Assert.NotNull(origin);
        return new Rect(origin.Value, visual.Bounds.Size);
    }

    private sealed class NoNavigator : INavigator
    {
        public Task PushAsync(PageViewModel page, CancellationToken cancellationToken) => page.LoadAsync(cancellationToken);
    }

    // Scans of a fake scanner: one finding, two failures and a clean one, so that the line is long.
    private sealed class QueueScanner : IRegionScanner
    {
        private readonly Queue<Exception?> _failures = new([null, new IOException(), new IOException(), null]);

        public RegionScan Scan() => _failures.Dequeue() is { } failure
            ? throw failure
            : _failures.Count == 0
                ? new RegionScan(100, 0, [], 0, 0)
                : new RegionScan(121, 1, [new RegionRange(0x7f0000100000, 16384, "rwx", "rwx")], 0, 0);
    }

    private sealed class Rig : IDisposable
    {
        private readonly FakeServices _fakes = new();
        private readonly FakeUiDispatcher _dispatcher = new();
        private readonly RunWatch _watch;

        private Rig()
        {
            var clock = new DetachClock(_fakes.Jit, _fakes.Time);
            _watch = new RunWatch(new QueueScanner(), _fakes.Jit, clock, _fakes.Host, _fakes.Memory, _fakes.Time, _dispatcher, _fakes.Log);
            var console = new ConsoleViewModel(new FakeGuestSession(), _fakes.ToAppServices(), new NoNavigator(), _fakes.Time, _dispatcher);
            Status = new RunStatusViewModel(_watch, console);
            View = new RunStatusView(Status);
        }

        public RunStatusViewModel Status { get; }

        public RunStatusView View { get; }

        public static async Task<Rig> CreateAsync()
        {
            var rig = new Rig();

            // Four scans, one by one, so that each result is delivered in the order of its request.
            foreach (var text in new[] { "a", "b", "c", "d" })
            {
                rig._watch.NoteLifecycle(text);
                await rig._watch.WhenIdle();
            }

            rig._dispatcher.RunPending();
            return rig;
        }

        public EmbeddableControlRoot Show(double width, double height, Thickness safe)
        {
            View.SafeArea = safe;
            var host = new Grid
            {
                Width = width,
                Height = height,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
                Children = { View },
            };
            return EmbeddedRoot.Show(host, new Size(width, height));
        }

        public void Dispose()
        {
            Status.Dispose();
            _watch.Dispose();
        }
    }
}
