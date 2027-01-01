// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Hosting;
using Paneport.Core.Logging;
using Paneport.Core.Steam;

namespace Paneport.Core.ViewModels;

/// <summary>
/// The Steam sign-in page (S7.1.7): an account name and a password, then an approval in the Steam
/// mobile app, a code as the fallback, or a QR code for the Steam app on another device
/// (C-0007 section 3).
/// </summary>
/// <remarks>
/// <para>
/// The password is dropped from the view model, and so from its box, as soon as the attempt has it,
/// and again whenever the page is left. Leaving the page cancels the attempt. The page logs no
/// account name, code or challenge. When the attempt logs on, the page asks the shell to go back.
/// </para>
/// <para>
/// The attempt reports on any thread; the page posts each update to the UI thread through the
/// dispatcher and reads the attempt's latest progress there.
/// </para>
/// </remarks>
public sealed partial class SignInViewModel : PageViewModel
{
    /// <summary>The sentence that tells where the password goes.</summary>
    public static string PasswordNote => SignInTexts.PasswordNote;

    /// <summary>What the page says while it waits for the approval in the Steam mobile app.</summary>
    public static string ApprovalNote => SignInTexts.ApprovalNote;

    /// <summary>What the page says next to the QR code.</summary>
    public static string QrNoteText => SignInTexts.QrNote;

    private readonly ISteamService _steam;
    private readonly IUiDispatcher _dispatcher;
    private readonly INavigator _navigator;
    private readonly Action? _signedIn;
    private ISignInAttempt? _attempt;

    /// <summary>Creates the page.</summary>
    /// <param name="steam">The Steam service that starts the sign-in.</param>
    /// <param name="dispatcher">Brings the attempt's updates to the UI thread.</param>
    /// <param name="navigator">Takes the page away when the sign-in succeeded.</param>
    /// <param name="log">The log.</param>
    /// <param name="note">What comes after the sign-in, for a player who tapped something else, or an empty text.</param>
    /// <param name="signedIn">What goes on once the sign-in succeeded and the page is gone, or null for nothing.</param>
    public SignInViewModel(
        ISteamService steam,
        IUiDispatcher dispatcher,
        INavigator navigator,
        ILog log,
        string note = "",
        Action? signedIn = null)
        : base(log)
    {
        ArgumentNullException.ThrowIfNull(steam);
        ArgumentNullException.ThrowIfNull(dispatcher);
        ArgumentNullException.ThrowIfNull(navigator);
        _steam = steam;
        _dispatcher = dispatcher;
        _navigator = navigator;
        _signedIn = signedIn;
        Note = note;
    }

    /// <summary>Gets what comes after the sign-in, for the top of the form, or an empty text.</summary>
    public string Note { get; }

    /// <summary>Gets the sentence that tells where the password goes.</summary>
    public string PasswordText { get; } = PasswordNote;

    /// <summary>Gets what the page says while it waits for the approval.</summary>
    public string ApprovalText { get; } = ApprovalNote;

    /// <summary>Gets what the page says next to the QR code.</summary>
    public string QrNote { get; } = QrNoteText;

    /// <inheritdoc/>
    public override string Header => SignInTexts.Header;

    /// <summary>Gets or sets the account name.</summary>
    [ObservableProperty]
    public partial string AccountName { get; set; } = string.Empty;

    /// <summary>Gets or sets the password. It is empty again once an attempt has it.</summary>
    [ObservableProperty]
    public partial string Password { get; set; } = string.Empty;

    /// <summary>Gets whether the password can be typed; not while a test needs a process without a secret.</summary>
    [ObservableProperty]
    public partial bool AllowsSignIn { get; private set; } = true;

    /// <summary>Gets why no sign-in can start now, for the time when <see cref="AllowsSignIn"/> is false.</summary>
    public string SignInOffText { get; } = EndedSignInAttempt.HeldBack;

    /// <summary>Gets or sets the Steam Guard code.</summary>
    [ObservableProperty]
    public partial string Code { get; set; } = string.Empty;

    /// <summary>Gets whether the page asks for the account name and the password.</summary>
    [ObservableProperty]
    public partial bool IsForm { get; private set; } = true;

    /// <summary>Gets whether an attempt runs, so that the page offers to cancel it.</summary>
    [ObservableProperty]
    public partial bool IsBusy { get; private set; }

    /// <summary>Gets whether the attempt connects or logs on, which needs nothing from the user.</summary>
    [ObservableProperty]
    public partial bool IsWorking { get; private set; }

    /// <summary>Gets whether the page waits for the user to approve in the Steam mobile app.</summary>
    [ObservableProperty]
    public partial bool IsWaitingForApproval { get; private set; }

    /// <summary>Gets whether the page waits for a Steam Guard code.</summary>
    [ObservableProperty]
    public partial bool IsWaitingForCode { get; private set; }

    /// <summary>Gets whether the page shows the QR code.</summary>
    [ObservableProperty]
    public partial bool IsShowingQrCode { get; private set; }

    /// <summary>Gets the text that the QR code encodes; the view only draws it.</summary>
    [ObservableProperty]
    public partial string? QrChallenge { get; private set; }

    /// <summary>Gets what the attempt does while it needs nothing from the user.</summary>
    [ObservableProperty]
    public partial string WorkingText { get; private set; } = string.Empty;

    /// <summary>Gets where the code comes from, while the page waits for one.</summary>
    [ObservableProperty]
    public partial string CodeText { get; private set; } = string.Empty;

    /// <summary>Gets what the page says when Steam refused the code, or an empty text.</summary>
    [ObservableProperty]
    public partial string CodeProblemText { get; private set; } = string.Empty;

    /// <summary>Gets why the sign-in did not work, in plain words, or an empty text.</summary>
    [ObservableProperty]
    public partial string ErrorText { get; private set; } = string.Empty;

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _steam.AllowsSignInChanged += OnAllowsSignInChanged;
        ShowWhetherSignInIsOff();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _steam.AllowsSignInChanged -= OnAllowsSignInChanged;
        Leave();
    }

    // Noted at the first character, not at the sign-in: a password that is typed and never sent is in the
    // memory of this run all the same.
    partial void OnPasswordChanged(string value)
    {
        if (value.Length > 0 && !_steam.TryBeginPasswordInput())
        {
            ShowWhetherSignInIsOff();

            // Not at once: the box is in the middle of its own change and would keep what was typed.
            _dispatcher.Post(() => Password = string.Empty);
        }
    }

    private void OnAllowsSignInChanged(object? sender, EventArgs e) => _dispatcher.Post(ShowWhetherSignInIsOff);

    private void ShowWhetherSignInIsOff() => AllowsSignIn = _steam.AllowsSignIn;

    [RelayCommand]
    private void SignIn()
    {
        var accountName = AccountName.Trim();
        var password = Password;
        if (accountName.Length == 0 || password.Length == 0)
        {
            ErrorText = SignInTexts.EnterNameAndPassword;
            return;
        }

        ErrorText = string.Empty;
        ISignInAttempt attempt;
        try
        {
            attempt = _steam.StartPasswordSignIn(accountName, password, SignInConfirmation.ApproveInSteamApp);
        }
        finally
        {
            Password = string.Empty;
        }

        Begin(attempt);
    }

    [RelayCommand]
    private void UseQrCode()
    {
        ErrorText = string.Empty;
        Password = string.Empty;
        Begin(_steam.StartQrSignIn());
    }

    [RelayCommand]
    private void UseCodeInstead() => _attempt?.UseCodeInstead();

    [RelayCommand]
    private void SubmitCode()
    {
        var code = Code.Trim();
        if (_attempt is { } attempt && code.Length > 0)
        {
            Code = string.Empty;
            attempt.SubmitCode(code);
        }
    }

    [RelayCommand]
    private void Cancel() => _attempt?.Cancel();

    private void Begin(ISignInAttempt attempt)
    {
        _attempt = attempt;
        attempt.ProgressChanged += OnProgressChanged;
        Apply(attempt.Progress);
        _ = WatchAsync(attempt);
    }

    // Waits for the end of the attempt and shows it on the UI thread.
    private async Task WatchAsync(ISignInAttempt attempt)
    {
        var result = await attempt.Completion;
        _dispatcher.Post(() => Finish(attempt, result));
    }

    private void OnProgressChanged(object? sender, EventArgs e) => _dispatcher.Post(() =>
    {
        if (ReferenceEquals(sender, _attempt) && _attempt is { } attempt)
        {
            Apply(attempt.Progress);
        }
    });

    private void Finish(ISignInAttempt attempt, SignInResult result)
    {
        if (!ReferenceEquals(attempt, _attempt))
        {
            return;
        }

        attempt.ProgressChanged -= OnProgressChanged;
        _attempt = null;
        ShowForm();
        Code = string.Empty;
        switch (result.Outcome)
        {
            case SignInOutcome.LoggedOn:
                Log.Write(LogLevel.Information, nameof(SignInViewModel), "Signed in to Steam.");
                _navigator.GoBackFrom(this);
                _signedIn?.Invoke();
                break;
            case SignInOutcome.Failed:
                ErrorText = Failure(result.Problem);
                Log.Write(LogLevel.Information, nameof(SignInViewModel), "The sign-in to Steam failed.");
                break;
            default:
                break;
        }
    }

    // Drops what the page holds when it is left: the password, a code, and the attempt itself.
    private void Leave()
    {
        Password = string.Empty;
        Code = string.Empty;
        if (_attempt is { } attempt)
        {
            attempt.ProgressChanged -= OnProgressChanged;
            _attempt = null;
            attempt.Cancel();
        }

        ShowForm();
        ErrorText = string.Empty;
    }

    private void ShowForm()
    {
        IsForm = true;
        IsBusy = false;
        IsWorking = false;
        IsWaitingForApproval = false;
        IsWaitingForCode = false;
        IsShowingQrCode = false;
        QrChallenge = null;
        WorkingText = string.Empty;
        CodeText = string.Empty;
        CodeProblemText = string.Empty;
    }

    private void Apply(SignInProgress progress)
    {
        if (progress.HasEnded)
        {
            // The end itself comes with the attempt's result.
            return;
        }

        IsForm = false;
        IsBusy = true;
        IsWaitingForApproval = progress.Stage == SignInStage.WaitingForApproval;
        IsWaitingForCode = progress.Stage == SignInStage.WaitingForCode;
        IsShowingQrCode = progress.Stage == SignInStage.ShowingQrCode;
        IsWorking = !IsWaitingForApproval && !IsWaitingForCode && !IsShowingQrCode;
        QrChallenge = IsShowingQrCode ? progress.QrChallenge : null;
        WorkingText = progress.Stage switch
        {
            SignInStage.Connecting => SignInTexts.Connecting,
            SignInStage.Starting => SignInTexts.Asking,
            SignInStage.LoggingOn => SignInTexts.SigningYouIn,
            _ => string.Empty,
        };
        CodeText = IsWaitingForCode
            ? progress.CodeKind == SteamCodeKind.Email
                ? SignInTexts.EmailCode
                : SignInTexts.AuthenticatorCode
            : string.Empty;
        CodeProblemText = IsWaitingForCode && progress.CodeWasWrong ? SignInTexts.CodeNotAccepted : string.Empty;
    }

    private static string Failure(string? problem)
    {
        if (string.IsNullOrWhiteSpace(problem))
        {
            return SignInTexts.NotSignedInCheckPassword;
        }

        var text = problem.Trim();
        var ended = text.EndsWith('.') || text.EndsWith('。') ? text : text + UiLanguage.Pick(".", "。");
        return UiLanguage.Sentences(SignInTexts.NotSignedIn, ended);
    }
}
