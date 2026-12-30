// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The keys that go into a macro (control-presets.md section 17): the page of what a control sends, with the macro's
// last steps above the keys. Here a key counts as it goes down and as it goes up.
internal sealed class MacroKeysPage : ChoicePage
{
    private readonly MacroEditorViewModel _macro;
    private readonly UILabel _steps = GameMenuRow.SmallText();

    public MacroKeysPage(ControlsEditorViewModel model)
        : base(model)
    {
        _macro = model.Macro;
        // The newest steps are the ones to see.
        _steps.Lines = 1;
        _steps.LineBreakMode = UILineBreakMode.HeadTruncation;
        InsertArrangedSubview(_steps, 0);
    }

    public override void Draw()
    {
        base.Draw();
        _steps.Text = _macro.Recorded.Length > 0 ? _macro.Recorded : Model.Detail;
    }

    protected override void Press(long finger, BoardKey key) => _macro.Began(finger, key);

    protected override void Lift(long finger, bool isCancelled)
    {
        if (isCancelled)
        {
            _macro.Cancelled(finger);
        }
        else
        {
            _macro.Ended(finger);
        }
    }

    protected override BoardKeyState StateOf(BoardKey key) => _macro.StateOf(key);
}
