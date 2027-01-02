// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Compat;
using Paneport.Core.Files;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>What the sheet that adds a program needs to unpack a zip.</summary>
/// <param name="Files">The file manager, which unpacks and deletes.</param>
/// <param name="Defaults">Where the language of the programs is kept, which names in an old zip follow.</param>
/// <param name="Dispatcher">Runs what the page shows on the UI thread.</param>
public sealed record UnzipServices(FileManager Files, IUserDefaultsStore Defaults, IUiDispatcher Dispatcher);

/// <summary>
/// The page that unpacks a zip of the Import folder beside it and then deletes it (docs/design/receiving.md
/// section 8). The file manager does both: the folder is there whole or not at all, and the zip goes only after it.
/// </summary>
public sealed partial class UnzipViewModel : PageViewModel
{
    private readonly UnzipServices _services;
    private readonly ICommand _close;
    private readonly ShelfMenuItem _unpack;
    private readonly ShelfMenuItem _again;
    private readonly ShelfMenuItem _cancel;

    // There while the zip is read.
    private CancellationTokenSource? _reading;
    private bool _shown;
    private FileLocation? _zip;
    private FilePlan? _plan;

    /// <summary>Creates the page.</summary>
    /// <param name="name">The zip's name in the Import folder.</param>
    /// <param name="services">What it needs.</param>
    /// <param name="close">Closes the page.</param>
    /// <param name="log">The log.</param>
    public UnzipViewModel(string name, UnzipServices services, ICommand close, ILog log)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(close);
        Name = name;
        _services = services;
        _close = close;
        _unpack = new(UnzipTexts.UnzipAndGoOn, UnpackCommand);
        _again = new(CommonTexts.TryAgain, ReadCommand);
        _cancel = new(CommonTexts.Cancel, UnpackCancelCommand);
    }

    /// <inheritdoc/>
    public override string Header => UnzipTexts.Header;

    /// <summary>Gets the zip's name.</summary>
    public string Name { get; }

    /// <summary>Gets where the page stands. Everything below follows it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsUnpacking))]
    public partial UnzipStep Step { get; private set; }

    /// <summary>Gets whether it is being unpacked, when the page must not be left.</summary>
    public bool IsUnpacking => Step == UnzipStep.Unpacking;

    /// <summary>Gets the sentence of the step.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; } = UnzipTexts.Reading;

    /// <summary>Gets the button of the step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? Button { get; private set; }

    /// <summary>Gets the line below the button, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>Gets how much is unpacked, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets how much is unpacked, in words, or an empty text.</summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the full path of the folder that the zip became, once it is there whole; otherwise null.
    /// </summary>
    [ObservableProperty]
    public partial string? Folder { get; private set; }

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _shown = true;
        _ = ReadAsync();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _shown = false;
        _reading?.Cancel();
        UnpackCommand.Cancel();
    }

    [RelayCommand]
    private void Leave()
    {
        // Nothing else would show that it goes on.
        if (!IsUnpacking)
        {
            _close.Execute(null);
        }
    }

    // Also after the player freed some space.
    [RelayCommand]
    private async Task ReadAsync()
    {
        if (!_shown || _reading is not null)
        {
            return;
        }

        using var reading = new CancellationTokenSource();
        _reading = reading;
        Apply(UnzipStep.Reading, UnzipTexts.Reading);
        try
        {
            await PlanAsync(reading.Token);
        }
        catch (OperationCanceledException) when (reading.IsCancellationRequested)
        {
            // The page is gone.
        }
        catch (Exception exception)
        {
            Refuse(FileTexts.FailedWithType(exception.GetType().Name));
        }
        finally
        {
            _reading = null;
        }
    }

    private async Task PlanAsync(CancellationToken cancellationToken)
    {
        var files = _services.Files;
        if (await files.ImportedAsync(cancellationToken) is not { } place)
        {
            Refuse(FileTexts.Refusal(FileProblem.NotThere));
            return;
        }

        _zip = new FileLocation(place, Name);
        var language = (await _services.Defaults.LoadAsync(cancellationToken)).Play?.Locale;
        var plan = await files.PlanUnzipAsync(_zip, language, cancellationToken);
        if (plan.Refusal is { } refusal)
        {
            Refuse(refusal.Text);
            return;
        }

        var missing = await Task.Run(() => files.ShortOf(plan), cancellationToken);
        _plan = plan;
        if (missing > 0)
        {
            Apply(UnzipStep.NoRoom, UnzipTexts.NoRoom(LibraryText.Size(missing)), _again);
            return;
        }

        Apply(UnzipStep.Ready, UnzipTexts.Takes(LibraryText.Size(plan.Bytes)), _unpack, UnzipTexts.ZipGoes);
    }

    [RelayCommand(IncludeCancelCommand = true)]
    private async Task UnpackAsync(CancellationToken cancellationToken)
    {
        if (_plan is not { } plan || _zip is not { } zip)
        {
            return;
        }

        Apply(UnzipStep.Unpacking, UnzipTexts.Unpacking);
        Show(new FileProgress(0, plan.Bytes));
        FileResult result;
        try
        {
            result = await _services.Files.RunAsync(plan, FileAnswer.None, new Reports(this), cancellationToken);
        }
        catch (OperationCanceledException)
        {
            // Nothing was changed.
            await ReadAsync();
            return;
        }

        if (result.Refusal is { } refusal)
        {
            // The room can be gone since the plan. Read again, the page says how much is missing.
            if (refusal.Problem == FileProblem.NoSpace)
            {
                await ReadAsync();
            }
            else
            {
                Refuse(refusal.Text);
            }

            return;
        }

        await DeleteAsync(zip);
        Folder = result.Folder;
    }

    // A zip that cannot be deleted stays in the sheet's list. Its contents are there, so the player goes on all the
    // same.
    private async Task DeleteAsync(FileLocation zip)
    {
        var plan = await _services.Files.PlanDeleteAsync([zip], CancellationToken.None);
        var result = await _services.Files.RunAsync(plan, FileAnswer.None, null, CancellationToken.None);
        if (result.Refusal is { } refusal)
        {
            Log.Write(LogLevel.Warning, nameof(UnzipViewModel), $"The zip stays ({refusal.Problem}).");
        }
    }

    private void Refuse(string text) => Apply(UnzipStep.Refused, text, _again);

    private void Show(FileProgress progress)
    {
        if (!IsUnpacking)
        {
            return;
        }

        Progress = progress.Total > 0 ? Math.Min(1, (double)progress.Done / progress.Total) : 0;
        ProgressText = UnzipTexts.Progress(LibraryText.Size(progress.Done), LibraryText.Size(progress.Total));
        Button = progress.CanCancel ? _cancel : null;
    }

    // The step last, so that whoever follows it finds the rest in place.
    private void Apply(UnzipStep step, string text, ShelfMenuItem? button = null, string note = "")
    {
        Text = text;
        Button = button;
        Note = note;
        Progress = 0;
        ProgressText = string.Empty;
        Step = step;
    }

    // The file manager reports from its worker thread, for each piece of a file. Only news is posted: another
    // thousandth, or that a cancel is not taken any more.
    private sealed class Reports(UnzipViewModel page) : IProgress<FileProgress>
    {
        private (int Share, bool CanCancel) _last = (0, true);

        public void Report(FileProgress value)
        {
            var news = (value.Total > 0 ? (int)(value.Done * 1000d / value.Total) : 0, value.CanCancel);
            if (news != _last)
            {
                _last = news;
                page._services.Dispatcher.Post(() => page.Show(value));
            }
        }
    }
}
