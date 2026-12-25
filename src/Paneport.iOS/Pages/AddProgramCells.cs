// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// The row with the field of the program's name.
internal sealed class ProgramNameCell : UICollectionViewListCell
{
    // What the field's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<ImportViewModel?> _model = new();
    private readonly UILabel _label = Styles.Label(Styles.Font(UIFontTextStyle.Body), UIColor.Label);
    private readonly UITextField _field = new()
    {
        Font = Styles.Font(UIFontTextStyle.Body),
        AdjustsFontForContentSizeCategory = true,
        ReturnKeyType = UIReturnKeyType.Done,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private UIStackView? _all;

    // UIKit makes the cells of a registered class.
    public ProgramNameCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(ImportViewModel model)
    {
        _model.Value = model;
        if (_all is null)
        {
            Build();
        }

        var largest = Styles.HasLargestTexts;
        _all!.Axis = largest ? UILayoutConstraintAxis.Vertical : UILayoutConstraintAxis.Horizontal;
        _all.Alignment = largest ? UIStackViewAlignment.Fill : UIStackViewAlignment.Center;
        _field.TextAlignment = largest ? UITextAlignment.Natural : UITextAlignment.Right;

        // Writing the same text again would move the cursor.
        if (_field.Text != model.Name)
        {
            _field.Text = model.Name;
        }
    }

    private void Build()
    {
        IsAccessibilityElement = false;
        _label.Text = TitlePageTexts.Name;
        _label.IsAccessibilityElement = false;
        _label.SetContentHuggingPriority(751, UILayoutConstraintAxis.Horizontal);
        _label.SetContentCompressionResistancePriority(751, UILayoutConstraintAxis.Horizontal);
        _field.AccessibilityLabel = TitlePageTexts.Name;
        var shown = _model;
        _field.EditingChanged += (sender, _) =>
        {
            if (shown.Value is { } model)
            {
                model.Name = ((UITextField)sender!).Text ?? string.Empty;
            }
        };
        _field.ShouldReturn = static field =>
        {
            field.ResignFirstResponder();
            return true;
        };

        _all = new UIStackView([_label, _field])
        {
            Spacing = 12,
            TranslatesAutoresizingMaskIntoConstraints = false,
        };
        ContentView.AddSubview(_all);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _field.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
            _all.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _all.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _all.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 4),
            _all.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -4).Yielding(),
        ]);
    }
}

// The bar of a copy that runs.
internal sealed class CopyProgressCell : UICollectionViewListCell
{
    private readonly UIProgressView _bar = new(UIProgressViewStyle.Default)
    {
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private bool _built;

    // UIKit makes the cells of a registered class.
    public CopyProgressCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(double progress)
    {
        if (!_built)
        {
            Build();
        }

        _bar.Progress = (float)progress;
    }

    private void Build()
    {
        _built = true;
        ContentView.AddSubview(_bar);
        var margins = ContentView.LayoutMarginsGuide;
        NSLayoutConstraint.ActivateConstraints(
        [
            _bar.LeadingAnchor.ConstraintEqualTo(margins.LeadingAnchor),
            _bar.TrailingAnchor.ConstraintEqualTo(margins.TrailingAnchor),
            _bar.TopAnchor.ConstraintEqualTo(ContentView.TopAnchor, 20),
            _bar.BottomAnchor.ConstraintEqualTo(ContentView.BottomAnchor, -20).Yielding(),
        ]);
    }
}
