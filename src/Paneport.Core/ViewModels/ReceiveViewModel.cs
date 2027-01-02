// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Diagnostics.CodeAnalysis;
using System.Windows.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Receiving;
using Paneport.Core.Sessions;
using Paneport.Core.ViewModels.Shelf;

namespace Paneport.Core.ViewModels;

/// <summary>What has arrived whole in the Import folder.</summary>
/// <param name="Name">The name of the folder or the zip.</param>
/// <param name="Path">Its full path.</param>
/// <param name="IsZip">Whether it is a zip.</param>
public sealed record ArrivedFiles(string Name, string Path, bool IsZip);

/// <summary>
/// The page that receives a game from a computer. The phone listens only while this page is shown
/// and the app is in front. The page looks at the server and the transfer once a second, and
/// nothing it does waits on the UI thread.
/// </summary>
[SuppressMessage("Design", "CA1001", Justification = "The page stops its timer and releases its hold when hidden.")]
public sealed partial class ReceiveViewModel : PageViewModel, IQuestionSource
{
    private static readonly TimeSpan s_look = TimeSpan.FromSeconds(1);

    // A browser that sends or waits is heard every few seconds.
    private static readonly TimeSpan s_silence = TimeSpan.FromSeconds(10);

    // A browser that asks and has sent nothing for this long does not hold the folder any more, or
    // it waits for the player.
    private static readonly TimeSpan s_idle = TimeSpan.FromSeconds(20);

    // How long the browser may take to hear that all has arrived, before the page goes on without
    // that.
    private static readonly TimeSpan s_toldBound = TimeSpan.FromSeconds(5);

    // Nobody sends for this long: the screen may go dark again.
    private static readonly TimeSpan s_awakeBound = TimeSpan.FromMinutes(10);

    private readonly FileReceiver _receiver;
    private readonly ICommand? _close;
    private readonly FileReceiverOptions _options;
    private readonly RateWindow _rate;
    private readonly ShelfMenuItem _newCode;
    private readonly ShelfMenuItem _sendAgain;
    private readonly ShelfMenuItem _notNow;
    private readonly ShelfMenuItem _receiveAgain;
    private readonly ShelfMenuItem _delete;

    // There while the page is shown.
    private ITimer? _timer;

    // Rises when the page is shown and hidden, so that what was begun before does not count after.
    private int _showing;
    private IDisposable? _awake;
    private (ReceiveStep Step, ReceiveServerState State, long Have) _seen;
    private long _changed;

    // The address that the server listens on or is about to, and the one on which no port could be
    // opened.
    private LocalAddress? _listensOn;
    private LocalAddress? _refused;
    private bool _opening;

    // The address as the page showed it last, and whether it changed since a computer was
    // connected.
    private string? _shownAddress;
    private bool _moved;

    private bool _away;

    // Whether the transfer waits for room or for an answer, or does its last step. And from when
    // the browser's silence counts at the earliest: the app came back, or that wait ended.
    private bool _waits;
    private long _resumed;
    private long? _doneSince;

    // The list of the question about a changed folder, which is the one that the player answers.
    private int _question;

    // What the question before a deletion says, or an empty text without a button that deletes.
    private string _deletes = string.Empty;

    // The list whose bytes the speed counts, and how many it had at the last look.
    private int _list;
    private long _have;

    /// <summary>Creates the page.</summary>
    /// <param name="receiver">What receives, the one of the app.</param>
    /// <param name="log">The log.</param>
    /// <param name="close">Closes the page, once the player leaves it.</param>
    public ReceiveViewModel(FileReceiver receiver, ILog log, ICommand? close = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(receiver);
        _receiver = receiver;
        _close = close;
        _options = receiver.Options;
        _rate = new RateWindow(_options.Time);
        _newCode = new(ReceiveTexts.NewCode, NewCodeCommand);
        _sendAgain = new(ReceiveTexts.SendAgain, SendAgainCommand);
        _notNow = new(ReceiveTexts.NotNow, NotNowCommand);
        _receiveAgain = new(ReceiveTexts.ReceiveAgain, ReceiveAgainCommand);
        _delete = new(ReceiveTexts.DeleteArrived, AskToDeleteCommand, IsDestructive: true);
        Apply(new View(ReceiveStep.Opening, ReceiveTexts.Opening));
    }

    /// <inheritdoc/>
    public override string Header => ReceiveTexts.Header;

    /// <summary>Gets where the page stands. Everything below follows it.</summary>
    [ObservableProperty]
    public partial ReceiveStep Step { get; private set; }

    /// <summary>Gets the sentence of the state.</summary>
    [ObservableProperty]
    public partial string Text { get; private set; } = string.Empty;

    /// <summary>Gets the smaller line, or an empty text.</summary>
    [ObservableProperty]
    public partial string Note { get; private set; } = string.Empty;

    /// <summary>
    /// Gets what to look at when the address does not open, while the phone waits, or an empty
    /// text.
    /// </summary>
    [ObservableProperty]
    public partial string Help { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the address to type on the computer while the phone waits, or an empty text.
    /// </summary>
    [ObservableProperty]
    public partial string Address { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the six digits to type on the computer while the phone waits, or an empty text.
    /// </summary>
    [ObservableProperty]
    public partial string Code { get; private set; } = string.Empty;

    /// <summary>Gets the line about an unfinished transfer, or an empty text.</summary>
    [ObservableProperty]
    public partial string UnfinishedText { get; private set; } = string.Empty;

    /// <summary>
    /// Gets the name of the folder or the zip that is under way, or an empty text.
    /// </summary>
    [ObservableProperty]
    public partial string Name { get; private set; } = string.Empty;

    /// <summary>Gets how much has arrived, from 0 to 1.</summary>
    [ObservableProperty]
    public partial double Progress { get; private set; }

    /// <summary>
    /// Gets how much has arrived and how long the rest takes, in words, or an empty text.
    /// </summary>
    [ObservableProperty]
    public partial string ProgressText { get; private set; } = string.Empty;

    /// <summary>Gets the main button of the step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? MainButton { get; private set; }

    /// <summary>Gets the other button of the step, or null.</summary>
    [ObservableProperty]
    public partial ShelfMenuItem? SecondButton { get; private set; }

    /// <summary>Gets whether leaving the page would stop files that arrive, so that it asks first.</summary>
    [ObservableProperty]
    public partial bool AsksToLeave { get; private set; }

    /// <inheritdoc/>
    [ObservableProperty]
    public partial TitleQuestion? Question { get; private set; }

    /// <summary>
    /// Gets the folder or the zip that has arrived whole, once the sheet can go on with it; otherwise null.
    /// </summary>
    [ObservableProperty]
    public partial ArrivedFiles? Arrived { get; private set; }

    // Ends once the server of a page that was hidden is closed and its question is dropped. It
    // never fails.
    internal Task Closing { get; private set; } = Task.CompletedTask;

    // Ends once the question for the free space that is under way is answered. It never fails.
    internal Task AskingForRoom { get; private set; } = Task.CompletedTask;

    private bool IsInBackground => _options.Presence is { Current: AppPresence.Background };

    /// <inheritdoc/>
    protected override void OnShown()
    {
        if (_timer is not null)
        {
            return;
        }

        var showing = ++_showing;

        // What arrived while no page was open waits in the Import folder, which the sheet lists.
        _receiver.Transfer.ForgetArrival();
        Arrived = null;
        _away = IsInBackground;
        _awake = _options.Awake?.Hold();
        _changed = _options.Time.GetTimestamp();
        if (_options.Presence is { } presence)
        {
            presence.Changed += OnPresenceChanged;
        }

        _timer = _options.Time.CreateTimer(_ => PostLook(showing), null, s_look, s_look);
        Look();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        if (_timer is not { } timer)
        {
            return;
        }

        _showing++;
        Question = null;
        timer.Dispose();
        _timer = null;
        if (_options.Presence is { } presence)
        {
            presence.Changed -= OnPresenceChanged;
        }

        _awake?.Dispose();
        _awake = null;
        _listensOn = null;
        _opening = false;

        // The sockets are closed when this returns. Leaving the page ends the session.
        var closing = _receiver.Server.CloseAsync();
        _receiver.Server.NewCode();
        Closing = LeaveAsync(closing);
    }

    private void PostLook(int showing) => _options.Dispatcher.Post(() =>
    {
        if (showing == _showing)
        {
            Look();
            AskForRoom();
        }
    });

    // While room is missing the page asks for it itself: the computer may be gone, and then nobody
    // else would. One question at a time.
    private void AskForRoom()
    {
        if (AskingForRoom.IsCompleted && _receiver.Transfer.Status.Short > 0)
        {
            AskingForRoom = AskForRoomAsync(_showing);
        }
    }

    // Off the UI thread, which a slow volume must not hold.
    private async Task AskForRoomAsync(int showing)
    {
        try
        {
            var seen = await Task.Run(_receiver.Transfer.Look);
            if (showing == _showing && seen.Short == 0)
            {
                Look();
            }
        }
        catch (Exception exception)
        {
            Warn("Asking for the free space", exception);
        }
    }

    private void OnPresenceChanged(object? sender, EventArgs e)
    {
        // Closed here and not in a post: iOS suspends the app soon after.
        if (IsInBackground)
        {
            _away = true;
            StopListening();
            return;
        }

        if (_away)
        {
            _away = false;
            _resumed = _options.Time.GetTimestamp();
        }

        Look();
    }

    private void Look()
    {
        if (_timer is null || IsInBackground)
        {
            return;
        }

        var arrived = Follow();
        KeepScreenOn();

        // Last, because whoever hears of it closes this page.
        if (arrived is not null)
        {
            Arrived = arrived;
        }
    }

    // Shows what the first of these rows that holds says, and gives what has arrived once the sheet
    // can go on with it.
    private ArrivedFiles? Follow()
    {
        var server = _receiver.Server.Status;
        if (_options.GameRuns())
        {
            StopListening();
            Apply(new View(ReceiveStep.ProgramRuns, ReceiveTexts.ProgramRuns) { Note = ReceiveTexts.OnceItHasEnded });
            return null;
        }

        if (server.State == ReceiveServerState.TooManyCodes)
        {
            StopListening();
            Apply(new View(ReceiveStep.TooManyCodes, ReceiveTexts.TooManyCodes)
            {
                Note = ReceiveTexts.HasStopped,
                Main = _receiveAgain,
            });
            return null;
        }

        if (_options.Address.Current is not { } address)
        {
            // An address that the phone has left is tried afresh when it comes back.
            _refused = null;
            return ShowUnreachable(new View(ReceiveStep.NoNetwork, ReceiveTexts.NoNetwork)
            {
                Note = ReceiveTexts.ConnectIt,
            });
        }

        if (address == _refused)
        {
            return ShowUnreachable(new View(ReceiveStep.NotOpened, ReceiveTexts.NotOpened)
            {
                Note = ReceiveTexts.TryOrReopen,
                Main = _receiveAgain,
            });
        }

        _refused = null;
        if (server.State == ReceiveServerState.Closed || address != _listensOn)
        {
            Listen(address);
            server = _receiver.Server.Status;

            // What is shown stays until the phone listens.
            if (_opening || server.State == ReceiveServerState.Closed)
            {
                return null;
            }
        }

        if (server.Address is { } shown)
        {
            _moved |= _shownAddress is not null && _shownAddress != shown;
            _shownAddress = shown;
        }

        _moved &= server.State != ReceiveServerState.Connected;
        var transfer = _receiver.Transfer.Status;
        if (transfer.Step == TransferStep.Done)
        {
            return ShowDone(server, transfer);
        }

        _doneSince = null;
        Apply(ViewOf(server, transfer));
        return null;
    }

    // No computer reaches the phone. What is there already needs none, and goes on all the same.
    private ArrivedFiles? ShowUnreachable(View view)
    {
        StopListening();
        var transfer = _receiver.Transfer.Status;
        if (transfer.Step == TransferStep.Done)
        {
            return ShowDone(_receiver.Server.Status, transfer);
        }

        Apply(view);
        return null;
    }

    private ArrivedFiles? ShowDone(ReceiveServerStatus server, TransferStatus transfer)
    {
        Apply(new View(ReceiveStep.Receiving, ReceiveTexts.Arrived)
        {
            Name = transfer.Name!,
            Progress = 1,
            ProgressText = ReceiveTexts.Progress(LibraryText.Size(transfer.Have), LibraryText.Size(transfer.Total)),
        });
        _doneSince ??= _options.Time.GetTimestamp();
        return (server.HasToldDone || _options.Time.GetElapsedTime(_doneSince.Value) >= s_toldBound)
            && transfer.ArrivedAt is { } path
            ? new ArrivedFiles(Path.GetFileName(path), path, transfer.IsZip)
            : null;
    }

    private View ViewOf(ReceiveServerStatus server, TransferStatus transfer)
    {
        var connected = server.State == ReceiveServerState.Connected;

        // A list of an earlier session is still awaited by the transfer, but nothing of it is under
        // way.
        var sends = connected && server.HasList && transfer.Step == TransferStep.Receiving;
        var waits = transfer.Step == TransferStep.Asking || transfer.Short > 0 || transfer.IsEnding;
        if (_waits && !waits)
        {
            _resumed = _options.Time.GetTimestamp();
        }

        _waits = waits;

        // The browser still asks, but it let the folder go, was loaded again or waits.
        var stands = sends
            && _options.Time.GetElapsedTime(Math.Max(server.LastTaken, _resumed)) > s_idle;
        var have = LibraryText.Size(transfer.Have);
        var total = LibraryText.Size(transfer.Total);
        var named = new View(ReceiveStep.Receiving, string.Empty)
        {
            Name = transfer.Name ?? string.Empty,
            Progress = transfer.Total > 0 ? (double)transfer.Have / transfer.Total : 0,
            ProgressText = transfer.Name is null ? string.Empty : ReceiveTexts.Progress(have, total),
            AsksToLeave = sends,
        };

        // The browser waits quietly for the answer to its last part, however long the phone takes.
        // Leaving the page stops nothing any more, so it asks nothing.
        if (transfer.IsEnding)
        {
            return named with { Text = ReceiveTexts.Finishing, AsksToLeave = false };
        }

        if (transfer.Step == TransferStep.Asking)
        {
            _question = transfer.List;
            // What was written last counts as not there after a new start, so more can go than "has
            // arrived".
            var arrived = LibraryText.Size(Math.Max(transfer.Have, transfer.Lost));
            return new View(ReceiveStep.FolderChanged, ReceiveTexts.Differs(transfer.IsZip))
            {
                Name = named.Name,
                Note = UiLanguage.Sentences(
                    ReceiveTexts.WhatGoes(named.Name, LibraryText.Size(transfer.Lost), arrived),
                    transfer.Short > 0 ? ReceiveTexts.AlsoShort(LibraryText.Size(transfer.Short)) : string.Empty),
                Main = _sendAgain,
                Second = _notNow,
            };
        }

        // A list that was refused for its room counts while its browser asks whether there is some
        // now. Once the player lets that folder go there, the browser is silent.
        var silent = _options.Time.GetElapsedTime(Math.Max(server.LastHeard, _resumed)) > s_silence;
        if (connected && transfer.Short > 0 && (transfer.Name is not null || !silent))
        {
            var full = named with
            {
                Step = ReceiveStep.NoRoom,
                Text = ReceiveTexts.NoRoom,
                Note = ReceiveTexts.FreeToGoOn(LibraryText.Size(transfer.Short)),
                Main = _newCode,
            };
            return (sends && !stands) || transfer.Name is not { } unfinished
                ? full
                : full with
                {
                    Second = _delete,
                    Deletes = ReceiveTexts.SentFromTheStart(unfinished, have),
                };
        }

        if (sends && silent)
        {
            return named with
            {
                Step = ReceiveStep.CutOff,
                Text = ReceiveTexts.CutOff,
                Note = ReceiveTexts.ComesBack,
                Main = _newCode,
            };
        }

        if (sends && !stands)
        {
            var left = TimeLeft(transfer);
            return named with
            {
                Text = ReceiveTexts.Receiving,
                ProgressText = left is null ? named.ProgressText : ReceiveTexts.ProgressAndTime(have, total, left),
            };
        }

        var view = connected
            ? new View(ReceiveStep.Connected, ReceiveTexts.Connected)
            {
                // The line about an unfinished one says what to choose.
                Note = transfer.Name is null ? ReceiveTexts.ChooseThere : string.Empty,
                Main = _newCode,
            }
            : new View(
                _moved ? ReceiveStep.AddressChanged : ReceiveStep.Waiting,
                _moved ? ReceiveTexts.AddressChanged : ReceiveTexts.Waiting)
            {
                Note = ReceiveTexts.SameNetwork,
                Help = ReceiveTexts.Help,
                Address = server.Address ?? string.Empty,
                Code = server.Code,
            };
        return transfer.Name is not { } name
            ? view
            : view with
            {
                UnfinishedText = ReceiveTexts.Unfinished(transfer.IsZip, name),
                Second = _delete,
                Deletes = ReceiveTexts.SentFromTheStart(name, have),
            };
    }

    // The time for the rest at the speed of the last seconds, or null while there is no speed.
    private string? TimeLeft(TransferStatus transfer)
    {
        if (transfer.List != _list)
        {
            _list = transfer.List;
            _rate.Reset();
        }
        else if (transfer.Have > _have)
        {
            _rate.Add(transfer.Have - _have);
        }

        _have = transfer.Have;
        return DownloadRules.TimeLeft(transfer.Total - transfer.Have, _rate.PerSecond());
    }

    // A browser that only waits asks all the time, so that its questions count as nothing: a phone
    // with a full disk would stay awake all night.
    private void KeepScreenOn()
    {
        var seen = (Step, _receiver.Server.Status.State, _receiver.Transfer.Status.Have);
        if (seen != _seen)
        {
            _seen = seen;
            _changed = _options.Time.GetTimestamp();
            _awake ??= _options.Awake?.Hold();
        }
        else if (_awake is not null && _options.Time.GetElapsedTime(_changed) >= s_awakeBound)
        {
            _awake.Dispose();
            _awake = null;
        }
    }

    // One opening at a time. The server itself keeps the order of an opening and a closing.
    private void Listen(LocalAddress address)
    {
        if (_opening)
        {
            return;
        }

        _opening = true;
        _listensOn = address;
        _ = ListenAsync(address, _showing);
    }

    private async Task ListenAsync(LocalAddress address, int showing)
    {
        var failed = false;
        try
        {
            await _receiver.RecoverAsync();

            // Not after the page was hidden, or the app left the front, while the disk was read.
            if (showing == _showing && address == _listensOn)
            {
                failed = await _receiver.Server.OpenAsync(address) == OpenResult.NoPort;
            }
        }
        catch (Exception exception)
        {
            Warn("Listening", exception);
            failed = true;
        }

        if (showing != _showing)
        {
            return;
        }

        _opening = false;
        if (failed)
        {
            _refused = address;
        }

        PostLook(showing);
    }

    private void StopListening()
    {
        if (_listensOn is null)
        {
            return;
        }

        _listensOn = null;
        _ = CloseAsync(_receiver.Server.CloseAsync());
    }

    private async Task CloseAsync(Task closing)
    {
        try
        {
            await closing;
        }
        catch (Exception exception)
        {
            Warn("Closing", exception);
        }
    }

    private async Task LeaveAsync(Task closing)
    {
        await CloseAsync(closing);
        try
        {
            // Only once the server is closed, so that no list of the old session asks after the
            // answer.
            await _receiver.Transfer.AnswerAsync(sendAgain: false);
        }
        catch (Exception exception)
        {
            Warn("Dropping the question", exception);
        }
    }

    // Runs what a button asked of the transfer, and shows what became of it.
    private async Task DoAsync(string what, Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (Exception exception)
        {
            Warn(what, exception);
        }

        Look();
    }

    private void Warn(string what, Exception exception) => Log.Write(
        LogLevel.Warning, nameof(ReceiveViewModel), $"{what} failed with {exception.GetType().Name}.");

    [RelayCommand]
    private void NewCode()
    {
        _receiver.Server.NewCode();
        Look();
    }

    [RelayCommand]
    private void ReceiveAgain()
    {
        if (_receiver.Server.Status.State == ReceiveServerState.TooManyCodes)
        {
            _receiver.Server.NewCode();
        }

        _refused = null;
        Apply(new View(ReceiveStep.Opening, ReceiveTexts.Opening));
        Look();
    }

    [RelayCommand]
    private Task SendAgainAsync() =>
        DoAsync("Answering the question", () => _receiver.Transfer.AnswerAsync(_question, sendAgain: true));

    [RelayCommand]
    private Task NotNowAsync() =>
        DoAsync("Answering the question", () => _receiver.Transfer.AnswerAsync(_question, sendAgain: false));

    // What the way back does.
    [RelayCommand]
    private void Leave()
    {
        if (!AsksToLeave)
        {
            _close?.Execute(null);
            return;
        }

        Question = new TitleQuestion(
            ReceiveTexts.LeaveQuestion,
            ReceiveTexts.ArrivedIsKept,
            ReceiveTexts.Stop,
            Answer(() => _close?.Execute(null)),
            ReceiveTexts.KeepReceiving,
            Answer(() => { }),
            IsDestructive: false);
    }

    [RelayCommand]
    private void AskToDelete()
    {
        if (_deletes.Length == 0)
        {
            return;
        }

        Question = new TitleQuestion(
            ReceiveTexts.DeleteQuestion,
            _deletes,
            FileTexts.Delete,
            Answer(() => _ = DoAsync("Deleting", _receiver.Transfer.DeleteAsync)),
            CommonTexts.KeepIt,
            Answer(() => { }),
            IsDestructive: true);
    }

    // An answer takes the question away first.
    private RelayCommand Answer(Action then) => new(() =>
    {
        Question = null;
        then();
    });

    // The step last, so that whoever follows it finds the rest in place.
    private void Apply(View view)
    {
        Text = view.Text;
        Note = view.Note;
        Help = view.Help;
        Address = view.Address;
        Code = view.Code;
        UnfinishedText = view.UnfinishedText;
        Name = view.Name;
        Progress = view.Progress;
        ProgressText = view.ProgressText;
        MainButton = view.Main;
        SecondButton = view.Second;
        AsksToLeave = view.AsksToLeave;
        _deletes = view.Deletes;

        // A question that no longer fits goes: nothing arrives any more, or there is nothing left to delete.
        if (Question is { } question && !(question.IsDestructive ? view.Deletes.Length > 0 : view.AsksToLeave))
        {
            Question = null;
        }

        Step = view.Step;
    }

    // Everything that the page shows at one moment, so that nothing of the moment before is left
    // over.
    private sealed record View(ReceiveStep Step, string Text)
    {
        public string Note { get; init; } = string.Empty;

        public string Help { get; init; } = string.Empty;

        public string Address { get; init; } = string.Empty;

        public string Code { get; init; } = string.Empty;

        public string UnfinishedText { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;

        public double Progress { get; init; }

        public string ProgressText { get; init; } = string.Empty;

        public ShelfMenuItem? Main { get; init; }

        public ShelfMenuItem? Second { get; init; }

        public string Deletes { get; init; } = string.Empty;

        public bool AsksToLeave { get; init; }
    }
}
