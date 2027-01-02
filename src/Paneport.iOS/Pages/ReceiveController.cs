// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The page that receives a game from a computer (docs/design/receiving.md section 8). What the player types on the
// computer stands large at its top; the other steps are a card with a bar, or iOS's page for a few words.
internal sealed class ReceiveController : StepPageController, IAskingPage
{
    private readonly ReceiveViewModel _model;
    private readonly QuestionAlert _question;
    private readonly AddressCard _address = new();
    private readonly AmountCard _amount = new();
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private readonly UILabel _note = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private readonly UILabel _unfinished = Styles.Text(UIFontTextStyle.Body, UIColor.Label);
    private readonly UILabel _help = Styles.Text(UIFontTextStyle.Footnote, UIColor.SecondaryLabel);
    private ReceiveStep? _step;

    public ReceiveController(ReceiveViewModel model, ICommand closed)
        : base(model, model.LeaveCommand, closed)
    {
        _model = model;
        _question = new QuestionAlert(this, model);
    }

    public void Answer(bool yes) => _question.Answer(yes);

    protected override void Draw()
    {
        var step = _model.Step;
        Hold(_model.AsksToLeave);
        Page.Offer(
            _model.MainButton,
            _model.SecondButton,
            goesOn: step is ReceiveStep.FolderChanged or ReceiveStep.TooManyCodes or ReceiveStep.NotOpened);
        _text.Text = _model.Text;
        _note.Text = _model.Note;
        if (_model.Address.Length > 0)
        {
            _text.Font = Styles.Font(UIFontTextStyle.Body);
            _address.Show(_model.Address, _model.Code, inLines: HasLargestTexts);
            _unfinished.Text = _model.UnfinishedText;
            _help.Text = _model.Help;
            Page.Show([_text, _address, _unfinished, _note, _help]);
        }
        else if (_model.Name.Length > 0 && step != ReceiveStep.FolderChanged)
        {
            // While files arrive there is one sentence. The other steps have a heading and a line.
            _text.Font = Styles.Font(step == ReceiveStep.Receiving ? UIFontTextStyle.Body : UIFontTextStyle.Headline);
            _amount.Show(_model.Name, _model.Progress, _model.ProgressText);
            Page.Show([_amount, _text, _note]);
        }
        else
        {
            string[] below = [.. new[] { _model.Note, _model.UnfinishedText }.Where(text => text.Length > 0)];
            Page.Show(_model.Text, string.Join("\n\n", below), SymbolOf(step));
        }

        if (_step != step)
        {
            if (_step is not null)
            {
                Say(Page);
            }

            _step = step;
        }

        _question.Show();
    }

    private static string? SymbolOf(ReceiveStep step) => step switch
    {
        ReceiveStep.Opening => null,
        ReceiveStep.Connected => "desktopcomputer",
        ReceiveStep.FolderChanged => "questionmark.folder",
        ReceiveStep.NoNetwork => "wifi.slash",
        ReceiveStep.ProgramRuns => "gamecontroller",
        _ => "exclamationmark.triangle",
    };
}
