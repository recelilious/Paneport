// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Jit;

namespace Paneport.Tests.Fakes;

// A URL opener that records the URLs it was asked to open and answers as a test sets it. Given the
// fake host, it adds "OpenAsync" to the host's list of JIT calls, so that a test can check that the
// host heard about the enabler before the system was asked.
internal sealed class FakeUrlOpener(FakeRuntimeHost? host = null) : IUrlOpener
{
    private readonly List<string> _opened = [];

    // What OpenAsync answers: true when the system opened the URL.
    public bool Result { get; set; } = true;

    // Makes OpenAsync fail, as an exception from the system would.
    public Exception? Failure { get; set; }

    // Holds the answer until a test completes it, to check what happens while iOS is deciding.
    public TaskCompletionSource<bool>? Gate { get; set; }

    public IReadOnlyList<string> Opened => _opened;

    public async Task<bool> OpenAsync(string url)
    {
        _opened.Add(url);
        host?.Record("OpenAsync");
        if (Failure is { } failure)
        {
            throw failure;
        }

        return Gate is { } gate ? await gate.Task : Result;
    }
}
