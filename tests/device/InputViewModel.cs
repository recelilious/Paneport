// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.Input;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.Interop;
using Paneport.IOS;

namespace Paneport.DeviceTest;

// The Input page of the developer menu (docs/design/input.md section 11): while it is shown, the host's
// stand-in for the Wine fork's input driver takes the key, mouse and touch events, the capture and the
// app's router are on, and ten times a second the page shows each gamepad slot as the host holds it and
// the last events that the host gave back, with the count of dropped ones. Leaving the page undoes all
// of it. While a game shows or a Windows session is active the page says so and does nothing, since
// the host's test consumer refuses then. Nothing here throws out of the page's callbacks. The page lives
// on the UI thread. Not yet verified on device.
internal sealed partial class InputViewModel : PageViewModel
{
    private const string LogSource = "InputPage";

    // More than the queue takes between two refreshes of a mouse that moves fast; the rest waits for the next.
    private const int ReadBatch = 128;

    private static readonly TimeSpan s_refreshInterval = TimeSpan.FromMilliseconds(100);

    private readonly DeviceGameInput _input;
    private readonly InputEventLog _events = new();
    private readonly (uint Packet, InputEvent State)[] _slots = new (uint, InputEvent)[PlayerSlots.Count];
    private readonly HostInputEvent[] _read = new HostInputEvent[ReadBatch];
    private IDisposable? _timer;
    private IDisposable? _lease;
    private bool _consuming;
    private bool _routerOn;
    private bool _showedOnScreenGamepad;

    public InputViewModel(DeviceGameInput input, ILog log)
        : base(log)
    {
        _input = input;
    }

    public override string Header => "Input";

    public static string Description =>
        "Shows what the host receives while this page is open: each of the four gamepad slots with its packet "
            + "number, buttons, triggers and sticks, and the last 12 key and mouse events. Connect a "
            + "controller, a keyboard or a mouse, press and move things, and compare. The dropped count must "
            + "stay 0. Touches on this page are not shown.";

    [ObservableProperty]
    public partial string Text { get; private set; } = "Open this page to start.";

    protected override void OnShown() => Start();

    protected override void OnHidden() => Stop();

    private static InputEvent ToEvent(in HostInputEvent value) => new()
    {
        Kind = (InputEventKind)value.Kind,
        Id = value.Id,
        Code = value.Code,
        State = value.State,
        X = value.X,
        Y = value.Y,
        RightX = value.RightX,
        RightY = value.RightY,
        LeftTrigger = value.LeftTrigger,
        RightTrigger = value.RightTrigger,
    };

    private void Start()
    {
        Stop();
        _events.Clear();
        if (_input.IsStarted)
        {
            Text = InputText.Busy;
            return;
        }

        try
        {
            HostTestExports.ConsumeInput(true);
            _consuming = true;
        }
        catch (HostException exception) when (exception.Status == HostStatus.Busy)
        {
            Text = InputText.Busy;
            return;
        }
        catch (Exception exception)
        {
            Text = InputText.Unavailable(exception.GetType().Name);
            Log.Write(LogLevel.Warning, LogSource, $"Taking the host's input failed with {exception.GetType().Name}.");
            return;
        }

        try
        {
            // The on-screen gamepad would take slot 0 with no controller, which the page must not show.
            _showedOnScreenGamepad = _input.Router.ShowsOnScreenGamepad;
            _routerOn = true;
            _input.Router.ShowsOnScreenGamepad = false;
            _lease = _input.Capture.Enable(forGame: false);
            _input.Router.IsActive = true;
            Text = "Waiting for the first reading.";
            _timer = DispatcherTimer.Run(Refresh, s_refreshInterval);
        }
        catch (Exception exception)
        {
            Text = InputText.Unavailable(exception.GetType().Name);
            Log.Write(LogLevel.Warning, LogSource, $"Starting the capture failed with {exception.GetType().Name}.");
            Stop();
        }
    }

    // Undoes everything that Start did, each step on its own, and does nothing when Start did nothing.
    private void Stop()
    {
        _timer?.Dispose();
        _timer = null;
        TryStep("Stopping the capture", () =>
        {
            _lease?.Dispose();
            _lease = null;
        });
        TryStep("Stopping the router", () =>
        {
            if (_routerOn)
            {
                _routerOn = false;
                _input.Router.IsActive = false;
                _input.Router.ShowsOnScreenGamepad = _showedOnScreenGamepad;
            }
        });
        TryStep("Releasing the host's consumer", () =>
        {
            if (_consuming)
            {
                _consuming = false;
                HostTestExports.ConsumeInput(false);
            }
        });
    }

    private void TryStep(string what, Action step)
    {
        try
        {
            step();
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, LogSource, $"{what} failed with {exception.GetType().Name}.");
        }
    }

    private bool Refresh()
    {
        try
        {
            for (var slot = 0; slot < _slots.Length; slot++)
            {
                var (packet, state) = HostTestExports.ReadGamepad((uint)slot);
                _slots[slot] = (packet, ToEvent(in state));
            }

            var (count, lost) = HostTestExports.ReadInput(_read);
            for (var index = 0; index < count; index++)
            {
                _events.Add(ToEvent(in _read[index]));
            }

            _events.AddDropped(lost);
            var capture = _input.Capture;
            Text = InputText.Page(InputText.Sources(capture.ControllerCount, capture.HasKeyboard, capture.MouseCount), _slots, _events);
            return true;
        }
        catch (HostException exception) when (exception.Status == HostStatus.Busy)
        {
            Text = InputText.Busy;
            return false;
        }
        catch (Exception exception)
        {
            Text = InputText.Failed(exception.GetType().Name);
            Log.Write(LogLevel.Warning, LogSource, $"Reading the host's input failed with {exception.GetType().Name}.");
            return false;
        }
    }
}
