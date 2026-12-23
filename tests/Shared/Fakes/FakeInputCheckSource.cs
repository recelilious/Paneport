// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Tests.Fakes;

// The source of the Input check page with the real router between it and the page, as on the device:
// what a test plugs in and presses goes through the slots, the mapping and the releases of the app. The
// answer of the system, the UI thread's queue and the timer wait for the test.
internal sealed class FakeInputCheckSource : IInputCheckSource
{
    private readonly Dictionary<object, string?> _names = [];
    private readonly List<object> _pads = [];
    private readonly Queue<Action> _posts = new();
    private TaskCompletionSource _answer = new();
    private GameInputRouter? _router;
    private Action? _timer;
    private bool _hasKeyboard;
    private bool _hasMouse;

    public event EventHandler? Changed;

    public InputCheckAccess Access { get; private set; }

    public bool HasKeyboard => _router is not null && _hasKeyboard;

    public bool HasMouse => _router is not null && _hasMouse;

    // The router of the reading that runs, which a test feeds as the capture does.
    public GameInputRouter Router => _router ?? throw new InvalidOperationException("Nothing reads.");

    public bool IsRead => _router is not null;

    public int Starts { get; private set; }

    public int Questions { get; private set; }

    public Exception? StartFailure { get; set; }

    public int Listeners => Changed?.GetInvocationList().Length ?? 0;

    public Task PrepareAsync()
    {
        if (Questions == 0 || _answer.Task.IsCompleted)
        {
            Questions++;
            _answer = new TaskCompletionSource();
        }

        return _answer.Task;
    }

    public IDisposable Start(IInputSink sink)
    {
        if (Access != InputCheckAccess.Free || _router is not null)
        {
            throw new InvalidOperationException("The input is not free.");
        }

        if (StartFailure is { } failure)
        {
            throw failure;
        }

        Starts++;
        var router = new GameInputRouter(sink, TimeProvider.System, (_, _) => new Nothing()) { ShowsOnScreenGamepad = false };
        _router = router;
        foreach (var pad in _pads)
        {
            router.Connected(pad);
        }

        router.IsActive = true;
        return new Reading(this, router);
    }

    public string? ControllerName(int slot) => _router?.ControllerAt(slot) is { } key ? _names[key] : null;

    public void Post(Action action) => _posts.Enqueue(action);

    public IDisposable RunLater(TimeSpan delay, Action action)
    {
        _timer = action;
        return new Nothing();
    }

    // The system answers and the UI thread runs what waits.
    public void Answer()
    {
        _answer.TrySetResult();
        while (_posts.TryDequeue(out var action))
        {
            action();
        }
    }

    public void FireTimer() => _timer?.Invoke();

    public object PlugIn(string? name)
    {
        var pad = new object();
        _names[pad] = name;
        _pads.Add(pad);
        _router?.Connected(pad);
        return pad;
    }

    public void Unplug(object pad)
    {
        _pads.Remove(pad);
        _router?.Disconnected(pad);
    }

    public void Press(object pad, PadReading reading) => Router.Update(pad, PadMapping.ToState(reading));

    public void Connect(bool keyboard, bool mouse)
    {
        _hasKeyboard = keyboard;
        _hasMouse = mouse;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // As the device's source does: the reading ends first, and then the page hears of it.
    public void SetAccess(InputCheckAccess access)
    {
        Access = access;
        if (access != InputCheckAccess.Free)
        {
            Stop(_router);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Stop(GameInputRouter? router)
    {
        if (router is not null && ReferenceEquals(router, _router))
        {
            router.IsActive = false;
            _router = null;
        }
    }

    private sealed class Reading(FakeInputCheckSource owner, GameInputRouter router) : IDisposable
    {
        public void Dispose() => owner.Stop(router);
    }

    private sealed class Nothing : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
