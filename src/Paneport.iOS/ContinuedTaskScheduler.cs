// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using BackgroundTasks;
using Foundation;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// The scheduler of the downloads' background task over BGTaskScheduler (library-and-downloads.md
// section 13). The identifier comes from the app's own Info.plist, because a sideloading tool may
// change the bundle identifier and the permitted identifiers with it. It is registered once, at
// launch before the launch ends, since a second registration ends the app. No member throws.
internal sealed class ContinuedTaskScheduler(ILog log) : IContinuedTaskScheduler
{
    private const string LogSource = nameof(ContinuedTaskScheduler);
    private const string PermittedIdentifiersKey = "BGTaskSchedulerPermittedIdentifiers";

    private readonly Lock _lock = new();
    private string? _identifier;
    private Action<IContinuedTask>? _started;
    private bool _registered;
    private bool _registrationTried;

    public bool IsRegistered
    {
        get
        {
            lock (_lock)
            {
                return _registered;
            }
        }
    }

    // Registers the identifier of Info.plist's first permitted entry. Called once, from the
    // composition root; a second call does nothing.
    public void Register()
    {
        lock (_lock)
        {
            if (_registrationTried)
            {
                return;
            }

            _registrationTried = true;
        }

        try
        {
            var identifier = ReadIdentifier();
            if (identifier is null)
            {
                log.Write(LogLevel.Warning, LogSource, "Info.plist names no identifier for the background task.");
                return;
            }

            var registered = BGTaskScheduler.Shared.Register(identifier, null, OnLaunch);
            lock (_lock)
            {
                _identifier = identifier;
                _registered = registered;
            }

            log.Write(
                registered ? LogLevel.Information : LogLevel.Warning,
                LogSource,
                registered ? "The background task is registered." : "The system refused to register the background task.");
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Registering the background task failed with {exception.GetType().Name}.");
        }
    }

    public bool Submit(string title, string subtitle, Action<IContinuedTask> started)
    {
        string? identifier;
        lock (_lock)
        {
            identifier = _registered ? _identifier : null;
            if (identifier is null)
            {
                return false;
            }

            _started = started;
        }

        try
        {
            // Queue: the system starts the task when it can, instead of failing the request.
            using var request = new BGContinuedProcessingTaskRequest(identifier, title, subtitle)
            {
                Strategy = BGContinuedProcessingTaskRequestSubmissionStrategy.Queue,
            };

            // iOS 27 adds a form with a completion handler, which reports more errors and later. The
            // app supports iOS 26, and the caller needs the answer at once: a download that gets no
            // background time says so on its page. This form still works on iOS 27.
#pragma warning disable CA1422
            var submitted = BGTaskScheduler.Shared.Submit(request, out var error);
#pragma warning restore CA1422
            if (submitted)
            {
                return true;
            }

            log.Write(LogLevel.Warning, LogSource, $"The system refused the background task request, with error {error?.Code ?? 0}.");
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Submitting the background task request failed with {exception.GetType().Name}.");
        }

        lock (_lock)
        {
            if (ReferenceEquals(_started, started))
            {
                _started = null;
            }
        }

        return false;
    }

    public void Cancel()
    {
        string? identifier;
        lock (_lock)
        {
            identifier = _identifier;
            _started = null;
        }

        if (identifier is null)
        {
            return;
        }

        try
        {
            BGTaskScheduler.Shared.Cancel(identifier);
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Taking the background task request back failed with {exception.GetType().Name}.");
        }
    }

    // The system starts a task of the identifier, on a queue of its own. A task that nobody asked
    // for is completed at once; it is never left open.
    private void OnLaunch(BGTask task)
    {
        try
        {
            Action<IContinuedTask>? started;
            lock (_lock)
            {
                started = _started;
                _started = null;
            }

            if (task is BGContinuedProcessingTask continued && started is not null)
            {
                started(new ContinuedProcessingTaskHandle(continued, log));
            }
            else
            {
                task.SetTaskCompleted(false);
            }
        }
        catch (Exception exception)
        {
            log.Write(LogLevel.Warning, LogSource, $"Starting the background task failed with {exception.GetType().Name}.");
        }
    }

    private static string? ReadIdentifier()
    {
        var entries = NSBundle.MainBundle.InfoDictionary?.ObjectForKey(new NSString(PermittedIdentifiersKey)) as NSArray;
        if (entries is null || entries.Count == 0)
        {
            return null;
        }

        var first = entries.GetItem<NSString>(0)?.ToString();
        return string.IsNullOrWhiteSpace(first) ? null : first;
    }
}
