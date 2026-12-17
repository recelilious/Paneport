// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

/// <summary>
/// A task that the system has started and handed over, such as an iOS 26
/// <c>BGContinuedProcessingTask</c>. Members may be called from any thread and must not throw.
/// </summary>
public interface IContinuedTask
{
    /// <summary>Sets how far the work is. The system needs a total above zero.</summary>
    /// <param name="completed">The units that are done.</param>
    /// <param name="total">The units in all, above zero.</param>
    void SetProgress(long completed, long total);

    /// <summary>Sets the texts that the system shows for the task.</summary>
    /// <param name="title">What is downloaded.</param>
    /// <param name="subtitle">How far it is.</param>
    void SetText(string title, string subtitle);

    /// <summary>Sets what the system calls when it ends the task.</summary>
    /// <param name="handler">The handler, called on any thread.</param>
    void SetExpirationHandler(Action handler);

    /// <summary>Tells the system that the task is over. Called once.</summary>
    /// <param name="success">Whether the work finished.</param>
    void Complete(bool success);
}
