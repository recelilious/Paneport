// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Library;
using Paneport.Core.Logging;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;

namespace Paneport.Core.ViewModels;

/// <summary>A folder that waits in the Import folder.</summary>
/// <param name="Name">The folder's name.</param>
/// <param name="Path">Its full path.</param>
public sealed record ImportFolderViewModel(string Name, string Path);

/// <summary>A zip that waits in the Import folder.</summary>
/// <param name="Name">The zip's name.</param>
public sealed record ImportZipViewModel(string Name);

/// <summary>
/// The page that brings a game in (docs/design/session-flow.md section 2): the user chooses a
/// folder, then its program and a name, and the files go into the library.
/// </summary>
public sealed partial class ImportViewModel : PageViewModel
{
    private readonly GameServices _games;
    private readonly INavigator _navigator;
    private readonly Func<PageViewModel>? _jitSetup;
    private readonly UnzipServices? _unzip;
    private IPickedFolder? _picked;
    private ImportCandidate? _candidate;

    /// <summary>Creates the page.</summary>
    /// <param name="games">The services of the games.</param>
    /// <param name="navigator">Opens the imported title's page.</param>
    /// <param name="log">The log.</param>
    /// <param name="jitSetup">Makes the JIT setup page, which the imported title's page offers.</param>
    /// <param name="unzip">What unpacks a zip of the Import folder, or null where nothing does.</param>
    public ImportViewModel(
        GameServices games,
        INavigator navigator,
        ILog log,
        Func<PageViewModel>? jitSetup = null,
        UnzipServices? unzip = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(games);
        ArgumentNullException.ThrowIfNull(navigator);
        _games = games;
        _navigator = navigator;
        _jitSetup = jitSetup;
        _unzip = unzip;
    }

    /// <inheritdoc/>
    public override string Header => AddTexts.Header;

    /// <summary>Gets the folders that wait in the Import folder.</summary>
    public ObservableCollection<ImportFolderViewModel> Folders { get; } = [];

    /// <summary>Gets the zips that wait there, as far as this build can unpack them.</summary>
    public ObservableCollection<ImportZipViewModel> Zips { get; } = [];

    /// <summary>Gets the programs of the chosen folder.</summary>
    public ObservableCollection<string> Programs { get; } = [];

    /// <summary>Gets whether this build can ask for a folder outside the app.</summary>
    public bool CanPick => _games.Picker is not null;

    /// <summary>Gets whether no folder waits in the Import folder.</summary>
    public bool HasNoFolders => Folders.Count == 0;

    /// <summary>Gets whether this build can unpack a zip.</summary>
    public bool CanUnzip => _unzip is not null;

    /// <summary>Gets whether this build can receive from a computer.</summary>
    public bool CanReceive => _games.FileReceiver is not null;

    /// <summary>Gets the line about an unfinished transfer from a computer, or an empty text.</summary>
    [ObservableProperty]
    public partial string UnfinishedText { get; private set; } = string.Empty;

    /// <summary>Gets the page that receives from a computer while it is open, or null.</summary>
    [ObservableProperty]
    public partial ReceiveViewModel? Receiving { get; private set; }

    /// <summary>Gets the page that unpacks a zip while it is open, or null.</summary>
    [ObservableProperty]
    public partial UnzipViewModel? Unzipping { get; private set; }

    // Ends once the sheet has read again what a closed receiving page left, or an end that ran as the sheet was opened.
    internal Task Rereading { get; private set; } = Task.CompletedTask;

    /// <summary>Gets whether a folder was chosen and read.</summary>
    [ObservableProperty]
    public partial bool HasCandidate { get; private set; }

    /// <summary>Gets what the chosen folder holds and what the import does with it.</summary>
    [ObservableProperty]
    public partial string CandidateText { get; private set; } = string.Empty;

    /// <summary>Gets or sets the chosen program.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial string? SelectedProgram { get; set; }

    /// <summary>Gets or sets the title's name.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial string Name { get; set; } = string.Empty;

    /// <summary>Gets whether the folder is read or the files are copied now.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ImportCommand))]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets whether the files are copied or moved now.</summary>
    [ObservableProperty]
    public partial bool IsImporting { get; private set; }

    /// <summary>
    /// Gets whether files are copied, moved or unpacked now. The sheet stays then, because nothing else would show that.
    /// </summary>
    public bool IsAtWork => IsImporting || Unzipping is { IsUnpacking: true };

    /// <summary>Gets the program that was chosen beforehand, or null.</summary>
    [ObservableProperty]
    public partial string? LikelyProgram { get; private set; }

    /// <summary>Gets the size of the chosen folder, or an empty text without one.</summary>
    [ObservableProperty]
    public partial string SizeText { get; private set; } = string.Empty;

    /// <summary>Gets the free space of the device, or an empty text while it is not known.</summary>
    [ObservableProperty]
    public partial string FreeSpaceText { get; private set; } = string.Empty;

    /// <summary>Gets whether the files are copied or moved, or an empty text without a folder.</summary>
    [ObservableProperty]
    public partial string WayText { get; private set; } = string.Empty;

    /// <summary>Gets how far the copy is, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>Gets what happened, for the user, or an empty text.</summary>
    [ObservableProperty]
    public partial string Message { get; private set; } = string.Empty;

    /// <summary>Gets the title that was just imported, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasImported))]
    public partial TitleId? Imported { get; private set; }

    /// <summary>Gets whether a title was just imported.</summary>
    public bool HasImported => Imported is not null;

    private bool CanImport => !IsBusy && _candidate is { LacksSpace: false } && SelectedProgram is not null
        && !string.IsNullOrWhiteSpace(Name);

    /// <inheritdoc/>
    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        ListFolders();
        if (_games.FileReceiver is not { } receiver)
        {
            return;
        }

        await receiver.RecoverAsync().WaitAsync(cancellationToken);

        // That can have moved a folder which was complete into the Import folder.
        ListFolders();
        ShowUnfinished();

        // So can the end of a transfer that an earlier sheet left. It can take a while, and the sheet has loaded
        // without it: until then no other one could be opened.
        var atWork = receiver.Transfer.SettleAsync();
        if (!atWork.IsCompleted)
        {
            Rereading = RereadAsync(atWork);
        }
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        CloseReceiving();
        DropUnzipping();

        // A copy that still runs keeps the chosen folder until it ends.
        if (!IsBusy)
        {
            Release();
        }
    }

    [RelayCommand]
    private async Task PickAsync(CancellationToken cancellationToken)
    {
        if (_games.Picker is not { } picker || IsBusy)
        {
            return;
        }

        if (await picker.PickAsync() is not { } picked)
        {
            return;
        }

        Release();
        _picked = picked;
        await ReadAsync(picked.Path, cancellationToken);
    }

    [RelayCommand]
    private void Receive()
    {
        if (_games.FileReceiver is not { } receiver || Receiving is not null || Unzipping is not null || IsBusy)
        {
            return;
        }

        var receiving = new ReceiveViewModel(receiver, Log, CloseReceivingCommand);
        receiving.PropertyChanged += OnReceivingChanged;
        Receiving = receiving;
        receiving.NotifyShown();
    }

    [RelayCommand]
    private void CloseReceiving()
    {
        if (Receiving is not { } receiving)
        {
            return;
        }

        receiving.PropertyChanged -= OnReceivingChanged;
        receiving.NotifyHidden();
        Receiving = null;
        ShowUnfinished();
        Rereading = RereadAsync(receiving.Closing);
    }

    [RelayCommand]
    private void Unzip(ImportZipViewModel zip)
    {
        ArgumentNullException.ThrowIfNull(zip);
        if (_unzip is not { } services || Receiving is not null || Unzipping is not null || IsBusy)
        {
            return;
        }

        var unzipping = new UnzipViewModel(zip.Name, services, CloseUnzippingCommand, Log);
        unzipping.PropertyChanged += OnUnzippingChanged;
        Unzipping = unzipping;
        unzipping.NotifyShown();
    }

    [RelayCommand]
    private void CloseUnzipping()
    {
        if (Unzipping is { IsUnpacking: false })
        {
            DropUnzipping();
            ListFolders();
        }
    }

    [RelayCommand]
    private Task ChooseAsync(ImportFolderViewModel folder, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (IsBusy)
        {
            return Task.CompletedTask;
        }

        Release();
        return ReadAsync(folder.Path, cancellationToken);
    }

    [RelayCommand(CanExecute = nameof(CanImport), IncludeCancelCommand = true)]
    private async Task ImportAsync(CancellationToken cancellationToken)
    {
        if (_candidate is not { } candidate || SelectedProgram is not { } program)
        {
            return;
        }

        IsBusy = true;
        IsImporting = true;
        Progress = 0;
        Message = candidate.Moves ? AddTexts.Moving : AddTexts.Copying;
        try
        {
            // The progress arrives on the thread that made it, the UI thread.
            var progress = new Progress<ImportProgress>(step =>
                Progress = step.TotalBytes > 0 ? (double)step.CopiedBytes / step.TotalBytes : 1);
            Imported = await _games.Importer.ImportAsync(candidate, program, Name, progress, cancellationToken);
            Progress = 1;
            Message = AddTexts.Added(Name.Trim());
            Release();
            ListFolders();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Progress = 0;
            Message = AddTexts.Cancelled;
        }
        catch (ImportException exception)
        {
            Message = exception.Message;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Write(LogLevel.Warning, nameof(ImportViewModel), $"The import failed with {exception.GetType().Name}.");
            Message = AddTexts.ImportFailed(exception.GetType().Name);
        }
        finally
        {
            IsImporting = false;
            IsBusy = false;
        }
    }

    [RelayCommand]
    private Task OpenImportedAsync(CancellationToken cancellationToken)
    {
        if (Imported is not { } id)
        {
            return Task.CompletedTask;
        }

        var title = new Title(id, Name.Trim(), InstallState.Installed, LaunchPath.Unclassified);
        return _navigator.PushAsync(
            new TitleDetailsViewModel(new TitleViewModel(title), Log, _games, _navigator, _jitSetup), cancellationToken);
    }

    private async Task ReadAsync(string folder, CancellationToken cancellationToken)
    {
        IsBusy = true;
        Imported = null;
        Progress = 0;
        Message = AddTexts.ReadingFolder;
        try
        {
            var candidate = await _games.Importer.InspectAsync(folder, cancellationToken);

            // A folder that was read after the page was closed must not be kept.
            cancellationToken.ThrowIfCancellationRequested();
            _candidate = candidate;
            Programs.Clear();
            foreach (var program in candidate.Programs)
            {
                Programs.Add(program);
            }

            Name = candidate.Match?.Name ?? candidate.SuggestedName;
            LikelyProgram = candidate.Match?.Program
                ?? (Programs.Count == 1 ? Programs[0] : Library.LikelyProgram.Of(candidate.Programs, candidate.SuggestedName));
            SelectedProgram = LikelyProgram;
            SizeText = LibraryText.Size(candidate.TotalBytes);
            FreeSpaceText = candidate.FreeBytes is { } free ? LibraryText.Size(free) : string.Empty;
            WayText = candidate.Moves ? AddTexts.FilesAreMoved : AddTexts.FilesAreCopied;
            CandidateText = Describe(candidate);
            HasCandidate = true;
            Message = candidate.LacksSpace
                ? AddTexts.NotEnoughSpaceForGame
                : string.Empty;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Release();
            Message = string.Empty;
        }
        catch (ImportException exception)
        {
            Release();
            Message = exception.Message;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Release();
            Log.Write(LogLevel.Warning, nameof(ImportViewModel), $"Reading a folder failed with {exception.GetType().Name}.");
            Message = AddTexts.FolderUnreadable(exception.GetType().Name);
        }
        finally
        {
            IsBusy = false;
            ImportCommand.NotifyCanExecuteChanged();
        }
    }

    // What arrived goes on as if the player had chosen it.
    private void OnReceivingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReceiveViewModel.Arrived) && Receiving?.Arrived is { } arrived)
        {
            CloseReceiving();
            ListFolders();
            if (arrived.IsZip)
            {
                Unzip(new ImportZipViewModel(arrived.Name));
            }
            else
            {
                _ = ChooseArrivedAsync(new ImportFolderViewModel(arrived.Name, arrived.Path));
            }
        }
    }

    // So does the folder that a zip became.
    private void OnUnzippingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UnzipViewModel.Folder) && Unzipping?.Folder is { } path)
        {
            DropUnzipping();
            ListFolders();
            _ = ChooseArrivedAsync(new ImportFolderViewModel(System.IO.Path.GetFileName(path), path));
        }
    }

    private void DropUnzipping()
    {
        if (Unzipping is { } unzipping)
        {
            unzipping.PropertyChanged -= OnUnzippingChanged;
            unzipping.NotifyHidden();
            Unzipping = null;
        }
    }

    private async Task ChooseArrivedAsync(ImportFolderViewModel folder)
    {
        try
        {
            await ChooseCommand.ExecuteAsync(folder);
        }
        catch (Exception exception)
        {
            var failed = $"Reading what arrived failed with {exception.GetType().Name}.";
            Log.Write(LogLevel.Warning, nameof(ImportViewModel), failed);
        }
    }

    private void ShowUnfinished()
    {
        var status = _games.FileReceiver?.Transfer.Status;
        UnfinishedText = status switch
        {
            { IsEnding: true } => ReceiveTexts.Finishing,

            // What has arrived is listed below.
            { Step: not TransferStep.Done, Name: { } name } =>
                ReceiveTexts.RowUnfinished(name, LibraryText.Size(status.Have), LibraryText.Size(status.Total)),
            _ => string.Empty,
        };
    }

    // What was still written while the server closed counts too, and an end that ran then has moved
    // what arrived into the Import folder.
    private async Task RereadAsync(Task before)
    {
        await before;
        ListFolders();
        ShowUnfinished();
    }

    private void ListFolders()
    {
        Folders.Clear();
        foreach (var path in _games.Importer.ImportableFolders())
        {
            Folders.Add(new ImportFolderViewModel(System.IO.Path.GetFileName(path), path));
        }

        Zips.Clear();
        foreach (var path in CanUnzip ? _games.Importer.ImportableZips() : [])
        {
            Zips.Add(new ImportZipViewModel(System.IO.Path.GetFileName(path)));
        }

        OnPropertyChanged(nameof(HasNoFolders));
    }

    private void Release()
    {
        _picked?.Dispose();
        _picked = null;
        _candidate = null;
        HasCandidate = false;
        CandidateText = string.Empty;
        SelectedProgram = null;
        LikelyProgram = null;
        SizeText = string.Empty;
        FreeSpaceText = string.Empty;
        WayText = string.Empty;
        Programs.Clear();
        ImportCommand.NotifyCanExecuteChanged();
    }

    private static string Describe(ImportCandidate candidate)
    {
        var text = AddTexts.SizeIs(Megabytes(candidate.TotalBytes));
        if (candidate.FreeBytes is { } free)
        {
            text = UiLanguage.Sentences(text, AddTexts.FreeSpaceIs(Megabytes(free)));
        }

        text = UiLanguage.Sentences(text, candidate.Moves ? AddTexts.FilesAreMoved : AddTexts.FilesAreCopied);
        if (candidate.Match is not null)
        {
            text = UiLanguage.Sentences(text, AddTexts.RecordMatches);
        }

        return text;
    }

    private static long Megabytes(long bytes) => bytes / (1024 * 1024);
}
