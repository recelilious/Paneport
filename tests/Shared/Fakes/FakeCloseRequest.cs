// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Tests.Fakes;

// Counts how often a game was asked to close. Passes says whether the request can go out now, as the
// router's input does.
internal sealed class FakeCloseRequest : IGameCloseRequest
{
    public Func<bool> Passes { get; set; } = () => true;

    public int Asked { get; private set; }

    public bool TryAskToClose()
    {
        if (!Passes())
        {
            return false;
        }

        Asked++;
        return true;
    }
}
