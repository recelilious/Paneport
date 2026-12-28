// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;
using Paneport.Core.Heat;
using Paneport.Core.Logging;
using Paneport.Core.Sessions;
using Paneport.Core.Settings;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>
/// What the page of the defaults and the page of the frame rate by heat show and change: the user's defaults (C-0008
/// section 1), and the two numbers of the preset Custom from the app's settings.
/// </summary>
/// <remarks>
/// A change is written at once, one after the other, and only the member that was changed. After the newest save this
/// holds what is stored, also when that save failed. Both pages share one, so that neither reads beside a save of the
/// other.
/// </remarks>
internal sealed class StoredDefaults(
    IUserDefaultsStore store, ISettingsStore settings, double refreshRate, ILog log)
{
    private int _round;

    /// <summary>Raised after anything that a page shows has changed.</summary>
    public event EventHandler? Changed;

    /// <summary>Gets the highest refresh rate of the screen in Hz, or 0 when it is not known.</summary>
    public int RefreshRate { get; } = GameGraphics.RateIsKnown(refreshRate) ? (int)Math.Round(refreshRate) : 0;

    /// <summary>Gets the user's defaults.</summary>
    public UserDefaults Defaults { get; private set; } = UserDefaults.Empty;

    /// <summary>Gets the two numbers of Custom.</summary>
    public HeatPoints Points { get; private set; } = HeatPoints.Default;

    /// <summary>Gets whether they were read. Nothing changes before.</summary>
    public bool IsRead { get; private set; }

    /// <summary>Gets whether the latest save failed.</summary>
    public bool SaveFailed { get; private set; }

    /// <summary>Gets the preset in force, which is the app's own where none is set.</summary>
    public HeatPreset Preset => Defaults.Graphics?.HeatPreset ?? HeatPreset.Balanced;

    /// <summary>Gets the limit of the defaults that a session applies, however hot the phone gets, or 0.</summary>
    public int Limit => Defaults.Graphics?.FrameRateCap is { } cap
        && !GameGraphics.HoldsNothingBack(cap, RefreshRate) && GameGraphics.CapDivides(cap, RefreshRate) ? cap : 0;

    /// <summary>Gets the latest save, which does not fail.</summary>
    public Task Saved { get; private set; } = Task.CompletedTask;

    /// <summary>Reads both files.</summary>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>A task that completes when they are read.</returns>
    public async Task ReadAsync(CancellationToken cancellationToken)
    {
        // A read beside a save could show the files as they were before it, after the save had shown them.
        Task saved;
        UserDefaults defaults;
        AppSettings values;
        do
        {
            saved = Saved;
            await saved;
            defaults = await store.LoadAsync(cancellationToken);
            values = await settings.LoadAsync(cancellationToken);
        }
        while (saved != Saved);

        Defaults = defaults;
        Points = values.CustomHeatPoints;
        IsRead = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Changes the user's defaults. The change shows at once and is then saved.</summary>
    /// <param name="change">Makes the changed defaults.</param>
    public void Change(Func<UserDefaults, UserDefaults> change)
    {
        if (IsRead)
        {
            Defaults = change(Defaults);
            Changed?.Invoke(this, EventArgs.Empty);
            Save(() => store.UpdateAsync(change, CancellationToken.None));
        }
    }

    /// <summary>Changes the user's defaults once something else is done. The change shows when it is saved.</summary>
    /// <param name="first">What has to be done before. Where it fails, nothing is changed and the save has failed.</param>
    /// <param name="change">Makes the changed defaults.</param>
    public void ChangeAfter(Func<Task> first, Func<UserDefaults, UserDefaults> change)
    {
        if (IsRead)
        {
            Save(async () =>
            {
                await first();
                await store.UpdateAsync(change, CancellationToken.None);
            });
        }
    }

    /// <summary>Changes the two numbers of Custom. They show at once, so that a second tap counts from the first.</summary>
    /// <param name="change">Makes the changed numbers.</param>
    public void ChangePoints(Func<HeatPoints, HeatPoints> change)
    {
        if (IsRead)
        {
            Points = change(Points);
            Changed?.Invoke(this, EventArgs.Empty);
            Save(() => settings.UpdateAsync(
                saved => saved with { CustomHeatPoints = change(saved.CustomHeatPoints) }, CancellationToken.None));
        }
    }

    private void Save(Func<Task> write) => Saved = SaveAsync(write, Saved, ++_round);

    // One save follows another. After the newest one this holds what is stored, also after a failure.
    private async Task SaveAsync(Func<Task> write, Task before, int round)
    {
        await before;
        try
        {
            await write();
            SaveFailed = false;
            log.Write(LogLevel.Information, nameof(StoredDefaults), "Saved the defaults.");
        }
        catch (Exception exception)
        {
            // Only the exception type is logged; its message can hold a local path.
            SaveFailed = true;
            log.Write(LogLevel.Error, nameof(StoredDefaults), $"Saving the defaults failed with {exception.GetType().Name}.");
        }

        if (round == _round)
        {
            try
            {
                var defaults = await store.LoadAsync(CancellationToken.None);
                var values = await settings.LoadAsync(CancellationToken.None);

                // A change that came meanwhile shows already, and its own save reads both again.
                if (round == _round)
                {
                    Defaults = defaults;
                    Points = values.CustomHeatPoints;
                }
            }
            catch (Exception exception)
            {
                log.Write(LogLevel.Warning, nameof(StoredDefaults), $"Reading the defaults failed with {exception.GetType().Name}.");
            }
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }
}
