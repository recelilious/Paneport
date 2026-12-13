// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Input;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Input;

// S6.5.6: the controller combination of the in-game menu.
public sealed class MenuChordTests
{
    private readonly FakeTimeProvider _time = new();
    private readonly MenuChord _chord;

    public MenuChordTests() => _chord = new MenuChord(_time);

    [Fact]
    public void BothButtonsHeldLongEnoughFireOnce()
    {
        Assert.False(_chord.Update(view: true, menu: true));
        _time.Advance(MenuChord.Hold - TimeSpan.FromMilliseconds(1));
        Assert.False(_chord.Update(view: true, menu: true));
        _time.Advance(TimeSpan.FromMilliseconds(1));
        Assert.True(_chord.Update(view: true, menu: true));
        _time.Advance(MenuChord.Hold);
        Assert.False(_chord.Update(view: true, menu: true));
    }

    [Fact]
    public void BothAreReleasedBeforeItFiresAgain()
    {
        Fire();

        // One button stays down: pressing the other again does not count.
        Assert.False(_chord.Update(view: true, menu: false));
        _chord.Update(view: true, menu: true);
        _time.Advance(MenuChord.Hold);
        Assert.False(_chord.Update(view: true, menu: true));

        Assert.False(_chord.Update(view: false, menu: false));
        Fire();
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void OneButtonAloneNeverFires(bool view, bool menu)
    {
        _chord.Update(view, menu);
        _time.Advance(MenuChord.Hold + MenuChord.Hold);

        Assert.False(_chord.Update(view, menu));
    }

    [Fact]
    public void AReleaseStartsTheHoldOver()
    {
        _chord.Update(view: true, menu: true);
        _time.Advance(TimeSpan.FromMilliseconds(400));
        _chord.Update(view: false, menu: true);
        _chord.Update(view: true, menu: true);
        _time.Advance(TimeSpan.FromMilliseconds(400));

        Assert.False(_chord.Update(view: true, menu: true));
    }

    [Fact]
    public void WhatIsLeftOfTheHoldShrinksAndNeverEnds()
    {
        Assert.Equal(MenuChord.Hold, _chord.Remaining);
        _chord.Update(view: true, menu: true);
        _time.Advance(MenuChord.Hold - TimeSpan.FromMilliseconds(10));
        Assert.Equal(TimeSpan.FromMilliseconds(10), _chord.Remaining);
        _time.Advance(MenuChord.Hold);
        Assert.Equal(TimeSpan.FromMilliseconds(1), _chord.Remaining);
        _chord.Update(view: false, menu: true);
        Assert.Equal(MenuChord.Hold, _chord.Remaining);
    }

    private void Fire()
    {
        _chord.Update(view: true, menu: true);
        _time.Advance(MenuChord.Hold);
        Assert.True(_chord.Update(view: true, menu: true));
    }
}
