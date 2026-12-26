// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.About;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The rows of the open-source licenses, one for each component.</summary>
/// <remarks><see cref="LicensesViewModel"/> keeps the rules on reading the notices.</remarks>
public sealed class LicensesPageViewModel : RowsPageViewModel
{
    private readonly LicensesViewModel _licenses;

    internal LicensesPageViewModel(INoticeSource? notices, INavigator navigator, ILog log)
        : base(log) => _licenses = new(notices, navigator, log);

    /// <inheritdoc/>
    public override string Header => LicenseTexts.Header;

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        await _licenses.LoadAsync(cancellationToken);
        if (_licenses.LoadError is not null)
        {
            // The page's own load error is set from this.
            throw new InvalidOperationException("The notices were not read.");
        }

        List<RowViewModel> rows =
        [
            .. _licenses.Components.Select(component => new PlainRowViewModel(
                component.Name,
                RowKind.Page,
                new AsyncRelayCommand(() => _licenses.OpenCommand.ExecuteAsync(component)))
            {
                Detail = component.License,
            }),
        ];
        var footer = rows.Count > 0 ? _licenses.Introduction
            : _licenses.IsPlaceholder ? LicensesViewModel.PlaceholderText
            : _licenses.Message ?? string.Empty;
        Show([new("licenses", string.Empty, rows, footer)]);
    }
}
