// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Sessions;

/// <summary>
/// Decides when the game view's layer is with the native host while the app's scene comes and goes
/// (docs/design/display-driver.md section 4). It belongs to the host only while the scene is active,
/// with one exception: until the display driver has loaded, the layer stays.
/// </summary>
/// <remarks>
/// The driver is chosen once, at the program's first window, and a session that finds no layer then
/// has no picture until it ends. Nothing uses the layer before that, so it may stay attached while
/// the scene is inactive. The driver registers with the host a moment before it reads the display, so
/// it counts as loaded only at the check after the one that first saw it. A failure of a call goes to
/// the caller. Main thread.
/// </remarks>
public sealed class LayerAttachment
{
    private readonly Action _attach;
    private readonly Action _detach;
    private readonly Func<bool> _driverLoaded;
    private bool _sceneActive = true;
    private bool _driverSeen;
    private bool _driverReady;

    /// <summary>Creates the decision over the host's calls.</summary>
    /// <param name="attach">Attaches the layer with its size of that moment.</param>
    /// <param name="detach">Detaches the layer.</param>
    /// <param name="driverLoaded">Tells whether the display driver has registered with the host.</param>
    public LayerAttachment(Action attach, Action detach, Func<bool> driverLoaded)
    {
        ArgumentNullException.ThrowIfNull(attach);
        ArgumentNullException.ThrowIfNull(detach);
        ArgumentNullException.ThrowIfNull(driverLoaded);
        _attach = attach;
        _detach = detach;
        _driverLoaded = driverLoaded;
    }

    /// <summary>Gets a value indicating whether the host has the layer.</summary>
    public bool IsAttached { get; private set; }

    /// <summary>
    /// Gets a value indicating whether the driver is still to load, so that the caller goes on with
    /// <see cref="CheckDriver"/>, a fraction of a second apart.
    /// </summary>
    public bool WaitsForDriver => IsAttached && !_driverReady;

    /// <summary>
    /// Attaches the layer at the start, whether the scene is active or not. A start takes the scene
    /// as active, whatever an earlier run left: the caller reports an inactive scene right afterwards
    /// with <see cref="SceneInactive"/>, before the first <see cref="CheckDriver"/>.
    /// </summary>
    public void Attach()
    {
        if (!IsAttached)
        {
            _sceneActive = true;
            _attach();
            IsAttached = true;
        }
    }

    /// <summary>The scene went inactive, or to the background.</summary>
    public void SceneInactive()
    {
        _sceneActive = false;
        Apply();
    }

    /// <summary>The scene is active: the layer goes back to the host if it was taken.</summary>
    public void SceneActive()
    {
        _sceneActive = true;
        Attach();
    }

    /// <summary>Looks for the driver, and detaches the layer of an inactive scene once it is ready.</summary>
    public void CheckDriver()
    {
        if (WaitsForDriver)
        {
            _driverReady = _driverSeen;
            _driverSeen = _driverSeen || _driverLoaded();
            Apply();
        }
    }

    /// <summary>Detaches the layer, also before the driver has loaded: the game's time on the screen is over.</summary>
    public void Detach()
    {
        if (IsAttached)
        {
            // Not tried twice: a host that refuses has no layer, or no longer runs.
            IsAttached = false;
            _detach();
        }
    }

    private void Apply()
    {
        if (!_sceneActive && _driverReady)
        {
            Detach();
        }
    }
}
