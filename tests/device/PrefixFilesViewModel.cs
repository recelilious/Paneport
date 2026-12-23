// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Dock;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;
using Paneport.Core.Security;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels;

namespace Paneport.DeviceTest;

// The page "Prefix files" for step 8 of the L8 gate (docs/design/dock-host.md section 1.8). No page can
// be opened while a game runs, because the game's screen covers the shell, nor after it, because the
// relaunch prompt does. So the lists of a session are armed here before it and taken without a tap. One
// page for the life of the app, since it follows the session from behind that screen. It keeps only
// masked text, in files that a relaunch leaves.
internal sealed partial class PrefixFilesViewModel : PageViewModel
{
    public const string Description =
        "Lists which files lie in a prefix, by place, name, size and time, for step 8 of the L8 gate. Of the files only Paneport's own list of the template's files is opened, and names that can tell a person, an account or a machine are masked. Read the text before you send it. "
        + "No page can be opened while a game runs or after it, so the two lists of a session take themselves. Choose here how many seconds after the session began the first one is taken, then start the game.";

    public const string NotArmed = "Not armed.";
    public const string SessionUsed = "This run of Paneport has used its session. Close Paneport, open it again and arm the lists before the game.";
    public const string NoLaunchFlow = "This build cannot start games, so there is no session to follow.";
    public const string Listing = "Listing the files.";
    public const string Cancelled = "Cancelled.";
    public const string NothingYet = "No list yet.";

    // What the page shows of a text; the button copies all of it.
    internal const int ShownLines = 150;

    private readonly GameSessionController? _controller;
    private readonly PrefixFileLister _lister;
    private readonly string _prefixesFolder;
    private readonly PersonalDataRedactor _redactor;
    private readonly IReadOnlyList<string> _devices;
    private readonly Func<CancellationToken, Task<SavedAccountName>> _readAccount;
    private readonly EvidenceStore _store;
    private readonly Func<string, Task> _share;
    private readonly string _build;
    private readonly TimeProvider _time;
    private IReadOnlyList<string> _files = [];
    private int _shown;
    private Session? _session;
    private CancellationTokenSource? _listing;

    public PrefixFilesViewModel(
        GameSessionController? controller,
        PrefixFileLister lister,
        string prefixesFolder,
        PersonalDataRedactor redactor,
        IReadOnlyList<string> devices,
        Func<CancellationToken, Task<SavedAccountName>> readAccount,
        EvidenceStore store,
        Func<string, Task> share,
        string build,
        TimeProvider time,
        ILog log)
        : base(log)
    {
        _controller = controller;
        _lister = lister;
        _prefixesFolder = prefixesFolder;
        _redactor = redactor;
        _devices = devices;
        _readAccount = readAccount;
        _store = store;
        _share = share;
        _build = build;
        _time = time;
        Status = controller is null ? NoLaunchFlow : NotArmed;
        if (controller is not null)
        {
            controller.PropertyChanged += OnLaunchChanged;
        }
    }

    // The seconds that the page offers. Valve's client goes on writing while it runs, so a later list
    // shows more, and one that comes after the session's end shows nothing.
    public static IReadOnlyList<int> Delays { get; } = [30, 60, 120, 300];

    public override string Header => "Prefix files";

    [ObservableProperty]
    public partial string Status { get; private set; }

    // The whole masked text of the list that the page shows, or an empty text.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Preview))]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    public partial string Text { get; private set; } = string.Empty;

    // The names of the prefixes' folders, for the lists that are taken by hand.
    [ObservableProperty]
    public partial IReadOnlyList<string> Prefixes { get; private set; } = [];

    // The seconds that are armed, or null.
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand))]
    public partial int? Armed { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CancelCommand), nameof(ListNowCommand))]
    public partial bool IsListing { get; private set; }

    public string Preview
    {
        get
        {
            if (Text.Length == 0)
            {
                return NothingYet;
            }

            var lines = Text.TrimEnd('\n').Split('\n');
            return lines.Length <= ShownLines
                ? string.Join('\n', lines)
                : string.Join('\n', lines.Take(ShownLines))
                    + string.Create(CultureInfo.InvariantCulture, $"\nand {lines.Length - ShownLines} more lines, which the copied or shared text has.");
        }
    }

    // The lists of the session, for the tests: it ends once the second one is written.
    internal Task Work { get; private set; } = Task.CompletedTask;

    private bool RunsNow => _controller?.Phase is GameLaunchPhase.Launching or GameLaunchPhase.Running;

    private bool CanCancel => Armed is not null || IsListing;

    private bool CanListNow => !IsListing;

    private bool CanShare => Text.Length > 0;

    private bool CanShowOlder => _files.Count > 1;

    protected override async Task OnLoadAsync(CancellationToken cancellationToken)
    {
        Prefixes = await Task.Run(NamesOfPrefixes, cancellationToken);
        await ShowAsync(0, cancellationToken);
    }

    [RelayCommand]
    private void Arm(int seconds)
    {
        if (_controller is null)
        {
            return;
        }

        if (_controller.SessionUsed)
        {
            Status = SessionUsed;
            return;
        }

        Armed = seconds;
        Status = string.Create(
            CultureInfo.InvariantCulture,
            $"Armed. The game's prefix is listed {seconds} s after its session began, and again once the session ended and the cleanup is done. "
            + $"Play longer than that. After the game, wait ten seconds before you tap Close Paneport, then open Paneport and this page again for the text.");
    }

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel()
    {
        if (_listing is { } listing)
        {
            listing.Cancel();
        }
        else if (_session is null)
        {
            Armed = null;
            Status = Cancelled;
        }
    }

    // A list outside a session that this page follows: before the first one, and after the sign-out.
    [RelayCommand(CanExecute = nameof(CanListNow))]
    private async Task ListNowAsync(string prefix)
    {
        using var cancellation = new CancellationTokenSource();
        _listing = cancellation;
        IsListing = true;
        Status = Listing;
        try
        {
            var list = await _lister.ListAsync(Path.Combine(_prefixesFolder, prefix), cancellation.Token);
            LogCounts("by hand", list);
            string[] heading = [.. Heading(prefix), "Taken by hand, not by the clock of a session."];
            await WriteAsync(known => PrefixFileReport.OfOne(heading, list, _redactor, known));
            Status = "Listed. " + (Armed is null ? NotArmed : "The lists of the next session are still armed.");
        }
        catch (OperationCanceledException)
        {
            Status = Cancelled;
        }
        catch (Exception exception)
        {
            Fail(exception);
        }
        finally
        {
            _listing = null;
            IsListing = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanShare))]
    private Task ShareAsync() => _shown < _files.Count ? _share(_files[_shown]) : Task.CompletedTask;

    // The next older text, and after the oldest the newest again.
    [RelayCommand(CanExecute = nameof(CanShowOlder))]
    private Task ShowOlderAsync() => ShowAsync((_shown + 1) % Math.Max(1, _files.Count), CancellationToken.None);

    private void OnLaunchChanged(object? sender, PropertyChangedEventArgs change)
    {
        if (change.PropertyName != nameof(GameSessionController.Phase) || Armed is not { } seconds)
        {
            return;
        }

        switch (_controller!.Phase)
        {
            case GameLaunchPhase.Launching when _controller.Config is { } config:
                _session = new Session(config.PrefixName, seconds, _time.GetUtcNow(), config.Program == DockLaunchRequest.Program);
                _session.First = TakeFirstAsync(_session);
                break;
            case GameLaunchPhase.Ended when _session is { } session:
                Work = TakeSecondAsync(session);
                break;
            case GameLaunchPhase.Ended:
                Armed = null;
                Status = "The session did not start, so no list was taken.";
                break;
            default:
                break;
        }
    }

    private async Task TakeFirstAsync(Session session)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(session.Seconds), _time, session.Ended.Token);
        }
        catch (OperationCanceledException)
        {
            session.Notes.Add(string.Create(
                CultureInfo.InvariantCulture, $"The session ended before {session.Seconds} s had passed, so there is no list from during it."));
            return;
        }

        // The stop blocks the UI thread, so a time that passes during it gets here after the cleanup.
        if (!RunsNow)
        {
            session.Notes.Add(string.Create(
                CultureInfo.InvariantCulture, $"The session was ending when {session.Seconds} s had passed, so there is no list from during it."));
            return;
        }

        try
        {
            var list = await _lister.ListAsync(Path.Combine(_prefixesFolder, session.Prefix), CancellationToken.None);
            session.During = list;
            LogCounts("during the session", list);
            if (!RunsNow)
            {
                session.Notes.Add("The session ended while the first list was taken, so that list can miss what the cleanup deleted.");
                return;
            }

            // Written at once, so that a crash of the game does not lose it.
            session.FirstFile = await WriteAsync(known => ReportOf(session, null, known));
        }
        catch (Exception exception)
        {
            session.Notes.Add($"The first list failed with {exception.GetType().Name}.");
            Fail(exception);
        }
    }

    // The phase is Ended only after the cleanup, if one ran.
    private async Task TakeSecondAsync(Session session)
    {
        session.Cleanup = Describe(_controller!.Cleanup);
        await session.Ended.CancelAsync();
        await session.First;
        try
        {
            var after = await _lister.ListAsync(Path.Combine(_prefixesFolder, session.Prefix), CancellationToken.None);
            LogCounts("after the session", after);
            _ = await WriteAsync(known => ReportOf(session, after, known));
            if (session.FirstFile is { } first)
            {
                File.Delete(first);
                SetFiles(_store.List());
            }

            Status = "The two lists of the session are written.";
        }
        catch (Exception exception)
        {
            Fail(exception);
        }

        Armed = null;
    }

    private string ReportOf(Session session, PrefixFileList? after, PrefixKnownNames known)
    {
        string[] heading =
        [
            .. Heading(session.Prefix),
            string.Create(
                CultureInfo.InvariantCulture,
                $"Session: {(session.IsDock ? "Dock path" : "not the Dock path")}, began at {session.Began.UtcDateTime:yyyy-MM-dd'T'HH:mm:ss'Z'}, first list asked for {session.Seconds} s later."),
            session.Cleanup,
            .. session.Notes,
        ];
        return PrefixFileReport.OfSession(heading, session.During, after, _redactor, known);
    }

    private static string Describe(SessionCleanup cleanup) => cleanup.State switch
    {
        SessionCleanupState.Ran => string.Create(
            CultureInfo.InvariantCulture,
            $"Cleanup: ran before the second list. Files deleted {cleanup.Counts.Deleted}, skipped {cleanup.Counts.Skipped}, failed {cleanup.Counts.Failed}."),
        SessionCleanupState.Threw => "Cleanup: it failed with an exception, so what it deleted is not known.",
        _ => "Cleanup: NONE RAN, because the session could not be stopped. A file of the login state can still be there.",
    };

    // A prefix of its own has the title's name, which can be one that the player typed.
    private string[] Heading(string prefix) =>
    [
        "Files of a prefix, by place and name. Only Paneport's own list of the template's files was opened.",
        $"Build: {_build}",
        $"Prefix: {(prefix is PrefixNames.Shared or DockTry.PrefixName ? prefix : "a title's own")}",
    ];

    // Writes a text to a file and shows it. The text is made on a worker thread: a prefix has thousands of
    // files. The account's name is read for this text only, and nothing here keeps it.
    private async Task<string> WriteAsync(Func<PrefixKnownNames, string> make)
    {
        SavedAccountName account;
        try
        {
            account = await _readAccount(CancellationToken.None);
        }
        catch (Exception exception)
        {
            Log.Write(LogLevel.Warning, nameof(PrefixFilesViewModel), $"Reading the saved account name failed with {exception.GetType().Name}.");
            account = SavedAccountName.Unreadable;
        }

        var text = await Task.Run(() => make(new PrefixKnownNames(account, _devices)));
        var path = await _store.WriteAsync(text, _time.GetUtcNow(), CancellationToken.None);
        SetFiles(_store.List());
        _shown = 0;
        Text = text;
        return path;
    }

    private async Task ShowAsync(int index, CancellationToken cancellationToken)
    {
        SetFiles(await Task.Run(_store.List, cancellationToken));
        _shown = index < _files.Count ? index : 0;
        Text = _files.Count == 0 ? string.Empty : await File.ReadAllTextAsync(_files[_shown], cancellationToken);
    }

    private void SetFiles(IReadOnlyList<string> files)
    {
        _files = files;
        ShowOlderCommand.NotifyCanExecuteChanged();
    }

    // The prefixes, by the rule of the prefix installer's names; an install that was cut short is none.
    private string[] NamesOfPrefixes() => !Directory.Exists(_prefixesFolder)
        ? []
        : [.. Directory.GetDirectories(_prefixesFolder)
            .Select(path => Path.GetFileName(path))
            .Where(name => name.All(character => char.IsAsciiLetterOrDigit(character) || character == '-'))
            .Order(StringComparer.Ordinal)];

    private void LogCounts(string when, PrefixFileList list) => Log.Write(
        LogLevel.Information,
        nameof(PrefixFilesViewModel),
        string.Create(
            CultureInfo.InvariantCulture,
            $"Listed a prefix's files {when} (folder {list.State}, entries {list.Count}, unreadable {list.Unreadable}, limit reached {list.Limit is not null})."));

    private void Fail(Exception exception)
    {
        Status = $"The list failed with {exception.GetType().Name}.";
        Log.Write(LogLevel.Error, nameof(PrefixFilesViewModel), $"Listing a prefix's files failed with {exception.GetType().Name}.");
    }

    // The session that the page follows, from its start to the second list.
    private sealed class Session(string prefix, int seconds, DateTimeOffset began, bool isDock)
    {
        public string Prefix { get; } = prefix;

        public int Seconds { get; } = seconds;

        public DateTimeOffset Began { get; } = began;

        public bool IsDock { get; } = isDock;

        public List<string> Notes { get; } = [];

        public CancellationTokenSource Ended { get; } = new();

        public Task First { get; set; } = Task.CompletedTask;

        public PrefixFileList? During { get; set; }

        public string? FirstFile { get; set; }

        public string Cleanup { get; set; } = "Cleanup: not yet, the session still runs.";
    }
}
