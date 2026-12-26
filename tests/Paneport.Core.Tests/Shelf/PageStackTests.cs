// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Logging;
using Paneport.Core.ViewModels;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Shelf;

/// <summary>The stack of one tab (<c>docs/design/native-pages.md</c> section 3).</summary>
public sealed class PageStackTests
{
    private readonly List<string> _calls = [];
    private readonly RecordingLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private Page New(string name, bool held = false) => new(name, _calls, _log, held);

    private PageStack NewStack() => new(New("a"), _log);

    [Fact]
    public async Task TheFirstPageLoadsWhenTheTabIsFirstShownAndOnlyTheTopPageFollows()
    {
        var stack = NewStack();
        Assert.Empty(_calls);

        await stack.ShowAsync();
        await stack.ShowAsync();
        Assert.Equal(["a shown", "a load"], _calls);

        _calls.Clear();
        stack.Hide();
        stack.Hide();
        await stack.ShowAsync();
        Assert.Equal(["a hidden", "a shown"], _calls);
    }

    [Fact]
    public async Task PushingAndGoingBackHideAndShowTheTop()
    {
        var stack = NewStack();
        var pushed = new List<PageViewModel>();
        var back = new List<PageViewModel>();
        stack.Pushed += (_, page) => pushed.Add(page);
        stack.WentBack += (_, page) => back.Add(page);
        await stack.ShowAsync();
        var b = New("b");
        _calls.Clear();

        await stack.PushAsync(b, Token);
        Assert.Equal(["a hidden", "b shown", "b load"], _calls);
        Assert.Equal([b], pushed);

        _calls.Clear();
        stack.GoBackFrom(stack.Pages[0]);
        Assert.Empty(_calls);
        stack.GoBackFrom(b);
        Assert.Equal(["b hidden", "a shown"], _calls);
        Assert.Equal([stack.Top], back);
        stack.GoBackFrom(stack.Top);
        Assert.Single(stack.Pages);
    }

    [Fact]
    public async Task ASwipeBackOverTwoPagesShowsOnlyTheOneThatUiKitShows()
    {
        var stack = NewStack();
        var back = 0;
        stack.WentBack += (_, _) => back++;
        await stack.ShowAsync();
        await stack.PushAsync(New("b"), Token);
        await stack.PushAsync(New("c"), Token);
        _calls.Clear();

        List<PageViewModel> gone = [.. stack.Pages.Skip(1)];
        stack.NoteGone(gone);
        stack.NoteGone(gone);

        Assert.Equal(["c hidden", "a shown"], _calls);
        Assert.Single(stack.Pages);
        Assert.Equal(0, back);
    }

    [Fact]
    public async Task APageOpenedWhileTheOneBeforeStillGoesAwayStays()
    {
        var stack = NewStack();
        await stack.ShowAsync();
        var left = New("b", held: true);
        var load = stack.PushAsync(left, Token);
        var next = New("c");
        await stack.PushAsync(next, Token);
        _calls.Clear();

        stack.NoteGone([left]);
        await load;

        Assert.Equal([stack.Pages[0], next], stack.Pages);
        Assert.Equal(2, stack.Pages.Count);
        Assert.Empty(_calls);
        Assert.True(left.Cancelled);
    }

    [Fact]
    public async Task EachChangeOfTheTopIsToldOnceAndInTheNewState()
    {
        var stack = NewStack();
        await stack.ShowAsync();
        var tops = new List<string>();
        stack.TopChanged += (_, _) => tops.Add(stack.Top.Header);

        await stack.PushAsync(New("b"), Token);
        stack.GoBackFrom(stack.Top);
        await stack.PushAsync(New("c"), Token);
        stack.NoteGone([stack.Top]);
        await stack.PushAsync(New("d"), Token);
        stack.GoToRoot();
        stack.GoToRoot();

        Assert.Equal(["b", "a", "c", "a", "d", "a"], tops);
    }

    [Fact]
    public async Task APageThatGoesAwayBeforeItLoadedHasItsLoadCancelledWithoutAnException()
    {
        var stack = NewStack();
        await stack.ShowAsync();
        var slow = New("b", held: true);
        var load = stack.PushAsync(slow, Token);
        Assert.False(load.IsCompleted);

        stack.GoBackFrom(slow);
        await load;

        Assert.True(slow.Cancelled);
        Assert.Null(slow.LoadError);
    }

    [Fact]
    public async Task ACoveredPageKeepsLoadingAndItsOwnTokenStillCancelsIt()
    {
        var stack = NewStack();
        await stack.ShowAsync();
        using var caller = new CancellationTokenSource();
        var covered = New("b", held: true);
        var load = stack.PushAsync(covered, caller.Token);

        stack.Hide();
        await stack.PushAsync(New("c"), Token);
        Assert.False(load.IsCompleted);

        await caller.CancelAsync();
        await load;
        Assert.True(covered.Cancelled);
    }

    [Fact]
    public async Task APagePushedWhileTheTabIsAwayIsShownWithTheTab()
    {
        var stack = NewStack();
        await stack.PushAsync(New("b"), Token);
        Assert.Equal(["b load"], _calls);

        _calls.Clear();
        await stack.ShowAsync();
        Assert.Equal(["b shown", "a load"], _calls);
    }

    private sealed class Page(string name, List<string> calls, ILog log, bool held) : PageViewModel(log)
    {
        public override string Header => name;

        public bool Cancelled { get; private set; }

        protected override async Task OnLoadAsync(CancellationToken cancellationToken)
        {
            calls.Add($"{name} load");
            if (held)
            {
                try
                {
                    await Task.Delay(Timeout.Infinite, cancellationToken);
                }
                catch (OperationCanceledException)
                {
                    Cancelled = true;
                    throw;
                }
            }
        }

        protected override void OnShown() => calls.Add($"{name} shown");

        protected override void OnHidden() => calls.Add($"{name} hidden");
    }
}
