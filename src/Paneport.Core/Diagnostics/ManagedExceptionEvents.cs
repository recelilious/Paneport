// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;

namespace Paneport.Core.Diagnostics;

/// <summary>
/// Installs the entry points of the managed exception record that Paneport.Core can see itself
/// (docs/design/managed-exception-record.md section 3): the app domain's unhandled-exception
/// event, which records, and the task scheduler's unobserved-exception event, which logs only.
/// </summary>
public static class ManagedExceptionEvents
{
    private const string LogSource = nameof(ManagedExceptionEvents);
    private const int MaxLoggedTypes = 4;

    /// <summary>
    /// Subscribes both events. An exception that ends a thread is recorded with the entry
    /// <see cref="ManagedExceptionEntry.Thread"/>. A faulted task that nothing observed gets one log
    /// line with the types of its inner exceptions and never their messages; it is neither marked
    /// observed nor recorded, because the app goes on. Neither handler throws.
    /// </summary>
    /// <param name="recorder">The recorder.</param>
    /// <param name="log">The log.</param>
    /// <returns>A handle whose disposal unsubscribes both events.</returns>
    public static IDisposable Install(ManagedExceptionRecorder recorder, ILog log)
    {
        ArgumentNullException.ThrowIfNull(recorder);
        ArgumentNullException.ThrowIfNull(log);
        var subscription = new Subscription(recorder, log);
        AppDomain.CurrentDomain.UnhandledException += subscription.OnUnhandledException;
        TaskScheduler.UnobservedTaskException += subscription.OnUnobservedTaskException;
        return subscription;
    }

    private sealed class Subscription(ManagedExceptionRecorder recorder, ILog log) : IDisposable
    {
        public void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
        {
            try
            {
                if (e.ExceptionObject is Exception exception)
                {
                    recorder.Record(exception, ManagedExceptionEntry.Thread);
                }
            }
            catch (Exception)
            {
                // A handler that throws is fatal on Mono; the recorder never throws, so this is a guard only.
            }
        }

        public void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            try
            {
                var inner = e.Exception.InnerExceptions;
                var types = string.Join(", ", inner.Take(MaxLoggedTypes).Select(exception => ManagedExceptionRecordFile.TypeName(exception.GetType())));
                var more = inner.Count > MaxLoggedTypes ? $", and {inner.Count - MaxLoggedTypes} more" : string.Empty;
                log.Write(LogLevel.Warning, LogSource, $"A task faulted, and nothing observed its exception: {types}{more}.");
            }
            catch (Exception)
            {
                // The finalizer thread must not see an exception from a log line.
            }
        }

        public void Dispose()
        {
            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskException;
        }
    }
}
