// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The page that unpacks a zip of the Import folder (docs/design/receiving.md section 8).
internal sealed class UnzipController : StepPageController
{
    private readonly UnzipViewModel _model;
    private readonly AmountCard _amount = new();
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private UnzipStep? _step;

    public UnzipController(UnzipViewModel model, ICommand closed)
        : base(model, model.LeaveCommand, closed) => _model = model;

    protected override void Draw()
    {
        var step = _model.Step;
        Hold(_model.IsUnpacking);
        NavigationItem.SetHidesBackButton(_model.IsUnpacking, false);
        Page.Offer(_model.IsUnpacking ? null : _model.Button, _model.IsUnpacking ? _model.Button : null,
            goesOn: true, _model.Note);
        if (_model.IsUnpacking)
        {
            _amount.Show(_model.Name, _model.Progress, _model.ProgressText);
            _text.Text = _model.Text;
            Page.Show([_amount, _text]);
        }
        else if (step == UnzipStep.Reading)
        {
            Page.Show(_model.Text, string.Empty, null);
        }
        else
        {
            Page.Show(_model.Name, _model.Text, "doc.zipper");
        }

        if (_step != step)
        {
            if (_step is not null)
            {
                Say(Page);
            }

            _step = step;
        }
    }
}
