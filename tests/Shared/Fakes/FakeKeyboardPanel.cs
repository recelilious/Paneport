// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;

namespace Paneport.Tests.Fakes;

// The phone's keyboard: it opens unless a test says otherwise, and counts the calls.
internal sealed class FakeKeyboardPanel : IKeyboardPanel
{
    public bool Opens { get; set; } = true;

    public bool IsShown { get; private set; }

    public int Hidden { get; private set; }

    public bool Show(GameKeyboard keyboard) => IsShown = Opens;

    public void Hide()
    {
        IsShown = false;
        Hidden++;
    }
}
