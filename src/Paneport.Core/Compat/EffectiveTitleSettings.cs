// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Heat;
using Paneport.Core.Library;

namespace Paneport.Core.Compat;

/// <summary>
/// The settings a title runs with: the schema defaults, the bundled entry, the user's defaults and the
/// device layer, in the order of C-0008 section 1 for each field, with its exceptions.
/// <see cref="CompatPrecedence.Merge"/> makes them.
/// </summary>
/// <remarks>
/// Every field with a schema default holds a value. The others are null when no layer sets them,
/// and the code that uses them decides what that means, such as the JIT flow, which takes its
/// default pool size when <see cref="JitPoolMiB"/> is null (C-0006 section 4).
/// </remarks>
public sealed record EffectiveTitleSettings
{
    /// <summary>Gets the title's identity.</summary>
    public required TitleId Id { get; init; }

    /// <summary>Gets the display name, if a layer sets one.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the program that the Direct path starts, if a layer names one. Its arguments are never
    /// null here. Without it, the title never takes the Direct path.
    /// </summary>
    public ExecutableSpec? Executable { get; init; }

    /// <summary>Gets the architecture of that program, if a layer sets it.</summary>
    public TitleArchitecture? Architecture { get; init; }

    /// <summary>
    /// Gets the classification, member by member from the bundled entry while it counts (see
    /// <see cref="ReviewedClassification"/>) and then from the device layer; null when no layer
    /// classifies anything yet.
    /// </summary>
    public DrmClassification? Drm { get; init; }

    /// <summary>
    /// Gets whether the bundled entry's classification counts, and why not when it does not, for a
    /// title's page to show next to a launch decision other than Direct.
    /// </summary>
    public required ReviewedClassificationUse ReviewedClassification { get; init; }

    /// <summary>
    /// Gets what the launch rule of C-0008 section 5 makes of <see cref="Drm"/>, except that the
    /// Direct path needs a program to start (C-0007 section 5): without an <see cref="Executable"/>,
    /// a classification that allows the Direct path gives the Dock path, or a refusal for a local
    /// title, which is refused otherwise only for a Steam file in it.
    /// </summary>
    public required LaunchDecision Launch { get; init; }

    /// <summary>
    /// Gets whether the user chose to start this title without Steam, which is never so for a local
    /// title. It changes neither <see cref="Drm"/> nor <see cref="Launch"/>: the choice counts only
    /// while the conditions of C-0007 section 5 hold, which each such start looks at anew.
    /// </summary>
    public bool WithoutSteam { get; init; }

    /// <summary>Gets the graphics APIs the title uses.</summary>
    public required IReadOnlyList<GraphicsApi> GraphicsApi { get; init; }

    /// <summary>Gets the runtimes the title needs.</summary>
    public required IReadOnlyList<string> Runtimes { get; init; }

    /// <summary>
    /// Gets the expected peak memory that a session of the title adds to the app, with every program in it,
    /// in MiB, if a layer sets it.
    /// </summary>
    public int? MemoryEstimateMiB { get; init; }

    /// <summary>Gets the JIT pool size in MiB, if a layer sets it.</summary>
    public int? JitPoolMiB { get; init; }

    /// <summary>Gets the translator options.</summary>
    public required IReadOnlyDictionary<string, string> Translator { get; init; }

    /// <summary>Gets the internal resolution as a fraction of the output.</summary>
    public required double RenderScale { get; init; }

    /// <summary>Gets how MetalFX upscales the internal resolution.</summary>
    public required MetalFxMode MetalFx { get; init; }

    /// <summary>Gets the frame-rate cap, if a layer sets one.</summary>
    public int? FrameRateCap { get; init; }

    /// <summary>
    /// Gets the heat preset that the user chose, for this title or for all, or null for the app's own.
    /// </summary>
    public HeatPreset? HeatPreset { get; init; }

    /// <summary>Gets the shape of the monitor that the game sees.</summary>
    public required AspectRatio AspectRatio { get; init; }

    /// <summary>Gets how the title is operated, by control presets (C-0008 section 7).</summary>
    public EffectiveControlPresets ControlPresets { get; init; } = EffectiveControlPresets.Default;

    /// <summary>
    /// Gets how the title is shown and controlled, member by member; a member that no layer sets is null,
    /// and the code that uses it decides what that means.
    /// </summary>
    public PlaySettings Play { get; init; } = new();

    /// <summary>Gets the environment variables for the game.</summary>
    public required IReadOnlyDictionary<string, string> Environment { get; init; }

    /// <summary>Gets the helper programs the session refuses to start.</summary>
    public required IReadOnlyList<string> BlockedExecutables { get; init; }

    /// <summary>Gets the programs that run beside the game and do not keep the session.</summary>
    public required IReadOnlyList<string> HelperExecutables { get; init; }

    /// <summary>Gets which Wine prefix the title runs in.</summary>
    public required PrefixMode Prefix { get; init; }

    /// <summary>
    /// Gets the name of the on-screen gamepad's layout: <c>standard</c> unless a layer names another
    /// (docs/design/input.md section 10). The name is well-formed but not necessarily one that this
    /// build ships; <see cref="Input.PadLayout.Find"/> turns it into a layout and falls back to the
    /// standard one.
    /// </summary>
    public required string TouchLayout { get; init; }

    /// <summary>Gets the stored rating, or <see cref="CompatRating.Untested"/> without one.</summary>
    public required CompatRating Rating { get; init; }

    /// <summary>Gets the test reports of the bundled entry.</summary>
    public required IReadOnlyList<TestReport> Reports { get; init; }

    /// <summary>Gets the notes of the latest report that has some, or an empty text.</summary>
    public string LatestNotes =>
        Reports.LastOrDefault(report => !string.IsNullOrWhiteSpace(report.Notes))?.Notes ?? string.Empty;
}
