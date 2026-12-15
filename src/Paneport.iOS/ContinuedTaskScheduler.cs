// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using BackgroundTasks;
using Foundation;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// The scheduler of the downloads' background task over BGTaskScheduler (library-and-downloads.md
// section 13). The identifier is the installed app's bundle identifier and a name, because Apple wants
// that prefix and a sideloading tool changes the bundle identifier. Info.plist permits it with a
// wildcard; when it does not, the system is not asked at all. The identifier is registered once, at
// launch before the launch ends, since a second registration ends the app. No member throws.
internal sealed class ContinuedTaskScheduler(ILog log) : IContinuedTaskScheduler
{
    private const string LogSource = nameof(ContinuedTaskScheduler);
    private const string PermittedIdentifiersKey = "BGTaskSchedulerPermittedIdentifiers";

    private readonly Lock _lock = new();

    // Held around the calls that submit and take back a request, so that taking an old one back never
    // drops a newer one, which has the same identifier. The system's launch handler does not take it.
    private readonly Lock _calls = new();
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

    // Registers the identifier. Called once, from the composition root; a second call does nothing.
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
            var identifier = BackgroundTaskIdentifier.ForApp(NSBundle.MainBundle.BundleIdentifier, ReadPermitted());
            if (identifier is null)
            {
                log.Write(LogLevel.Warning, LogSource, "Info.plist does not permit the background task of the installed bundle identifier.");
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
        lock (_calls)
        {
            return SubmitAlone(title, subtitle, started);
        }
    }

    private bool SubmitAlone(string title, string subtitle, Action<IContinuedTask> started)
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
            // Fail: a request that the system cannot run now is refused, so that an accepted one runs
            // and the Downloads page says the truth at once. The next download asks again.
            using var request = new BGContinuedProcessingTaskRequest(identifier, title, subtitle)
            {
                Strategy = BGContinuedProcessingTaskRequestSubmissionStrategy.Fail,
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

    public void Cancel(Action<IContinuedTask> started)
    {
        lock (_calls)
        {
            string? identifier;
            lock (_lock)
            {
                if (!ReferenceEquals(_started, started))
                {
                    return;
                }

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

    private static List<string> ReadPermitted()
    {
        var permitted = new List<string>();
        if (NSBundle.MainBundle.InfoDictionary?.ObjectForKey(new NSString(PermittedIdentifiersKey)) is NSArray entries)
        {
            for (nuint index = 0; index < entries.Count; index++)
            {
                if (entries.GetItem<NSString>(index)?.ToString() is { Length: > 0 } entry)
                {
                    permitted.Add(entry);
                }
            }
        }

        return permitted;
    }
}
