// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Compat;

/// <summary>
/// The user's defaults (C-0008 section 1): one set of settings for all titles. It holds only the fields
/// that the contract's table of the order allows it, with the names and value rules of a title's entry.
/// A null field, or member of one, is not set and takes no part in the precedence.
/// </summary>
public sealed record UserDefaults
{
    /// <summary>Gets the defaults in which nothing is set.</summary>
    public static UserDefaults Empty { get; } = new();

    /// <summary>Gets the runtimes.</summary>
    public IReadOnlyList<string>? Runtimes { get; init; }

    /// <summary>Gets the JIT pool size in MiB.</summary>
    public int? JitPoolMiB { get; init; }

    /// <summary>Gets the translator options.</summary>
    public IReadOnlyDictionary<string, string>? Translator { get; init; }

    /// <summary>Gets the graphics settings, the app's <c>heatPreset</c> among them.</summary>
    public GraphicsSettings? Graphics { get; init; }

    /// <summary>Gets which Wine prefix titles run in.</summary>
    public PrefixMode? Prefix { get; init; }

    /// <summary>Gets the layout of the on-screen controls.</summary>
    public string? TouchLayout { get; init; }

    /// <summary>Gets how titles are operated, by control presets.</summary>
    public ControlPresetSettings? ControlPresets { get; init; }

    /// <summary>Gets how titles are shown and controlled, and their language.</summary>
    public PlaySettings? Play { get; init; }
}
