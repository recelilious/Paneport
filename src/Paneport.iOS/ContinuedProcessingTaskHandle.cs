// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using BackgroundTasks;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// A BGContinuedProcessingTask that the system started, as the port of the downloads sees it. It only
// translates: every decision is made in ContinuedDownloadTask. No member throws; a failure is logged
// by its type, since a message can hold a title.
internal sealed class ContinuedProcessingTaskHandle(BGContinuedProcessingTask task, ILog log) : IContinuedTask
{
    private const string LogSource = nameof(ContinuedProcessingTaskHandle);

    public void SetProgress(long completed, long total)
    {
        try
        {
            var progress = task.Progress;
            progress.TotalUnitCount = total;
            progress.CompletedUnitCount = completed;
        }
        catch (Exception exception)
        {
            Failed("Setting the progress", exception);
        }
    }

    public void SetText(string title, string subtitle)
    {
        try
        {
            task.UpdateTitle(title, subtitle);
        }
        catch (Exception exception)
        {
            Failed("Setting the texts", exception);
        }
    }

    public void SetExpirationHandler(Action handler)
    {
        try
        {
            task.ExpirationHandler = handler;
        }
        catch (Exception exception)
        {
            Failed("Setting the expiration handler", exception);
        }
    }

    public void Complete(bool success)
    {
        try
        {
            task.SetTaskCompleted(success);
        }
        catch (Exception exception)
        {
            Failed("Completing the task", exception);
        }
    }

    private void Failed(string what, Exception exception) =>
        log.Write(LogLevel.Warning, LogSource, $"{what} failed with {exception.GetType().Name}.");
}
