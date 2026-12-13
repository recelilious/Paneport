// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Sessions;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// When the host has the game view's layer, over a host that records its calls.
public sealed class LayerAttachmentTests
{
    private readonly List<string> _calls = [];
    private readonly LayerAttachment _layer;
    private bool _driverLoaded;
    private bool _attachFails;

    public LayerAttachmentTests() => _layer = new LayerAttachment(
        () =>
        {
            if (_attachFails)
            {
                throw new InvalidOperationException("planted");
            }

            _calls.Add("attach");
        },
        () => _calls.Add("detach"),
        () => _driverLoaded);

    // The order that left a whole session without a picture: the Control Center opens while the
    // program starts, the driver loads, and the scene comes back.
    [Fact]
    public void ALayerStaysWhenTheSceneIsInactiveBeforeTheDriverLoads()
    {
        _layer.Attach();
        _layer.SceneInactive();
        _layer.CheckDriver();
        Assert.True(_layer.IsAttached);

        // The check that first sees the driver leaves it the time to read the display.
        _driverLoaded = true;
        _layer.CheckDriver();
        Assert.True(_layer.IsAttached);
        Assert.True(_layer.WaitsForDriver);

        _layer.CheckDriver();
        Assert.False(_layer.IsAttached);
        Assert.False(_layer.WaitsForDriver);

        _layer.SceneActive();
        Assert.True(_layer.IsAttached);
        Assert.Equal(["attach", "detach", "attach"], _calls);
    }

    // The object lives as long as the app: a run that ended while the scene was inactive must not
    // leave its state to the next one, which starts in an active scene.
    [Fact]
    public void ASecondRunAfterAnEndInAnInactiveSceneKeepsItsLayer()
    {
        _layer.Attach();
        _layer.SceneInactive();
        _layer.Detach();

        _layer.Attach();
        _layer.CheckDriver();
        _driverLoaded = true;
        _layer.CheckDriver();
        _layer.CheckDriver();

        Assert.True(_layer.IsAttached);
        Assert.Equal(["attach", "detach", "attach"], _calls);
    }

    [Fact]
    public void AReturnBeforeTheDriverLoadsChangesNothing()
    {
        _layer.Attach();
        _layer.SceneInactive();
        _layer.CheckDriver();
        _layer.SceneActive();
        LoadDriver();

        Assert.True(_layer.IsAttached);
        Assert.False(_layer.WaitsForDriver);
        Assert.Equal(["attach"], _calls);
    }

    // UIKit says that the scene goes inactive and then that it entered the background.
    [Fact]
    public void ATripToTheBackgroundDetachesOnceAndAtOnce()
    {
        _layer.Attach();
        LoadDriver();
        _layer.SceneInactive();
        Assert.False(_layer.IsAttached);
        _layer.SceneInactive();
        _layer.SceneActive();

        Assert.Equal(["attach", "detach", "attach"], _calls);
    }

    [Fact]
    public void TheEndDetachesWithoutADriver()
    {
        _layer.Attach();
        _layer.SceneInactive();
        _layer.Detach();
        _layer.Detach();

        Assert.False(_layer.WaitsForDriver);
        Assert.Equal(["attach", "detach"], _calls);
    }

    [Fact]
    public void AFailedReturnIsTriedAgainAtTheNextOne()
    {
        _layer.Attach();
        LoadDriver();
        _layer.SceneInactive();
        _attachFails = true;
        Assert.Throws<InvalidOperationException>(_layer.SceneActive);
        Assert.False(_layer.IsAttached);

        _attachFails = false;
        _layer.SceneActive();
        Assert.True(_layer.IsAttached);
        Assert.Equal(["attach", "detach", "attach"], _calls);
    }

    private void LoadDriver()
    {
        _driverLoaded = true;
        _layer.CheckDriver();
        _layer.CheckDriver();
    }
}
