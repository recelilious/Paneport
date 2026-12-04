// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Threading;
using Paneport.Core.Diagnostics;

namespace Paneport.UI;

/// <summary>
/// Records an exception that leaves one of the UI thread's dispatcher operations or its input,
/// through the dispatcher's filter (docs/design/managed-exception-record.md section 3).
/// </summary>
/// <remarks>
/// The filter only records. It never asks the dispatcher to catch the exception
/// (<c>RequestCatch</c>), because a handled layout or render exception leaves Avalonia's screen
/// frozen; the exception escapes and ends the app, as it would without the filter.
/// </remarks>
public static class DispatcherExceptionFilter
{
    /// <summary>Records the dispatcher's unhandled exceptions with the entry point "dispatcher".</summary>
    /// <param name="dispatcher">The UI thread's dispatcher.</param>
    /// <param name="recorder">The recorder, which never throws.</param>
    /// <returns>A handle whose disposal removes the filter.</returns>
    public static IDisposable Install(Dispatcher dispatcher, ManagedExceptionRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(recorder);
        var filter = new Filter(dispatcher, recorder);
        dispatcher.UnhandledExceptionFilter += filter.OnFilter;
        return filter;
    }

    private sealed class Filter(Dispatcher dispatcher, ManagedExceptionRecorder recorder) : IDisposable
    {
        public void OnFilter(object? sender, DispatcherUnhandledExceptionFilterEventArgs e) =>
            recorder.Record(e.Exception, ManagedExceptionEntry.Dispatcher);

        public void Dispose() => dispatcher.UnhandledExceptionFilter -= OnFilter;
    }
}
