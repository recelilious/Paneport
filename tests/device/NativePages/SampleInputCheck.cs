// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Foundation;
using Paneport.Core.Input;

namespace Paneport.DeviceTest.NativePages;

// What the input check reads in the pictures and in the walk: a made-up controller, a keyboard and a mouse, all at
// rest until something is sent. The computer's own devices are not read.
internal sealed class SampleInputCheck : IInputCheckSource
{
    private IInputSink? _sink;

    public event EventHandler? Changed;

    public InputCheckAccess Access { get; private set; } = InputCheckAccess.Free;

    public bool HasKeyboard => _sink is not null;

    public bool HasMouse => _sink is not null;

    public Task PrepareAsync() => Task.CompletedTask;

    public IDisposable Start(IInputSink sink)
    {
        _sink = sink;
        Send(InputEvent.Gamepad(0, PadState.Neutral));
        return new Reading(this);
    }

    public string? ControllerName(int slot) => "Sample controller";

    public void Post(Action action) => DispatchQueue.MainQueue.DispatchAsync(action);

    public IDisposable RunLater(TimeSpan delay, Action action) => new Later(delay, action);

    public void Send(params ReadOnlySpan<InputEvent> events) => _sink?.Submit(events);

    // As when a game takes the devices, or gives them back.
    public void Give(InputCheckAccess access)
    {
        Access = access;
        _sink = access == InputCheckAccess.Free ? _sink : null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Reading(SampleInputCheck owner) : IDisposable
    {
        public void Dispose() => owner._sink = null;
    }

    private sealed class Later(TimeSpan delay, Action action) : IDisposable
    {
        private readonly NSTimer _timer = NSTimer.CreateScheduledTimer(delay, _ => action());

        public void Dispose() => _timer.Invalidate();
    }
}
