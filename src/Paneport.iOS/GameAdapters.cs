// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using Foundation;
using Metal;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Paneport.Core.Heat;
using Paneport.Core.Hosting;
using Paneport.Core.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Storage;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using Paneport.Interop;
using Paneport.IOS.Pages;
using Paneport.UI.Views;
using UIKit;
using UniformTypeIdentifiers;

namespace Paneport.IOS;

// The device's side of stage M6.5 (docs/design/session-flow.md): the host's session calls, the game
// screen, the present times, the thread times, the graphics memory, the end of the app, the
// document picker, the background time of a copy, the share sheet and the free space. Not yet
// verified on device.

// The session of a game over Paneport.Interop, with the bundle's runtime folder wine/.
internal sealed class DeviceGameSession : IGameSession
{
    // The session and process groups are in interface 1.4 (paneport/session.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 4);

    // The host paces the presents since interface 1.19 (paneport/frames.h).
    private static readonly HostAbiVersion s_capAddedIn = new(1, 19);

    // The host ends a session without blocking the caller since interface 1.23.
    private static readonly HostAbiVersion s_beginStopAddedIn = new(1, 23);

    // The exit code of a game that the user quits, which the launch flow also names.
    private const uint TerminatedExitCode = GameSessionController.QuitExitCode;

    private readonly string _runtimeFolder;
    private readonly GameAudioSession _audio;
    private readonly bool _hasRuntime;

    public DeviceGameSession(string bundleFolder, GameAudioSession audio)
    {
        _audio = audio;
        _runtimeFolder = Path.Combine(bundleFolder, "wine");
        _hasRuntime = Directory.Exists(Path.Combine(_runtimeFolder, "aarch64-windows"));
    }

    public string? Unavailable => _hasRuntime ? null : LaunchTexts.NoWindowsRuntime;

    // The audio session is active before the Windows session starts, whose programs open the
    // audio (docs/design/audio.md section 5).
    public void Start(GameSessionConfig config, string prefixFolder)
    {
        _audio.Start();
        try
        {
            // No cap is 0, which also takes back one that an earlier start in this process left.
            Call(s_capAddedIn, () =>
            {
                NativeHost.SetFrameRateCap(config.Graphics.FrameRateCap ?? 0);
                return true;
            });
            Call(() =>
            {
                HostSession.Start(new HostSessionOptions
                {
                    Architecture = config.Architecture == TitleArchitecture.X86 ? HostArchitecture.I686 : HostArchitecture.X8664,
                    PrefixFolder = prefixFolder,
                    RuntimeFolder = _runtimeFolder,
                    Environment = config.Environment,
                    ShaderCacheFolder = config.ShaderCacheFolder,
                    InstallFolder = config.InstallFolder,
                    BlockedPrograms = config.BlockedExecutables,
                    HelperPrograms = config.HelperExecutables,
                });
                return true;
            });
        }
        catch
        {
            // Any failure after the audio started, such as a malformed name in the environment block,
            // ends the audio session again.
            _audio.Stop();
            throw;
        }
    }

    // pp_process_launch returns once the program finished its start, up to 120 s later. ProgramRole has the
    // values of HostProgramKind.
    public Task<ulong> LaunchAsync(GameSessionConfig config) => Task.Run(() => Call(() => HostSession.Launch(new HostProcessOptions
    {
        ProgramFolder = config.ProgramFolder,
        Program = config.Program,
        Arguments = config.Arguments,
        WorkingFolder = config.WorkingFolder,
        CaptureOutput = config.CapturesOutput,
        Kind = (HostProgramKind)(int)config.Role,
    })));

    public void Terminate(ulong process) => Call(() =>
    {
        HostSession.Terminate(process, TerminatedExitCode);
        return true;
    });

    public void BeginStop() => Call(s_beginStopAddedIn, () =>
    {
        HostSession.BeginStop();
        return true;
    });

    // The audio session ends only once the Windows session, which uses it, has stopped.
    public void Stop()
    {
        try
        {
            Call(() =>
            {
                HostSession.Stop();
                return true;
            });
        }
        finally
        {
            // A stop that fails still ends the audio session.
            _audio.Stop();
        }
    }

    private static T Call<T>(Func<T> call) => Call(s_addedIn, call);

    private static T Call<T>(HostAbiVersion addedIn, Func<T> call) => HostExports.Call(addedIn, () =>
    {
        try
        {
            return call();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });
}

// The screen of a running game: the game view, whose layer goes to the host for the session (GameDisplay), what UIKit
// draws over it (OverGameView), and the input that the game gets while it shows (DeviceGameInput). Between the two lies
// Avalonia's view with the old on-screen gamepad, only while the developer mode asks for that.
internal sealed class DeviceGameScreen : IGameScreen, IDisposable
{
    private readonly Func<RootViewController?> _root;
    private readonly GameDisplay _display;
    private readonly Func<GameOverlayViewModel> _overlay;
    private readonly Func<SessionMonitor> _monitor;
    private readonly ILog _log;
    private readonly DeviceGameInput _input;
    private readonly LandscapeHold _landscape;
    private GameGraphics _graphics = GameGraphics.Default;
    private RootViewController? _shownOn;
    private GameOverlayViewModel? _viewModel;
    private GameOverlayView? _overlayView;
    private OverGameView? _overGame;
    private GameRateLink? _rateLink;

    public DeviceGameScreen(
        Func<RootViewController?> root,
        Func<GameOverlayViewModel> overlay,
        Func<SessionMonitor> monitor,
        DeviceGameInput input,
        ILog log)
    {
        _root = root;
        _monitor = monitor;
        _log = log;
        _display = new GameDisplay(root, log);
        _overlay = overlay;
        _input = input;
        _landscape = new LandscapeHold(only => _root()?.SetLandscapeOnly(only), () => Pixels, TimeProvider.System, log);
    }

    public double RefreshRate => GameDisplay.RefreshRateOf(_root());

    public ScreenPixels Pixels => GameDisplay.PixelsOf(_root());

    public Task HoldLandscapeAsync(CancellationToken cancellationToken) => _landscape.HoldAsync(cancellationToken);

    // What a finger on the picture does is the title's, by its preset. A failure undoes what was done, so that Hide has
    // nothing left to reverse.
    public Task ShowAsync(GameGraphics graphics, PresetMouse? touch = null)
    {
        _graphics = graphics;

        // Before the view model is made, which knows what a title's controls leave of it.
        _input.Router.TouchMouse = touch ?? new PresetMouse();
        try
        {
            Show();
            return Task.CompletedTask;
        }
        catch (Exception)
        {
            Hide();
            throw;
        }
    }

    private void Show()
    {
        var root = _root() ?? throw new InvalidOperationException("There is no screen to show the game on.");
        _viewModel = _overlay();
        _overlayView = new GameOverlayView { DataContext = _viewModel };
        _overGame = new OverGameView(_viewModel, root, _input.Router);
        _display.Show(_overlayView, _graphics, _overGame);
        _shownOn = root;
        root.SafeAreaChanged += OnScreenChanged;
        root.GameView.SizeChanged += OnScreenChanged;
        _viewModel.PropertyChanged += OnModelChanged;
        Fit();
        root.SetOverlayDrawn(_viewModel.IsGamepadShown);

        // The game has its picture and its display; now it may have input.
        _input.Deactivated += OnDeactivated;
        _input.Start(root);
        _rateLink = new GameRateLink(_monitor(), _log);
    }

    // The input ends first, so that nothing that is held stays held, then the display, and then the hold in
    // landscape. A launch that ends before the game showed calls it too.
    public void Hide()
    {
        _input.Stop();
        _input.Deactivated -= OnDeactivated;
        _rateLink?.Dispose();
        _rateLink = null;
        if (_shownOn is { } root)
        {
            _shownOn = null;
            root.SafeAreaChanged -= OnScreenChanged;
            root.GameView.SizeChanged -= OnScreenChanged;
        }

        _display.Hide();
        if (_viewModel is { } viewModel)
        {
            viewModel.PropertyChanged -= OnModelChanged;
            viewModel.Dispose();
        }

        // The view model let go of its question, so an alert that still asks it goes too, and the pages can come.
        _overGame?.Leave();
        _overGame = null;
        _viewModel = null;
        _overlayView = null;
        _landscape.Release();
    }

    // The screen lasts as long as the app; disposing it ends a game that it shows, with its rate link.
    public void Dispose() => Hide();

    private void OnScreenChanged(object? sender, EventArgs e) => Fit();

    // iOS may end an app that is left without another word, and what the open panel has changed would go with it.
    private void OnDeactivated(object? sender, EventArgs e) => _viewModel?.Controls.KeepChange();

    // The controls count from the safe area, which a rotation changes.
    private void Fit()
    {
        if (_shownOn is { View: { } view } root)
        {
            _overGame?.Controls.Fit(view.Bounds.Size, root.SafeAreaInsets);
            if (_overlayView is { } overlayView)
            {
                overlayView.SafeArea = root.SafeAreaInsets;
            }
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(GameOverlayViewModel.IsGamepadShown) && _viewModel is { } viewModel)
        {
            _shownOn?.SetOverlayDrawn(viewModel.IsGamepadShown);
        }
    }
}

// The present times that the host keeps (pp_frames_read), which version 1.12 added, and its frame rate
// caps.
internal sealed class DeviceFrameSource : IFrameSource
{
    private static readonly HostAbiVersion s_addedIn = new(1, 12);
    private static readonly HostAbiVersion s_limitAddedIn = new(1, 20);
    private static readonly HostAbiVersion s_heatAddedIn = new(1, 25);

    public void SetHeatCaps(HeatCaps caps) => HostExports.Call(s_heatAddedIn, () =>
    {
        try
        {
            NativeHost.SetHeatCaps(caps.Nominal, caps.Fair, caps.Serious, caps.Critical);
            return true;
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });

    public FrameLimit ReadLimit() => HostExports.Call(s_limitAddedIn, () =>
    {
        try
        {
            var (effective, thermal) = NativeHost.ReadFrameRateCap();
            return new FrameLimit(effective, thermal);
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });

    public FrameRead Read(ulong from, ulong[] timesNs) => HostExports.Call(s_addedIn, () =>
    {
        try
        {
            var read = NativeHost.ReadFrames(from, timesNs);
            return new FrameRead(read.Count, read.First, read.Total);
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });
}

internal sealed class DeviceThreadTimeSource : IThreadTimeSource
{
    // The thread group is in interface 1.24 (paneport/threads.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 24);

    public IReadOnlyList<ThreadTime> Read() => HostExports.Call(s_addedIn, () =>
    {
        try
        {
            var read = NativeHost.ReadThreadTimes();
            var threads = new ThreadTime[read.Count];
            for (var index = 0; index < threads.Length; index++)
            {
                var thread = read[index];
                threads[index] = new ThreadTime(GroupOf(thread.Group), thread.Thread, thread.CpuNs, thread.Name);
            }

            return threads;
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), exception.Message, exception);
        }
    });

    private static ThreadTimeGroup GroupOf(HostThreadGroup group) => group switch
    {
        HostThreadGroup.Wineserver => ThreadTimeGroup.Wineserver,
        HostThreadGroup.DxmtEncode => ThreadTimeGroup.DxmtEncode,
        HostThreadGroup.DxmtFinish => ThreadTimeGroup.DxmtFinish,
        HostThreadGroup.GuestHighest => ThreadTimeGroup.GuestHighest,
        HostThreadGroup.Guest => ThreadTimeGroup.Guest,
        HostThreadGroup.Main => ThreadTimeGroup.Main,
        HostThreadGroup.Host => ThreadTimeGroup.Host,
        _ => ThreadTimeGroup.Other,
    };
}

// What Metal has allocated for the app: every resource of the system's graphics device, which is
// asked for once and kept.
internal sealed class DeviceGraphicsMemory : IGraphicsMemory
{
    private readonly Lazy<IMTLDevice?> _device = new(() => MTLDevice.SystemDefault);

    public ulong? Read() => _device.Value is { } device ? (ulong)device.CurrentAllocatedSize : null;
}

// Decision D9: a button ends the app, and the user opens it again. iOS has no call for this, so the
// process ends itself; what the app keeps is on disk by then, since each log line and each tick of a
// session record is written as it comes.
internal sealed class DeviceAppExit : IAppExit
{
    private readonly ILog _log;

    public DeviceAppExit(ILog log) => _log = log;

    public void EndApp()
    {
        _log.Write(LogLevel.Information, nameof(DeviceAppExit), "The user closes Paneport after a session.");
        Environment.Exit(0);
    }
}

// The document picker for a folder. The folder stays readable while the security scope is open,
// until the picked folder is disposed.
internal sealed class DeviceFolderPicker : IFolderPicker
{
    private readonly Func<RootViewController?> _root;

    public DeviceFolderPicker(Func<RootViewController?> root) => _root = root;

    public Task<IPickedFolder?> PickAsync()
    {
        if (_root() is not { } root)
        {
            return Task.FromResult<IPickedFolder?>(null);
        }

        var picked = new TaskCompletionSource<IPickedFolder?>();
        var picker = new UIDocumentPickerViewController([UTTypes.Folder], false) { AllowsMultipleSelection = false };
        picker.DidPickDocumentAtUrls += (_, chosen) =>
            picked.TrySetResult(chosen.Urls is [{ Path: { } } url, ..] ? new ScopedFolder(url) : null);
        picker.WasCancelled += (_, _) => picked.TrySetResult(null);
        Above(root).PresentViewController(picker, true, null);
        return picked.Task;
    }

    // What lies over the app, such as a sheet or the native frame, would otherwise refuse the presentation.
    internal static UIViewController Above(UIViewController root) =>
        Presenting.Topmost(root.View?.Window?.RootViewController ?? root);

    private sealed class ScopedFolder : IPickedFolder
    {
        private readonly NSUrl _url;
        private bool _open;

        public ScopedFolder(NSUrl url)
        {
            _url = url;
            _open = url.StartAccessingSecurityScopedResource();
            Path = url.Path!;
        }

        public string Path { get; }

        public void Dispose()
        {
            if (_open)
            {
                _open = false;
                _url.StopAccessingSecurityScopedResource();
            }
        }
    }
}

// UIKit's background task, which lets a copy go on for a short time after the user left the app. UIKit
// calls the expiration handler on the main thread and ends an app that does not end its task there.
internal sealed class DeviceBackgroundTime : IBackgroundTime
{
    public nint? Ask(Action expired)
    {
        var task = UIApplication.SharedApplication.BeginBackgroundTask("Copy a game", expired);
        return task == UIApplication.BackgroundTaskInvalid ? null : task;
    }

    public void GiveBack(nint time) => UIApplication.SharedApplication.EndBackgroundTask(time);
}

// The share sheet for a session's export.
internal sealed class DeviceFileShare : IFileShare
{
    private readonly Func<RootViewController?> _root;

    public DeviceFileShare(Func<RootViewController?> root) => _root = root;

    public Task ShareAsync(string path)
    {
        if (_root() is not { View: { } view } root)
        {
            return Task.CompletedTask;
        }

        var closed = new TaskCompletionSource();
        var sheet = new UIActivityViewController([NSUrl.FromFilename(path)], null)
        {
            CompletionWithItemsHandler = (_, _, _, _) => closed.TrySetResult(),
        };
        if (sheet.PopoverPresentationController is { } popover)
        {
            popover.SourceView = view;
        }

        DeviceFolderPicker.Above(root).PresentViewController(sheet, true, null);
        return closed.Task;
    }
}

// The free space of the volume that holds a folder, or null when iOS does not say.
internal static class DeviceFreeSpace
{
    public static long? Of(string path)
    {
        // A folder that does not exist yet has no attributes; its nearest ancestor is on the same volume.
        if (NearestFolder.Of(path) is not { } folder)
        {
            return null;
        }

        var attributes = NSFileManager.DefaultManager.GetFileSystemAttributes(folder);
        return attributes is null ? null : (long)Math.Min(attributes.FreeSize, long.MaxValue);
    }
}
