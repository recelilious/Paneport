// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using AVFoundation;
using CoreFoundation;
using Foundation;
using Paneport.Core.Logging;
using Paneport.Interop;
using UIKit;

namespace Paneport.IOS;

// The audio session of a game or console session (stage M6.2, docs/design/audio.md sections 4 and
// 5): the playback category, mixing with other apps' audio, activated before the Windows session
// starts, and the interruptions, which pause and resume the sound through pp_audio_set_active. There
// is one for the app, since its observers stay for the life of the process. Every member runs on the
// main thread or moves there.
// Not yet verified on device.
internal sealed class GameAudioSession
{
    private const string LogSource = nameof(GameAudioSession);

    // The mix format of the driver's endpoint is 48 kHz (audio.md section 3).
    private const double SampleRate = 48000;
    private const double BufferDuration = 0.010;

    // The game's sound mixes with the audio of other apps and does not stop it (audio.md section 5).
    private const AVAudioSessionCategoryOptions CategoryOptions = AVAudioSessionCategoryOptions.MixWithOthers;

    private readonly ILog _log;

    // The observers, which live as long as the app.
    private readonly List<NSObject> _observers = [];

    // Whether a Windows session is using the audio, and whether it is paused for an interruption.
    private bool _inUse;
    private bool _paused;

    public GameAudioSession(ILog log)
    {
        _log = log;
        _observers.Add(AVAudioSession.Notifications.ObserveInterruption(
            (_, e) => OnMain(() => Interrupted(e.InterruptionType))));
        _observers.Add(AVAudioSession.Notifications.ObserveMediaServicesWereReset(
            (_, _) => OnMain(MediaServicesReset)));

        // An interruption may never report its end, so the app also tries when it becomes active.
        _observers.Add(UIApplication.Notifications.ObserveDidBecomeActive((_, _) => OnMain(() =>
        {
            if (_inUse && _paused)
            {
                Resume();
            }
        })));
    }

    // Before the Windows session starts. A failure is logged and the session starts anyway. An
    // audio session that cannot be activated, as during a call, counts as paused: the host hears
    // that the audio is inactive, and an activation that succeeds later resumes the sound.
    public void Start() => OnMain(() =>
    {
        _inUse = true;
        Configure();
        _paused = !Activate();
        SetHostActive(!_paused);
    });

    // After the Windows session stopped.
    public void Stop() => OnMain(() =>
    {
        if (!_inUse)
        {
            return;
        }

        _inUse = false;
        _paused = false;

        // A program that ends without releasing its audio, as most games do, leaves its units
        // running (audio.md section 4), and iOS does not deactivate a session whose I/O runs. So
        // the driver stops the units first. The host keeps the value until the next Start.
        SetHostActive(false);
        if (!AVAudioSession.SharedInstance().SetActive(false, out var error))
        {
            Report("Deactivating the audio session", error);
        }
    });

    private static void OnMain(Action action)
    {
        if (NSThread.IsMain)
        {
            action();
        }
        else
        {
            DispatchQueue.MainQueue.DispatchAsync(action);
        }
    }

    private void Interrupted(AVAudioSessionInterruptionType type)
    {
        if (!_inUse)
        {
            return;
        }

        if (type == AVAudioSessionInterruptionType.Began)
        {
            _log.Write(LogLevel.Information, LogSource, "An audio interruption began.");
            _paused = true;
            SetHostActive(false);
        }
        else
        {
            // A game resumes whether or not the options say that it should (audio.md section 4).
            _log.Write(LogLevel.Information, LogSource, "An audio interruption ended.");
            Resume();
        }
    }

    // Old audio units are dead after a reset, so the driver is told to stop and to start again,
    // which makes its units anew.
    private void MediaServicesReset()
    {
        if (!_inUse)
        {
            return;
        }

        _log.Write(LogLevel.Warning, LogSource, "iOS reset its media services.");
        _paused = true;
        SetHostActive(false);
        Configure();
        Resume();
    }

    private void Resume()
    {
        if (Activate())
        {
            _paused = false;
            SetHostActive(true);
        }
    }

    private void Configure()
    {
        var session = AVAudioSession.SharedInstance();
        if (!session.SetCategory(AVAudioSessionCategory.Playback, AVAudioSessionMode.Default, CategoryOptions, out var error))
        {
            Report("Setting the audio category", error);
        }

        if (!session.SetPreferredSampleRate(SampleRate, out error))
        {
            Report("Setting the sample rate", error);
        }

        if (!session.SetPreferredIOBufferDuration(BufferDuration, out error))
        {
            Report("Setting the buffer duration", error);
        }
    }

    private bool Activate()
    {
        if (AVAudioSession.SharedInstance().SetActive(true, out var error))
        {
            return true;
        }

        Report("Activating the audio session", error);
        return false;
    }

    private void SetHostActive(bool active)
    {
        try
        {
            HostAudio.SetActive(active);
        }
        catch (Exception exception) when (exception is HostException or EntryPointNotFoundException)
        {
            _log.Write(LogLevel.Warning, LogSource, $"Telling the host about the audio failed with {exception.GetType().Name}.");
        }
    }

    // Only the domain and the code: a description may name the device.
    private void Report(string what, NSError? error) =>
        _log.Write(LogLevel.Warning, LogSource, $"{what} failed with {error?.Domain} {error?.Code}.");
}
