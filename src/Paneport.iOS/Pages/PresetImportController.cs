// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Controls;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The sheet of Import a code: a field for the text and, once it holds a preset, how that looks and what its macros
// press, before the player takes it.
internal sealed class PresetImportController : UIViewController
{
    private const int HeightOfTheField = 132;

    private readonly PresetImportViewModel _model;
    private readonly ModelFollower _follower;
    private readonly UITextView _text = PresetParts.CodeField();
    private readonly UILabel _hint = Styles.Text(UIFontTextStyle.Body, UIColor.PlaceholderText);
    private readonly UILabel _problem = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SystemRed);
    private readonly UIImageView _picture = PresetParts.PictureOf(null);
    private readonly UILabel _name = Styles.Text(UIFontTextStyle.Headline, UIColor.Label);
    private readonly UILabel _about = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SecondaryLabel);
    private readonly UILabel _macros = Styles.Text(UIFontTextStyle.Subheadline, UIColor.SecondaryLabel);
    private readonly UIButton _use;
    private readonly UIButton _keep;
    private UIView[] _found = [];
    private ControlPreset? _shown;

    public PresetImportController(PresetImportViewModel model)
    {
        _model = model;
        _follower = new ModelFollower(Draw);
        _use = UIButton.GetButton(
            WideButton.Filled(string.Empty), UIAction.Create(string.Empty, null, null, _ => model.Use?.Command.Run()));
        _keep = UIButton.GetButton(
            WideButton.Plain(string.Empty), UIAction.Create(string.Empty, null, null, _ => model.Keep?.Command.Run()));
        NavigationItem.Title = ControlPresetTexts.ImportCode;
        NavigationItem.LeftBarButtonItem = PresetParts.CloseButton(model.Close);

        // What iOS's paste button gives to this page.
        PasteConfiguration = new UIPasteConfiguration(typeof(NSString));
    }

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemGroupedBackground;
        var model = _model;
        _text.Changed += (sender, _) => model.Text = ((UITextView)sender!).Text ?? string.Empty;
        _text.AccessibilityLabel = ControlPresetTexts.ImportCode;
        _hint.Text = ControlPresetTexts.PasteHere;
        _hint.IsAccessibilityElement = false;
        _hint.UserInteractionEnabled = false;
        var field = PresetParts.Card(_text);
        field.AddSubview(_hint);

        // iOS shows this button itself, so that it asks nothing before the app gets what was copied.
        var paste = new UIPasteControl(new UIPasteControlConfiguration
        {
            DisplayMode = UIPasteControlDisplayMode.IconAndLabel,
            CornerStyle = UIButtonConfigurationCornerStyle.Capsule,
            BaseBackgroundColor = UIColor.SecondarySystemGroupedBackground,
            BaseForegroundColor = UIColor.Label,
        })
        {
            Target = this,
        };
        var pasting = new UIStackView([paste, new UIView()]);
        var texts = PresetParts.Column([_name, _about, _macros]);
        texts.Spacing = 4;
        _found = [_picture, texts, _use, _keep];
        var content = PresetParts.Column([field, pasting, _problem, .. _found]);
        content.SetCustomSpacing(10, field);
        content.SetCustomSpacing(4, _use);
        PresetParts.Fill(View, content);
        NSLayoutConstraint.ActivateConstraints(
        [
            _text.HeightAnchor.ConstraintEqualTo(HeightOfTheField),
            _hint.TopAnchor.ConstraintEqualTo(field.TopAnchor, 14),
            _hint.LeadingAnchor.ConstraintEqualTo(field.LeadingAnchor, 17),
            _hint.TrailingAnchor.ConstraintEqualTo(field.TrailingAnchor, -17),
            paste.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
        ]);
    }

    public override void ViewWillAppear(bool animated)
    {
        base.ViewWillAppear(animated);
        _follower.Start(_model);
    }

    public override void ViewDidDisappear(bool animated)
    {
        base.ViewDidDisappear(animated);
        _follower.Stop();
    }

    // What was pasted takes the place of what the field held, which may be another code.
    public override void Paste(NSItemProvider[] itemProviders)
    {
        if (itemProviders.FirstOrDefault(one => one.CanLoadObject(typeof(NSString))) is { } provider)
        {
            var model = _model;
            provider.LoadObject<NSString>((text, _) =>
            {
                var pasted = text?.ToString();
                CoreFoundation.DispatchQueue.MainQueue.DispatchAsync(() => model.Text = pasted ?? string.Empty);
            });
        }
    }

    private void Draw()
    {
        if (_text.Text != _model.Text)
        {
            _text.Text = _model.Text;
        }

        _hint.Hidden = _model.Text.Length > 0;
        _problem.Text = _model.Problem;
        _problem.Hidden = _model.Problem.Length == 0;
        var preset = _model.Preset;
        foreach (var view in _found)
        {
            view.Hidden = preset is null;
        }

        if (preset is null || ReferenceEquals(preset, _shown))
        {
            return;
        }

        _shown = preset;
        PresetParts.Show(_picture, preset);
        _name.Text = _model.Name;
        _about.Text = _model.About;
        _macros.Text = string.Join('\n', _model.Macros);
        _macros.Hidden = _model.Macros.Count == 0;
        _use.Configuration = WideButton.Filled(_model.Use?.Text ?? string.Empty);
        _keep.Configuration = WideButton.Plain(_model.Keep?.Text ?? string.Empty);
    }
}
