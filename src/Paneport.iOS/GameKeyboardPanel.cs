// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.Logging;

namespace Paneport.IOS;

// Shows the phone's keyboard over the game (docs/design/input.md section 7.1). One view serves every
// opening; it moves to the root view of the screen that shows the game. Hide leaves it there, because
// UIKit may be in the middle of its resignation. Main thread. Not yet verified on device.
internal sealed class GameKeyboardPanel : IKeyboardPanel
{
    private readonly Func<RootViewController?> _root;
    private readonly ILog _log;
    private KeyInputView? _view;

    public GameKeyboardPanel(Func<RootViewController?> root, ILog log)
    {
        _root = root;
        _log = log;
    }

    public bool Show(GameKeyboard keyboard)
    {
        if (_root()?.View is not { } host)
        {
            return false;
        }

        _view ??= new KeyInputView(keyboard);
        host.AddSubview(_view);
        if (_view.BecomeFirstResponder())
        {
            return true;
        }

        _log.Write(LogLevel.Warning, nameof(GameKeyboardPanel), "iOS did not open the keyboard.");
        return false;
    }

    public void Hide()
    {
        if (_view is { IsFirstResponder: true } view)
        {
            view.ResignFirstResponder();
        }
    }
}
