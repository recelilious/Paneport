// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;
using Paneport.Interop;
using Paneport.UI.Views;
using UIKit;
using UniformTypeIdentifiers;

namespace Paneport.IOS;

// The device's side of stage M6.5 (docs/design/session-flow.md): the host's session calls, the game
// screen, the present times, the end of the app, the document picker, the share sheet and the free
// space. Not yet verified on device.

// The session of a game over Paneport.Interop, with the bundle's runtime folder wine/.
internal sealed class DeviceGameSession : IGameSession
{
    // The session and process groups are in interface 1.4 (paneport/session.h).
    private static readonly HostAbiVersion s_addedIn = new(1, 4);

    // The exit code of a game that the user quits, which the launch flow also names.
    private const uint TerminatedExitCode = GameSessionController.QuitExitCode;

    private readonly string _runtimeFolder;
    private readonly GameAudioSession _audio;

    public DeviceGameSession(string bundleFolder, GameAudioSession audio)
    {
        _audio = audio;
        _runtimeFolder = Path.Combine(bundleFolder, "wine");
        Unavailable = Directory.Exists(Path.Combine(_runtimeFolder, "aarch64-windows"))
            ? null
            : "This build has no Windows runtime, so no game can run in it.";
    }

    public string? Unavailable { get; }

    // The audio session is active before the Windows session starts, whose programs open the
    // audio (docs/design/audio.md section 5).
    public void Start(GameSessionConfig config, string prefixFolder)
    {
        _audio.Start();
        try
        {
            Call(() =>
            {
                HostSession.Start(new HostSessionOptions
                {
                    PrefixFolder = prefixFolder,
                    RuntimeFolder = _runtimeFolder,
                    Environment = config.Environment,
                    ShaderCacheFolder = config.ShaderCacheFolder,
                });
                return true;
            });
        }
        catch (NativeHostException)
        {
            _audio.Stop();
            throw;
        }
    }

    // pp_process_launch returns once the program finished its start, up to 120 s later.
    public Task<ulong> LaunchAsync(GameSessionConfig config) => Task.Run(() => Call(() => HostSession.Launch(new HostProcessOptions
    {
        ProgramFolder = config.ProgramFolder,
        Program = config.Program,
        Arguments = config.Arguments,
    })));

    public void Terminate(ulong process) => Call(() =>
    {
        HostSession.Terminate(process, TerminatedExitCode);
        return true;
    });

    // The audio session ends only once the Windows session, which uses it, has stopped.
    public void Stop()
    {
        Call(() =>
        {
            HostSession.Stop();
            return true;
        });
        _audio.Stop();
    }

    private static T Call<T>(Func<T> call) => HostExports.Call(s_addedIn, () =>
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

// The screen of a running game: the overlay with the menu and the HUD over the game view, whose
// layer goes to the host for the session.
internal sealed class DeviceGameScreen : IGameScreen
{
    private readonly Func<RootViewController?> _root;
    private readonly Func<GameOverlayViewModel> _overlay;
    private readonly ILog _log;
    private RootViewController? _shownOn;
    private GameOverlayViewModel? _viewModel;
    private bool _attached;
    private bool _tookLayer;

    public DeviceGameScreen(Func<RootViewController?> root, Func<GameOverlayViewModel> overlay, ILog log)
    {
        _root = root;
        _overlay = overlay;
        _log = log;
    }

    public Task ShowAsync()
    {
        var root = _root() ?? throw new InvalidOperationException("There is no screen to show the game on.");
        var viewModel = _overlay();
        if (!root.ShowOverlay(new GameOverlayView { DataContext = viewModel }))
        {
            viewModel.Dispose();
            throw new InvalidOperationException("There is no screen to show the game on.");
        }

        _viewModel = viewModel;
        _shownOn = root;
        root.SetGameShown(true);

        // The view fills the screen already; this lays it out before its size is read.
        root.View?.LayoutIfNeeded();
        var layer = root.GameView.TakeLayer(this);
        _tookLayer = true;
        Call(() => HostDisplay.Attach((nint)layer.Handle, Size(root)), "Attaching the display");
        _attached = true;
        root.GameView.SizeChanged += OnSizeChanged;
        return Task.CompletedTask;
    }

    public void Hide()
    {
        if (_shownOn is not { } root)
        {
            return;
        }

        _shownOn = null;
        root.GameView.SizeChanged -= OnSizeChanged;
        if (_attached)
        {
            _attached = false;
            try
            {
                HostDisplay.Detach();
            }
            catch (HostException exception)
            {
                _log.Write(LogLevel.Warning, nameof(DeviceGameScreen), $"Detaching the display failed with {exception.Status}.");
            }
        }

        // Another owner may hold the layer, in which case it was never taken here.
        if (_tookLayer)
        {
            _tookLayer = false;
            root.GameView.ReturnLayer(this);
        }

        root.SetGameShown(false);
        root.HideOverlay();
        _viewModel?.Dispose();
        _viewModel = null;
    }

    private static HostDisplaySize Size(RootViewController root)
    {
        var view = root.GameView;
        var bounds = view.Bounds;
        var refreshRate = view.Window?.WindowScene?.Screen.MaximumFramesPerSecond ?? 60;
        return new HostDisplaySize((double)bounds.Width, (double)bounds.Height, (double)view.ContentScaleFactor, (double)refreshRate);
    }

    private void OnSizeChanged(object? sender, EventArgs e)
    {
        if (_shownOn is not { } root)
        {
            return;
        }

        try
        {
            HostDisplay.Resize(Size(root));
        }
        catch (HostException exception)
        {
            _log.Write(LogLevel.Warning, nameof(DeviceGameScreen), $"Resizing the display failed with {exception.Status}.");
        }
    }

    private static void Call(Action call, string what)
    {
        try
        {
            call();
        }
        catch (HostException exception)
        {
            throw new NativeHostException(exception.Status.ToString(), $"{what} failed.", exception);
        }
    }
}

// The present times that the host keeps (pp_frames_read), which version 1.12 added.
internal sealed class DeviceFrameSource : IFrameSource
{
    private static readonly HostAbiVersion s_addedIn = new(1, 12);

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
        root.PresentViewController(picker, true, null);
        return picked.Task;
    }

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

        root.PresentViewController(sheet, true, null);
        return closed.Task;
    }
}

// The free space of the volume that holds a folder, or null when iOS does not say.
internal static class DeviceFreeSpace
{
    public static long? Of(string path)
    {
        var attributes = NSFileManager.DefaultManager.GetFileSystemAttributes(path);
        return attributes is null ? null : (long)Math.Min(attributes.FreeSize, long.MaxValue);
    }
}
