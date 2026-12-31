// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What Paneport receives from controllers, the keyboard, the mouse and fingers (native-pages.md section 17), in groups
// as the settings have them. While it reads nothing, iOS's own page says why.
internal sealed class InputCheckController : UIViewController
{
    private readonly InputCheckViewModel _model;
    private readonly ModelFollower _follower;
    private readonly ModelFollower _padsFollower;
    private readonly InputCheckTextRow _introduction;
    private readonly InputCheckTextRow _noController;
    private readonly InputCheckTextRow _keyboard;
    private readonly InputCheckTextRow _mouse;
    private readonly InputCheckTouchRow _touch;
    private readonly RowsList _list = new();
    private string? _status;

    public InputCheckController(InputCheckViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _padsFollower = new ModelFollower(DrawRows);
        _introduction = new InputCheckTextRow(model, static _ => InputCheckViewModel.Introduction);
        _noController = new InputCheckTextRow(model, static _ => InputCheckViewModel.ConnectText);
        _keyboard = new InputCheckTextRow(model, static page => page.KeyboardText);
        _mouse = new InputCheckTextRow(model, static page => page.MouseText);
        _touch = new InputCheckTouchRow(model);

        // The name of the row that opens it.
        NavigationItem.Title = SettingsTexts.CheckInput;
        NavigationItem.LargeTitleDisplayMode = UINavigationItemLargeTitleDisplayMode.Never;
    }

    // iOS gives a key to the first responder, and from there to what lies around it.
    public override bool CanBecomeFirstResponder => true;

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        _list.Frame = View.Bounds;

        // A finger on the touch area counts at once, and a key scrolls nothing.
        _list.DelaysContentTouches = false;
        _list.AllowsKeyboardScrolling = false;
        View.AddSubview(_list);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _list.Appear();
        _padsFollower.Start(_model.Pads);
        _follower.Start(_model);
    }

    public override void ViewDidAppear(bool animated)
    {
        base.ViewDidAppear(animated);
        BecomeFirstResponder();
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
        _padsFollower.Stop();
        _list.Disappear();
    }

    // While the page reads, a key ends here and does nothing else in the app, and so does a button that comes as one.
    public override void PressesBegan(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!_model.HoldsKeys)
        {
            base.PressesBegan(presses, evt);
        }
    }

    public override void PressesChanged(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!_model.HoldsKeys)
        {
            base.PressesChanged(presses, evt);
        }
    }

    public override void PressesEnded(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!_model.HoldsKeys)
        {
            base.PressesEnded(presses, evt);
        }
    }

    public override void PressesCancelled(NSSet<UIPress> presses, UIPressesEvent evt)
    {
        if (!_model.HoldsKeys)
        {
            base.PressesCancelled(presses, evt);
        }
    }

    private void Draw()
    {
        if (_model.Status == _status)
        {
            return;
        }

        _status = _model.Status;
        _list.BackgroundView = PageOf(_status) is { } page ? MissingContent.ViewOf(page) : null;
        DrawRows();
    }

    // While it waits for iOS, the page says so with iOS's sign for a wait.
    private UIContentUnavailableConfiguration? PageOf(string status)
    {
        if (status.Length == 0)
        {
            return null;
        }

        if (!_model.HoldsKeys)
        {
            return MissingContent.Of(SettingsTexts.CheckInput, status, "gamecontroller");
        }

        var wait = UIContentUnavailableConfiguration.CreateLoadingConfiguration();
        wait.Text = status;
        return wait;
    }

    private void DrawRows()
    {
        var pads = _model.Pads;
        List<ListGroup> groups =
        [
            new("introduction", string.Empty, [_introduction], string.Empty),
            new(
                "controllers",
                InputCheckTexts.Controller,
                pads.Count == 0 ? [_noController] : [.. pads],
                InputCheckViewModel.MenuText),
            new("keyboard", InputCheckTexts.Keyboard, [_keyboard], string.Empty),
            new("mouse", InputCheckTexts.Mouse, [_mouse], string.Empty),
            new("touch", InputCheckTexts.Touch, [_touch], string.Empty),
        ];
        if (_model.GameCheckRow is { } gameCheck)
        {
            groups.Add(new("game-check", string.Empty, [gameCheck], InputCheckViewModel.GameCheckNote));
        }

        _list.SetGroups(_model.IsReading ? groups : [], animated: false);
    }
}
