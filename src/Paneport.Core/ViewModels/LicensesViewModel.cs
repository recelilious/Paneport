// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.About;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The open-source licenses screen (S9.0.1, C-0003 section 3): the third-party components in the
/// order of the notices index, each of which opens its full text. Without notices, as on the
/// desktop, it shows a placeholder; with an index that is missing or cannot be read, a message.
/// </summary>
public sealed partial class LicensesViewModel : PageViewModel
{
    /// <summary>What the screen says when the build carries no notices at all.</summary>
    public const string PlaceholderText = "This build carries no license notices. The iPhone app lists every component here.";

    /// <summary>What the screen says when the index is missing.</summary>
    public const string MissingText = "The license notices are missing from this build.";

    /// <summary>What the screen says when the index cannot be read.</summary>
    public const string MalformedText = "The license notices of this build cannot be read.";

    private readonly INoticeSource? _notices;
    private readonly INavigator _navigator;

    /// <summary>Creates the screen.</summary>
    /// <param name="notices">The notices, or null where the build carries none.</param>
    /// <param name="navigator">Opens a component's text.</param>
    /// <param name="log">The log.</param>
    public LicensesViewModel(INoticeSource? notices, INavigator navigator, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(navigator);
        _notices = notices;
        _navigator = navigator;
    }

    /// <inheritdoc/>
    public override string Header => "Open-source licenses";

    /// <summary>Gets the components, in the order of the index.</summary>
    public RangeObservableCollection<NoticeComponent> Components { get; } = [];

    /// <summary>Gets whether the build carries no notices, as on the desktop, so that the screen shows <see cref="PlaceholderText"/>.</summary>
    public bool IsPlaceholder => _notices is null;

    /// <summary>Gets what the screen says when the notices cannot be shown, or null while it lists the components or shows the placeholder.</summary>
    [ObservableProperty]
    public partial string? Message { get; private set; }

    /// <summary>Gets whether the screen lists components.</summary>
    [ObservableProperty]
    public partial bool HasComponents { get; private set; }

    /// <summary>Gets what the screen says above the list.</summary>
    public string Introduction { get; } =
        "Paneport contains these components. Each keeps its own license; tap one to read its full text.";

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (_notices is null)
        {
            return;
        }

        var text = await _notices.ReadAsync(NoticeIndex.Path, cancellationToken);
        if (text is null)
        {
            Message = MissingText;
            Log.Write(LogLevel.Warning, nameof(LicensesViewModel), "The notices index is missing.");
            return;
        }

        if (NoticeIndex.Parse(text) is not { Components.Count: > 0 } index)
        {
            Message = MalformedText;
            Log.Write(LogLevel.Warning, nameof(LicensesViewModel), "The notices index cannot be read.");
            return;
        }

        Components.ReplaceAll(index.Components);
        HasComponents = Components.Count > 0;
        Message = null;
    }

    [RelayCommand]
    private Task OpenAsync(NoticeComponent component, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(component);
        return _navigator.PushAsync(new LicenseTextViewModel(component, _notices!, Log), cancellationToken);
    }
}
