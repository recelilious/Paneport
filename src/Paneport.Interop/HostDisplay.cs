// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Interop;

/// <summary>
/// The display group of version 1.8 (<c>paneport/display.h</c>, C-0005 section 2): the game
/// view's <c>CAMetalLayer</c> and its size, which the host hands to the Wine fork's display driver
/// and the graphics layers. Every call runs on the main thread, and the host tells the fork before
/// the call returns, so that the fork no longer uses the layer once <see cref="Detach"/> returned.
/// </summary>
public static unsafe class HostDisplay
{
    /// <summary>
    /// Hands the game view's layer to the host (<c>pp_display_attach</c>). The caller keeps the
    /// layer alive, and gives it to no other owner, until <see cref="Detach"/> returned; the host
    /// never touches it. Main thread only.
    /// </summary>
    /// <param name="layer">The <c>CAMetalLayer</c>, as a pointer. Not 0.</param>
    /// <param name="size">The layer's size.</param>
    /// <exception cref="HostException">
    /// The layer is 0, the size is outside the limits of <see cref="HostDisplaySize"/> or not finite,
    /// a layer is attached already (<see cref="HostStatus.Busy"/>), the host is not running, or the
    /// thread is not the main thread.
    /// </exception>
    public static void Attach(nint layer, HostDisplaySize size)
    {
        var native = ToNative(size);
        HostCalls.Check(NativeMethods.DisplayAttach((void*)layer, &native));
    }

    /// <summary>
    /// Reports a new size, scale or refresh rate of the attached layer (<c>pp_display_resize</c>).
    /// Main thread only.
    /// </summary>
    /// <param name="size">The new size.</param>
    /// <exception cref="HostException">
    /// The size is outside the limits, no layer is attached (<see cref="HostStatus.NoDisplay"/>), the
    /// host is not running, or the thread is not the main thread.
    /// </exception>
    public static void Resize(HostDisplaySize size)
    {
        var native = ToNative(size);
        HostCalls.Check(NativeMethods.DisplayResize(&native));
    }

    /// <summary>
    /// Takes the layer back (<c>pp_display_detach</c>). The caller may release it once the call
    /// returned. <c>pp_shutdown</c> detaches a layer that is still attached. Main thread only.
    /// </summary>
    /// <exception cref="HostException">
    /// No layer is attached (<see cref="HostStatus.NoDisplay"/>), the host is not running, or the
    /// thread is not the main thread.
    /// </exception>
    public static void Detach() => HostCalls.Check(NativeMethods.DisplayDetach());

    /// <summary>
    /// Tells whether the fork's display driver has loaded (<c>pp_display_driver_loaded</c>, version
    /// 1.15). It asks for the display once, at the program's first window, so a layer that is detached
    /// before then leaves the session without a picture until it ends. Main thread only.
    /// </summary>
    /// <returns>True once the driver has registered for changes of the display.</returns>
    /// <exception cref="HostException">The host is not running, or the thread is not the main thread.</exception>
    public static bool DriverLoaded()
    {
        uint loaded;
        HostCalls.Check(NativeMethods.DisplayDriverLoaded(&loaded));
        return loaded != 0;
    }

    private static NativeDisplaySize ToNative(HostDisplaySize size) =>
        new()
        {
            StructSize = (uint)sizeof(NativeDisplaySize),
            Reserved = 0,
            Width = size.Width,
            Height = size.Height,
            Scale = size.Scale,
            RefreshRate = size.RefreshRate,
        };
}
