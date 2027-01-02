// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// The bar at the bottom of a page of the file manager: what is held or runs with its buttons, or what can be done
// with the ticked entries.
internal sealed class FileBarView : UIView
{
    private static readonly string[] s_symbols = ["doc.on.doc", "folder", "square.and.arrow.up", "trash"];

    // What the handlers of the buttons reach, so that they never hold the view.
    private readonly StrongBox<FileBar?> _bar = new();
    private readonly StrongBox<IReadOnlyList<ShelfMenuItem>> _actions = new([]);
    private readonly UILabel _text = Styles.Text(UIFontTextStyle.Subheadline, UIColor.Label);
    private readonly UIButton _cancel;
    private readonly UIButton _put;
    private readonly UIStackView _held;
    private readonly UIStackView _selection = new() { Distribution = UIStackViewDistribution.FillEqually };
    private readonly UIButton[] _buttons = new UIButton[4];

    public FileBarView()
    {
        TranslatesAutoresizingMaskIntoConstraints = false;
        var glass = new UIVisualEffectView(UIGlassEffect.Create(UIGlassEffectStyle.Regular))
        {
            CornerConfiguration = UICornerConfiguration.CreateUniformCorners(UICornerRadius.CreateFixed(26)),
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        AddSubview(glass);
        var bar = _bar;
        _cancel = UIButton.GetButton(UIButtonConfiguration.PlainButtonConfiguration, null);
        _cancel.TouchUpInside += (_, _) => bar.Value?.Cancel.Run();
        _put = UIButton.GetButton(UIButtonConfiguration.FilledButtonConfiguration, null);
        _put.TouchUpInside += (_, _) => bar.Value?.Put?.Run();
        _text.SetContentHuggingPriority(1, UILayoutConstraintAxis.Horizontal);
        _held = new UIStackView([_text, _cancel, _put]) { Spacing = 8, Alignment = UIStackViewAlignment.Center };
        var actions = _actions;
        for (var index = 0; index < _buttons.Length; index++)
        {
            var at = index;
            _buttons[index] = UIButton.GetButton(UIButtonConfiguration.PlainButtonConfiguration, null);
            _buttons[index].TouchUpInside += (_, _) =>
            {
                if (at < actions.Value!.Count)
                {
                    actions.Value[at].Command.Run();
                }
            };
        }

        // Two and two, so that with the largest texts the pairs can stand one below the other.
        _selection.AddArrangedSubview(PairOf(_buttons[0], _buttons[1]));
        _selection.AddArrangedSubview(PairOf(_buttons[2], _buttons[3]));

        var stack = new UIStackView([_held, _selection])
        {
            Axis = UILayoutConstraintAxis.Vertical,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        glass.ContentView.AddSubview(stack);
        NSLayoutConstraint.ActivateConstraints(
        [
            glass.TopAnchor.ConstraintEqualTo(TopAnchor),
            glass.BottomAnchor.ConstraintEqualTo(BottomAnchor),
            glass.LeadingAnchor.ConstraintEqualTo(LeadingAnchor),
            glass.TrailingAnchor.ConstraintEqualTo(TrailingAnchor),
            stack.TopAnchor.ConstraintEqualTo(TopAnchor, 8),
            stack.BottomAnchor.ConstraintEqualTo(BottomAnchor, -8),
            stack.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, 16),
            stack.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -16),
        ]);
        Hidden = true;
    }

    // The buttons of the bar, for the walk.
    public UIButton CancelButton => _cancel;

    public UIButton PutButton => _put;

    public void Show(FileBar? bar, IReadOnlyList<ShelfMenuItem> selection)
    {
        _bar.Value = bar;
        _actions.Value = selection;
        var ticking = selection.Count > 0;
        Hidden = !ticking && bar is null;
        _held.Hidden = ticking || bar is null;
        _selection.Hidden = !ticking;
        for (var index = 0; index < _buttons.Length && index < selection.Count; index++)
        {
            var item = selection[index];
            var configuration = UIButtonConfiguration.PlainButtonConfiguration;
            configuration.Image = UIImage.GetSystemImage(s_symbols[index]);
            configuration.ImagePlacement = NSDirectionalRectEdge.Top;
            configuration.ImagePadding = 4;
            configuration.AttributedTitle = Styles.ButtonTitle(item.Text, Styles.Font(UIFontTextStyle.Caption1));
            configuration.BaseForegroundColor = item.IsDestructive ? UIColor.SystemRed : UIColor.Label;
            _buttons[index].Configuration = configuration;
            _buttons[index].Enabled = item.Command.CanExecute(null);
        }

        // With the largest texts four buttons do not fit beside one another.
        var largest = Styles.HasLargestTexts;
        _selection.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        if (ticking || bar is null)
        {
            return;
        }

        // With the largest texts the buttons stand below what the bar says.
        _held.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _text.Text = bar.Text;
        var cancel = UIButtonConfiguration.PlainButtonConfiguration;
        cancel.Title = bar.CancelText;
        cancel.BaseForegroundColor = UIColor.Label;
        _cancel.Configuration = cancel;
        _cancel.Hidden = bar.CancelText.Length == 0;
        _put.Hidden = bar.Put is null;
        var put = WideButton.Filled(bar.PutText);
        put.ButtonSize = UIButtonConfigurationSize.Medium;
        _put.Configuration = put;
    }

    private static UIStackView PairOf(UIButton first, UIButton second) =>
        new([first, second]) { Distribution = UIStackViewDistribution.FillEqually };
}
