// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Steam;

namespace Paneport.Tests.Fakes;

// A cleaner that records its calls in order, and throws where a test asks it to.
internal sealed class FakeValveClientCacheCleaner : IValveClientCacheCleaner
{
    private readonly List<string> _calls = [];

    // "all" for a cleanup of every prefix, or "prefix " and the folder that was given.
    public IReadOnlyList<string> Calls => _calls;

    // Runs inside each call before it returns, such as to record what else had happened by then.
    public Action? OnCall { get; set; }

    public Exception? Failure { get; set; }

    public ValveCacheCleanResult Result { get; set; }

    public ValveCacheCleanResult CleanAllPrefixes() => Record("all");

    public ValveCacheCleanResult CleanPrefix(string prefixFolder) => Record("prefix " + prefixFolder);

    private ValveCacheCleanResult Record(string call)
    {
        _calls.Add(call);
        OnCall?.Invoke();
        return Failure is { } failure ? throw failure : Result;
    }
}
