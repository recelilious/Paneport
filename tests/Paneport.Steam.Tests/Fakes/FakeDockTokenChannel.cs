// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Steam;

namespace Paneport.Steam.Tests.Fakes;

// The native host's token channel. It reads each token during the call, as the host copies it, and
// keeps the caller's buffer, so that a test can look at what the caller left in it.
internal sealed class FakeDockTokenChannel : IDockTokenChannel
{
    public List<byte[]> Tokens { get; } = [];

    public int Clears { get; private set; }

    public ReadOnlyMemory<byte> LastBuffer { get; private set; }

    // Runs in place of keeping the token, with its text.
    public Func<string, bool>? OnSet { get; set; }

    public bool SetToken(ReadOnlyMemory<byte> token)
    {
        LastBuffer = token;
        var text = Encoding.UTF8.GetString(token.Span);
        if (OnSet is { } answer)
        {
            return answer(text);
        }

        Tokens.Add(token.ToArray());
        return true;
    }

    public void Clear() => Clears++;
}
