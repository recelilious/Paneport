// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using Paneport.Core.Input;

namespace Paneport.Desktop.Fakes;

// What the Input check page reads on the desktop: one made-up controller that turns its sticks, fills a
// trigger and presses one button after the other, so that the page can be worked on without a device. It
// goes through the app's own router. The computer's controllers, keyboard and mouse are not read.
internal sealed class SampleInputCheck : IInputCheckSource
{
    private static readonly TimeSpan s_step = TimeSpan.FromMilliseconds(33);

    // Nothing but the reading ever changes here.
    public event EventHandler? Changed
    {
        add { }
        remove { }
    }

    public InputCheckAccess Access => InputCheckAccess.Free;

    public bool HasKeyboard => false;

    public bool HasMouse => false;

    public Task PrepareAsync() => Task.CompletedTask;

    public IDisposable Start(IInputSink sink) => new Reading(sink);

    public string? ControllerName(int slot) => "Sample controller";

    public void Post(Action action) => Dispatcher.UIThread.Post(action);

    public IDisposable RunLater(TimeSpan delay, Action action) => DispatcherTimer.RunOnce(action, delay);

    private sealed class Reading : IDisposable
    {
        private readonly object _pad = new();
        private readonly GameInputRouter _router;
        private readonly IDisposable _timer;
        private int _count;

        public Reading(IInputSink sink)
        {
            _router = new GameInputRouter(sink, TimeProvider.System, (delay, action) => DispatcherTimer.RunOnce(action, delay))
            {
                ShowsOnScreenGamepad = false,
            };
            _router.Connected(_pad);
            _router.IsActive = true;
            _timer = DispatcherTimer.Run(Step, s_step);
        }

        public void Dispose()
        {
            _timer.Dispose();
            _router.IsActive = false;
        }

        private bool Step()
        {
            var turn = _count * 0.08f;
            var button = _count / 15 % 6;
            _count++;
            _router.Update(_pad, PadMapping.ToState(new PadReading
            {
                LeftX = MathF.Cos(turn),
                LeftY = MathF.Sin(turn),
                RightX = MathF.Cos(-turn) / 2,
                RightY = MathF.Sin(-turn) / 2,
                RightTrigger = (1 + MathF.Sin(turn)) / 2,
                A = button == 0,
                B = button == 1,
                X = button == 2,
                Y = button == 3,
                DPadUp = button == 4,
                LeftShoulder = button == 5,
            }));
            return true;
        }
    }
}
