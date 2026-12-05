// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Paneport.UI.Controls;

/// <summary>
/// A button that copies a text to the clipboard, such as a gate's summary for the evidence record
/// (S2.0.2). For a moment after a tap its label says whether the text went to the clipboard.
/// </summary>
public sealed class CopyTextButton : Button
{
    /// <summary>The label that a button has unless it is given another.</summary>
    public const string SummaryLabel = "Copy summary";

    private static readonly TimeSpan s_outcomeShown = TimeSpan.FromSeconds(3);

    private readonly string _label = SummaryLabel;
    private IDisposable? _restore;

    /// <summary>Creates the button.</summary>
    public CopyTextButton()
    {
        Content = _label;
        Click += OnCopyAsync;
    }

    /// <summary>Gets the button's label, which it takes again a moment after a tap.</summary>
    public string Label
    {
        get => _label;
        init => Content = _label = value;
    }

    /// <summary>Gets or sets what gives the text at each tap; null or an empty text copies nothing.</summary>
    public Func<string?>? TextToCopy { get; set; }

    /// <inheritdoc />
    protected override Type StyleKeyOverride => typeof(Button);

    private async void OnCopyAsync(object? sender, RoutedEventArgs e)
    {
        string outcome;
        try
        {
            if (TextToCopy?.Invoke() is not { Length: > 0 } text)
            {
                outcome = "Nothing to copy yet";
            }
            else if (TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard)
            {
                outcome = "No clipboard here";
            }
            else
            {
                await clipboard.SetTextAsync(text);
                outcome = "Copied";
            }
        }
        catch (Exception exception)
        {
            outcome = $"Copy failed ({exception.GetType().Name})";
        }

        _restore?.Dispose();
        Content = outcome;
        _restore = DispatcherTimer.RunOnce(() => Content = _label, s_outcomeShown);
    }
}
