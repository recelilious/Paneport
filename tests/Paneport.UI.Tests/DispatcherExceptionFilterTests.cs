// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Logging;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Diagnostics;
using Paneport.Core.Logging;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.UI.Tests;

// S2.4.2: the dispatcher's filter records an unhandled exception of the UI thread and changes
// nothing else, and the entry points of docs/design/managed-exception-record.md section 2 that it
// does not see stay unseen: this pins why the native boundary is needed (section 3). Every case
// catches the exception where it surfaces, so that it never reaches a later test.
public sealed class DispatcherExceptionFilterTests
{
    private const string Folder = "/container/Library/Caches/Paneport";
    private const string RecordPath = Folder + "/managed-exception.json";

    private static readonly BuildStamp s_build = new("53c36ae", "0.1.0 (12)", "Debug", "CoreCLR", "JIT", "off", "static");

    [AvaloniaFact]
    public void AJobPostedToTheDispatcherIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();

        Dispatcher.UIThread.Post(() => Thrower.Throw());
        Assert.Throws<ProbeException>(() => Dispatcher.UIThread.RunJobs());

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void AnAsyncVoidEventHandlerThatThrowsAfterAnAwaitIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();
        var button = new Button();
        button.Click += OnClickAsync;

        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RunUntilThrown();

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void AnAsyncRelayCommandThatThrowsAfterAnAwaitIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();
        var command = new AsyncRelayCommand(async () =>
        {
            await Task.Yield();
            Thrower.Throw();
        });

        command.Execute(null);
        RunUntilThrown();

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void AMeasureOverrideThatThrowsInAQueuedLayoutPassIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();
        var control = new MeasureThrowingControl();
        using var shown = Show(control);
        control.Armed = true;

        control.InvalidateMeasure();
        RunUntilThrown(renderTicks: true);

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void ARenderThatThrowsOnTheUiThreadIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();
        var control = new RenderThrowingControl();
        using var shown = Show(control);
        control.Armed = true;

        control.InvalidateVisual();
        RunUntilThrown(renderTicks: true);

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void ATapWhoseRelayCommandThrowsIsRecordedAndStillEscapes()
    {
        using var probe = new Probe();
        var button = new Button
        {
            Content = "Throw",
            Command = new RelayCommand(() => Thrower.Throw()),
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top,
        };
        using var shown = Show(button);
        var middle = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), shown.Window)!.Value;

        shown.Window.MouseDown(middle, MouseButton.Left);
        Assert.Throws<ProbeException>(() => shown.Window.MouseUp(middle, MouseButton.Left));

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void ALayoutPassThatTheTopLevelsResizeRunsIsNotRecorded()
    {
        using var probe = new Probe();
        var control = new MeasureThrowingControl();
        using var shown = Show(control);
        control.Armed = true;

        // What the platform does when the window's size changes: it calls the top level's resize
        // handler, TopLevel.HandleResized, which runs the layout pass outside any dispatcher operation.
        control.InvalidateMeasure();
        Assert.Throws<ProbeException>(() => ResizeLikeThePlatform(shown.Window, new Size(300, 150)));

        Assert.Equal(0, probe.Records);
        Assert.Null(probe.Read());
    }

    [AvaloniaFact]
    public void ADirectUpdateLayoutOutsideAnyDispatcherOperationIsNotRecorded()
    {
        using var probe = new Probe();
        var control = new MeasureThrowingControl();
        using var shown = Show(control);
        control.Armed = true;

        control.InvalidateMeasure();
        Assert.Throws<ProbeException>(() => shown.Window.UpdateLayout());

        Assert.Equal(0, probe.Records);
    }

    [AvaloniaFact]
    public void ADirectUpdateLayoutInsideAPostedJobIsRecordedThroughTheJob()
    {
        using var probe = new Probe();
        var control = new MeasureThrowingControl();
        using var shown = Show(control);
        control.Armed = true;

        control.InvalidateMeasure();
        Dispatcher.UIThread.Post(() => shown.Window.UpdateLayout());
        RunUntilThrown();

        probe.AssertRecordedOnce();
    }

    [AvaloniaFact]
    public void AnExceptionThatTheFilterRecordedIsNotRecordedAgainAtTheNativeBoundary()
    {
        using var probe = new Probe();
        Dispatcher.UIThread.Post(() => Thrower.Throw());
        var exception = Assert.Throws<ProbeException>(() => Dispatcher.UIThread.RunJobs());

        // The native boundary passes the same object on its way to the abort.
        var recordedAgain = probe.Recorder.Record(exception, ManagedExceptionEntry.NativeBoundary);

        Assert.False(recordedAgain);
        probe.AssertRecordedOnce();
    }

    // The headless platform has no render thread of its own: it renders on the UI thread, in the
    // render timer's tick, so the visual's handler runs on the thread of the test. What the test
    // pins is what the design needs from the render row of section 2: Avalonia catches the
    // exception of a custom visual's handler itself, so it never reaches the dispatcher's filter,
    // and it leaves one line through the log forwarder, with its type only.
    [AvaloniaFact]
    public void ACustomVisualWhoseRenderThrowsIsNotRecordedAndLeavesOneLineInTheLog()
    {
        using var probe = new Probe();
        var previous = Logger.Sink;
        Logger.Sink = new AvaloniaLogForwarder(probe.Log);
        try
        {
            var host = new Border { Width = 100, Height = 50 };
            using var shown = Show(host);
            var handler = new ThrowingVisualHandler();
            var visual = ElementComposition.GetElementVisual(host)!.Compositor.CreateCustomVisual(handler);
            visual.Size = new Vector(100, 50);
            ElementComposition.SetElementChildVisual(host, visual);

            for (var tick = 0; tick < 20 && handler.Renders == 0; tick++)
            {
                AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(10);
            }

            Assert.True(handler.Renders > 0, "The custom visual was never rendered.");
            var line = Assert.Single(probe.Log.Lines, line => line.Source == "Avalonia Visual");
            Assert.Equal(LogLevel.Error, line.Level);
            Assert.Equal("Exception in ThrowingVisualHandler.OnRender ProbeException (ThrowingVisualHandler)", line.Message);
            Assert.Equal(0, probe.Records);
        }
        finally
        {
            Logger.Sink = previous;
        }
    }

    // What a timer tick that throws does: its exception stays with the operation that ran the
    // tick, so nothing reaches the filter. The test awaits, so that the dispatcher's own loop
    // runs the tick; RunJobs alone does not fire a timer.
    [AvaloniaFact]
    public async Task ADispatcherTimerTickThatThrowsIsNotRecorded()
    {
        using var probe = new Probe();
        var ticks = 0;
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(1), DispatcherPriority.Normal, (_, _) =>
        {
            ticks++;
            Thrower.Throw();
        });

        timer.Start();
        for (var round = 0; round < 200 && ticks == 0; round++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }

        timer.Stop();
        Assert.True(ticks > 0, "The timer never ticked.");
        Assert.Equal(0, probe.Records);
    }

    [AvaloniaFact]
    public void AnInvokeAsyncCallbackThatThrowsFaultsItsTaskAndIsNotRecorded()
    {
        using var probe = new Probe();

        var task = Dispatcher.UIThread.InvokeAsync(() => Thrower.Throw()).GetTask();
        Dispatcher.UIThread.RunJobs();

        Assert.True(task.IsFaulted);
        Assert.IsType<ProbeException>(task.Exception!.InnerException);
        Assert.Equal(0, probe.Records);
    }

    private static ShownWindow Show(Control content)
    {
        var window = new Window { Width = 200, Height = 100, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        return new ShownWindow(window);
    }

    private static async void OnClickAsync(object? sender, RoutedEventArgs e)
    {
        await Task.Yield();
        Thrower.Throw();
    }

    // Runs the dispatcher's jobs until one throws, as a job that a rethrow posts may need a
    // second round; the exception must be the probe's own.
    private static void RunUntilThrown(bool renderTicks = false)
    {
        for (var round = 0; round < 10; round++)
        {
            try
            {
                Dispatcher.UIThread.RunJobs();
                if (renderTicks)
                {
                    AvaloniaHeadlessPlatform.ForceRenderTimerTick();
                }
            }
            catch (ProbeException)
            {
                return;
            }
        }

        Assert.Fail("No job threw the probe's exception.");
    }

    // Calls what the platform calls when its window's size changes. The method is not public, so
    // this reads it by name; a rename in Avalonia fails the test loudly.
    private static void ResizeLikeThePlatform(Window window, Size size)
    {
        var resized = typeof(TopLevel).GetMethod("HandleResized", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("TopLevel has no HandleResized.");
        try
        {
            resized.Invoke(window, [size, WindowResizeReason.Unspecified]);
        }
        catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
        {
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
        }
    }

    // A window that closes when the test ends.
    private sealed class ShownWindow(Window window) : IDisposable
    {
        public Window Window { get; } = window;

        public void Dispose() => Window.Close();
    }

    // An exception that the probes throw, and the method that throws it: the record names it as
    // the first frame.
    private sealed class ProbeException : Exception;

    private static class Thrower
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static void Throw() => throw new ProbeException();
    }

    // A custom visual whose drawing throws; Renders counts the calls.
    private sealed class ThrowingVisualHandler : CompositionCustomVisualHandler
    {
        public int Renders { get; private set; }

        public override void OnRender(ImmediateDrawingContext drawingContext)
        {
            Renders++;
            Thrower.Throw();
        }
    }

    private sealed class MeasureThrowingControl : Control
    {
        public bool Armed { get; set; }

        protected override Size MeasureOverride(Size availableSize)
        {
            if (Armed)
            {
                Thrower.Throw();
            }

            return new Size(50, 20);
        }
    }

    private sealed class RenderThrowingControl : Control
    {
        public bool Armed { get; set; }

        protected override Size MeasureOverride(Size availableSize) => new(50, 20);

        public override void Render(DrawingContext context)
        {
            if (Armed)
            {
                Thrower.Throw();
            }

            base.Render(context);
        }
    }

    // The filter installed over a recorder with a fake file system, which the test reads back. The
    // recorder is created on the UI thread, so its thread reads "main".
    private sealed class Probe : IDisposable
    {
        private readonly FakeFileSystem _files = new();
        private readonly IDisposable _filter;

        public Probe()
        {
            Log = new RecordingLog();
            Recorder = new ManagedExceptionRecorder(Folder, _files, Log, s_build, new FakeTimeProvider());
            _filter = DispatcherExceptionFilter.Install(Dispatcher.UIThread, Recorder);
        }

        public RecordingLog Log { get; }

        public ManagedExceptionRecorder Recorder { get; }

        public int Records => _files.Replacements.Count;

        public ManagedExceptionRecord? Read()
        {
            var bytes = _files.Content(RecordPath);
            return bytes is null ? null : ManagedExceptionRecordFile.Parse(bytes).Record;
        }

        // The record of the one exception that was thrown: written once, through the dispatcher's
        // filter, from the main thread, with the throw site as the first frame.
        public void AssertRecordedOnce()
        {
            Assert.Equal(1, Records);
            var record = Assert.IsType<ManagedExceptionRecord>(Read());
            Assert.Equal(ManagedExceptionEntry.Dispatcher, record.Entry);
            Assert.True(record.OnMainThread);
            var exception = Assert.Single(record.Exceptions);
            Assert.Equal(ManagedExceptionRecordFile.TypeName(typeof(ProbeException)), exception.Type);
            Assert.Equal($"{ManagedExceptionRecordFile.TypeName(typeof(Thrower))}.{nameof(Thrower.Throw)}", exception.Frames[0]);
        }

        public void Dispose() => _filter.Dispose();
    }
}
