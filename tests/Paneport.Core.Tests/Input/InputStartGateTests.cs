// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Input;

// How a page that reads the input itself starts (InputStartGate): the question to GameController, the slow
// text, the page that is left or opened again, and the answers that come late or twice. The question is a
// task that a test completes, the post to the UI thread is a queue that a test runs, and the timer is a
// callback that a test fires.
public sealed class InputStartGateTests
{
    [Fact]
    public void TheSlowTextComesAfterFiveSecondsOfAQuestionThatDoesNotReturn()
    {
        var test = new Rig();

        test.Gate.Begin(test.Slow, test.Ready);

        Assert.Equal(TimeSpan.FromSeconds(5), test.TimerDelay);
        Assert.Equal(0, test.SlowCalls);
        test.FireTimer();
        Assert.Equal(1, test.SlowCalls);
        Assert.Equal(0, test.ReadyCalls);
        Assert.True(test.Gate.IsAsking);
    }

    [Fact]
    public void AnAnswerStartsOnceAndStopsTheSlowTimer()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);

        test.Answer();
        test.RunPosts();

        Assert.Equal(1, test.ReadyCalls);
        Assert.True(test.TimerDisposed);
        Assert.False(test.Gate.IsAsking);
    }

    [Fact]
    public void AnAnswerAfterThePageWasLeftDoesNothing()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);

        test.Gate.Cancel();
        test.Answer();
        test.RunPosts();

        Assert.Equal(0, test.ReadyCalls);
        Assert.False(test.Gate.IsAsking);
    }

    [Fact]
    public void ALeftPageNeverGetsTheSlowText()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);

        test.Gate.Cancel();
        test.FireTimer();

        Assert.Equal(0, test.SlowCalls);
        Assert.True(test.TimerDisposed);
    }

    [Fact]
    public void OpeningAgainWhileTheQuestionIsOutWaitsForTheSameQuestion()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);

        test.Gate.Cancel();
        test.Gate.Begin(test.Slow, test.Ready);

        Assert.Equal(1, test.AskCalls);
    }

    [Fact]
    public void OpeningAgainAfterTheAnswerAsksAgainAndStarts()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);
        test.Answer();
        test.RunPosts();

        test.Gate.Cancel();
        test.Gate.Begin(test.Slow, test.Ready);
        test.Answer();
        test.RunPosts();

        Assert.Equal(2, test.AskCalls);
        Assert.Equal(2, test.ReadyCalls);
    }

    [Fact]
    public void TwoAnswersOfOneQuestionEndWithOneStartWhicheverIsRunFirst()
    {
        foreach (var newerFirst in new[] { false, true })
        {
            var test = new Rig();
            test.Gate.Begin(test.Slow, test.Ready);
            test.Gate.Cancel();
            test.Gate.Begin(test.Slow, test.Ready);

            test.Answer();
            Assert.Equal(2, test.Posts.Count);
            test.RunPosts(reverse: newerFirst);

            Assert.Equal(1, test.ReadyCalls);
            Assert.False(test.Gate.IsAsking);
        }
    }

    [Fact]
    public void AnOpeningThatIsRepeatedWithoutLeavingStartsOnce()
    {
        var test = new Rig();

        test.Gate.Begin(test.Slow, test.Ready);
        test.Gate.Begin(test.Slow, test.Ready);
        test.Answer();
        test.RunPosts();

        Assert.Equal(1, test.ReadyCalls);
    }

    [Fact]
    public void AFailedHandOverToTheUiThreadIsLoggedByTypeAndDoesNotThrow()
    {
        var test = new Rig { PostFails = true };
        test.Gate.Begin(test.Slow, test.Ready);

        test.Answer();

        Assert.Equal(["InvalidOperationException"], test.Logged);
        Assert.Equal(0, test.ReadyCalls);
    }

    [Fact]
    public void AQuestionThatFailsStillLetsTheStartGoOn()
    {
        var test = new Rig();
        test.Gate.Begin(test.Slow, test.Ready);

        test.Fail();
        test.RunPosts();

        Assert.Equal(1, test.ReadyCalls);
    }

    private sealed class Rig
    {
        private TaskCompletionSource _answer = new();
        private Action? _timerAction;

        public Rig()
        {
            Gate = new InputStartGate(
                () =>
                {
                    AskCalls++;
                    _answer = new TaskCompletionSource();
                    return _answer.Task;
                },
                action =>
                {
                    if (PostFails)
                    {
                        throw new InvalidOperationException("no dispatcher");
                    }

                    Posts.Add(action);
                },
                (delay, action) =>
                {
                    TimerDelay = delay;
                    TimerDisposed = false;
                    _timerAction = action;
                    return new Disposer(this);
                },
                Logged.Add);
        }

        public InputStartGate Gate { get; }

        public bool PostFails { get; init; }

        public int AskCalls { get; private set; }

        public int SlowCalls { get; private set; }

        public int ReadyCalls { get; private set; }

        public TimeSpan TimerDelay { get; private set; }

        public bool TimerDisposed { get; private set; }

        public List<Action> Posts { get; } = [];

        public List<string> Logged { get; } = [];

        public void Slow() => SlowCalls++;

        public void Ready() => ReadyCalls++;

        public void FireTimer() => _timerAction?.Invoke();

        // The question returns. The gate's continuation runs on the thread that completes it, which is this one.
        public void Answer() => _answer.SetResult();

        public void Fail() => _answer.SetException(new InvalidOperationException("the service"));

        public void RunPosts(bool reverse = false)
        {
            var posts = reverse ? Enumerable.Reverse(Posts).ToList() : [.. Posts];
            Posts.Clear();
            foreach (var post in posts)
            {
                post();
            }
        }

        private sealed class Disposer(Rig rig) : IDisposable
        {
            public void Dispose() => rig.TimerDisposed = true;
        }
    }
}
