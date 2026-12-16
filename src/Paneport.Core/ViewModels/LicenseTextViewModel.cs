// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using Paneport.Core.About;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The full text of one component of the open-source licenses screen (S9.0.1), in paragraphs, as
/// the notices hold it.
/// </summary>
public sealed partial class LicenseTextViewModel : PageViewModel
{
    /// <summary>What the page says when the component's text is missing.</summary>
    public const string MissingText = "This text is missing from this build.";

    private readonly INoticeSource _notices;

    /// <summary>Creates the page.</summary>
    /// <param name="component">The component.</param>
    /// <param name="notices">The notices that hold its text.</param>
    /// <param name="log">The log.</param>
    public LicenseTextViewModel(NoticeComponent component, INoticeSource notices, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(component);
        ArgumentNullException.ThrowIfNull(notices);
        Component = component;
        _notices = notices;
    }

    /// <inheritdoc/>
    public override string Header => Component.Name;

    /// <summary>Gets the component.</summary>
    public NoticeComponent Component { get; }

    /// <summary>Gets the text's paragraphs: the runs of lines between blank lines, each with its line breaks.</summary>
    public RangeObservableCollection<string> Paragraphs { get; } = [];

    /// <summary>Gets what the page says instead of the text, or null while it shows the text.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>Splits a text into the runs of lines between blank lines, with its line breaks made Unix ones.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The paragraphs, none of them empty.</returns>
    public static IReadOnlyList<string> Split(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var paragraphs = new List<string>();
        var current = new List<string>();
        foreach (var line in text.ReplaceLineEndings("\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                flush();
            }
            else
            {
                current.Add(line.TrimEnd());
            }
        }

        flush();
        return paragraphs;

        void flush()
        {
            if (current.Count > 0)
            {
                paragraphs.Add(string.Join('\n', current));
                current.Clear();
            }
        }
    }

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        var text = await _notices.ReadAsync(Component.Text, cancellationToken);
        if (text is null)
        {
            Message = MissingText;
            Log.Write(LogLevel.Warning, nameof(LicenseTextViewModel), "A notices text is missing.");
            return;
        }

        Paragraphs.ReplaceAll(Split(text));
        Message = null;
    }
}
