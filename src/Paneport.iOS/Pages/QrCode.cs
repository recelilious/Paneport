// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreAnimation;
using CoreImage;
using Foundation;
using UIKit;

namespace Paneport.IOS.Pages;

// A QR code on white in both looks, because a scanner wants dark squares on a light ground.
internal sealed class QrCode : UIView
{
    private const int Edge = 16;
    private const int Side = 240;

    private readonly UIImageView _image = new()
    {
        ContentMode = UIViewContentMode.ScaleAspectFit,
        TranslatesAutoresizingMaskIntoConstraints = false,
    };

    private string? _text;

    public QrCode(string label)
    {
        BackgroundColor = UIColor.White;
        Layer.CornerRadius = Edge;
        IsAccessibilityElement = true;
        AccessibilityLabel = label;
        AccessibilityTraits = UIAccessibilityTrait.Image;

        // One point of the picture is one square of the code, so it is enlarged without a blur.
        _image.Layer.MagnificationFilter = CALayer.FilterNearest;
        AddSubview(_image);
        NSLayoutConstraint.ActivateConstraints(
        [
            _image.WidthAnchor.ConstraintEqualTo(Side),
            _image.HeightAnchor.ConstraintEqualTo(Side),
            _image.LeadingAnchor.ConstraintEqualTo(LeadingAnchor, Edge),
            _image.TrailingAnchor.ConstraintEqualTo(TrailingAnchor, -Edge),
            _image.TopAnchor.ConstraintEqualTo(TopAnchor, Edge),
            _image.BottomAnchor.ConstraintEqualTo(BottomAnchor, -Edge),
        ]);
    }

    // Steam replaces the text every few seconds.
    public void Show(string? text)
    {
        if (text == _text)
        {
            return;
        }

        _text = text;
        _image.Image = string.IsNullOrEmpty(text) ? null : Draw(text);
    }

    private static UIImage? Draw(string text)
    {
        using var code = new CIQRCodeGenerator
        {
            Message = NSData.FromString(text, NSStringEncoding.UTF8),
            CorrectionLevel = "M",
        };
        if (code.OutputImage is not { } squares)
        {
            return null;
        }

        using var context = CIContext.Create();
        using var picture = context.CreateCGImage(squares, squares.Extent);
        return picture is null ? null : UIImage.FromImage(picture);
    }
}
