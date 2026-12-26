// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Jit;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>The rows of the developer mode, which also turn it off.</summary>
public sealed partial class DeveloperPageViewModel : RowsPageViewModel
{
    private readonly DeveloperMode _developer;
    private readonly JitFlow _jit;
    private readonly INavigator _navigator;
    private readonly SwitchRowViewModel _mode;
    private readonly PlainRowViewModel _diagnostics;
    private readonly PlainRowViewModel _preparation;
    private readonly PlainRowViewModel? _testPrograms;
    private bool _asksOff;

    internal DeveloperPageViewModel(
        DeveloperMode developer,
        AppServices services,
        INavigator navigator,
        Func<INavigator, PageViewModel>? testPrograms)
        : base(services.Log)
    {
        _developer = developer;
        _jit = services.Jit;
        _navigator = navigator;
        _mode = new(DeveloperTexts.Header, TurnSwitch);
        _diagnostics = new(DeveloperTexts.Diagnostics, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(new DiagnosticsViewModel(services.Host, services.Diagnostics, Log), token)))
        {
            Detail = DeveloperTexts.DiagnosticsHolds,
        };
        _preparation = new(DeveloperTexts.Preparation, RowKind.Page, new AsyncRelayCommand(
            token => navigator.PushAsync(
                new JitSetupViewModel(_jit, services.Diagnostics.Device, services.Diagnostics.Memory, Log), token)))
        {
            Detail = DeveloperTexts.PreparationHolds,
        };
        if (testPrograms is not null)
        {
            _testPrograms = new(DeveloperTexts.TestPrograms, RowKind.Page, new AsyncRelayCommand(
                token => navigator.PushAsync(testPrograms(navigator), token)));
        }

        Update();
    }

    /// <inheritdoc/>
    public override string Header => DeveloperTexts.Header;

    /// <inheritdoc/>
    protected override void OnShown()
    {
        _jit.Changed += OnJitChanged;
        Update();
    }

    /// <inheritdoc/>
    protected override void OnHidden()
    {
        _jit.Changed -= OnJitChanged;
        _asksOff = false;
        Update();
    }

    private void OnJitChanged(object? sender, EventArgs e) => Update();

    // The mode stays on until the answer.
    private void TurnSwitch(bool on)
    {
        _asksOff = !on && _developer.IsOn;
        Update();
    }

    [RelayCommand]
    private Task TurnOffAsync()
    {
        _asksOff = false;
        var saved = _developer.TurnAsync(false);
        Update();
        _navigator.GoBackFrom(this);
        return saved;
    }

    [RelayCommand]
    private void KeepOn()
    {
        _asksOff = false;
        Update();
    }

    private void Update()
    {
        _mode.IsOn = _developer.IsOn;
        _preparation.Value = _jit.Status is not { } status ? string.Empty
            : status.State == JitState.Ready ? DeveloperTexts.Ready
            : DeveloperTexts.NotReady;

        List<RowGroup> groups =
        [
            new("mode", string.Empty, [_mode], DeveloperTexts.OffExplained),
            new("state", JitTexts.StateHeading, [_diagnostics, _preparation]),
        ];
        if (_testPrograms is not null)
        {
            groups.Add(new("tests", DeveloperTexts.TestBuildOnly, [_testPrograms], DeveloperTexts.TestBuildExplained));
        }

        Show(groups, _asksOff
            ? new TitleQuestion(
                DeveloperTexts.OffQuestion,
                DeveloperTexts.OffQuestionExplained,
                DeveloperTexts.TurnOff,
                TurnOffCommand,
                CommonTexts.Cancel,
                KeepOnCommand,
                IsDestructive: false)
            : null);
    }
}
