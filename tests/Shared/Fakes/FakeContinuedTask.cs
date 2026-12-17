// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;

namespace Paneport.Tests.Fakes;

// A task that the system handed over, recording what the code under test did with it.
internal sealed class FakeContinuedTask : IContinuedTask
{
    private readonly Lock _lock = new();
    private readonly List<(long Completed, long Total)> _progress = [];
    private readonly List<(string Title, string Subtitle)> _texts = [];
    private readonly List<bool> _completions = [];

    public Action? ExpirationHandler { get; private set; }

    public IReadOnlyList<(long Completed, long Total)> Progress
    {
        get
        {
            lock (_lock)
            {
                return [.. _progress];
            }
        }
    }

    public IReadOnlyList<(string Title, string Subtitle)> Texts
    {
        get
        {
            lock (_lock)
            {
                return [.. _texts];
            }
        }
    }

    // The argument of each Complete call.
    public IReadOnlyList<bool> Completions
    {
        get
        {
            lock (_lock)
            {
                return [.. _completions];
            }
        }
    }

    public void SetProgress(long completed, long total)
    {
        lock (_lock)
        {
            _progress.Add((completed, total));
        }
    }

    public void SetText(string title, string subtitle)
    {
        lock (_lock)
        {
            _texts.Add((title, subtitle));
        }
    }

    public void SetExpirationHandler(Action handler) => ExpirationHandler = handler;

    public void Complete(bool success)
    {
        lock (_lock)
        {
            _completions.Add(success);
        }
    }
}
