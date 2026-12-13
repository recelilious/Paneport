// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Xunit;

namespace Paneport.Core.Tests;

public sealed class InstallStateTests
{
    [Fact]
    public void DefaultIsNotInstalled()
    {
        var state = default(InstallState);

        Assert.Equal(InstallStatus.NotInstalled, state.Status);
        Assert.Null(state.DownloadProgress);
        Assert.Equal(InstallState.NotInstalled, state);
    }

    [Fact]
    public void InstalledAndUpdatePendingHaveNoProgress()
    {
        Assert.Equal(InstallStatus.Installed, InstallState.Installed.Status);
        Assert.Null(InstallState.Installed.DownloadProgress);
        Assert.Equal(InstallStatus.UpdatePending, InstallState.UpdatePending.Status);
        Assert.Null(InstallState.UpdatePending.DownloadProgress);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.42)]
    [InlineData(1.0)]
    public void DownloadingKeepsItsProgress(double progress)
    {
        var state = InstallState.Downloading(progress);

        Assert.Equal(InstallStatus.Downloading, state.Status);
        Assert.Equal(progress, state.DownloadProgress);
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.4)]
    [InlineData(1.0)]
    public void QueuedPausedAndFailedKeepTheirProgress(double progress)
    {
        Assert.Equal(InstallStatus.Queued, InstallState.Queued(progress).Status);
        Assert.Equal(progress, InstallState.Queued(progress).DownloadProgress);
        Assert.Equal(InstallStatus.Paused, InstallState.Paused(progress).Status);
        Assert.Equal(progress, InstallState.Paused(progress).DownloadProgress);
        Assert.Equal(InstallStatus.Failed, InstallState.Failed(progress).Status);
        Assert.Equal(progress, InstallState.Failed(progress).DownloadProgress);
    }

    [Fact]
    public void StatesWithTheSameProgressButOtherStatusesDiffer()
    {
        Assert.NotEqual(InstallState.Queued(0.5), InstallState.Paused(0.5));
        Assert.NotEqual(InstallState.Paused(0.5), InstallState.Failed(0.5));
        Assert.NotEqual(InstallState.Downloading(0.5), InstallState.Paused(0.5));
    }

    [Theory]
    [InlineData(-0.01)]
    [InlineData(1.01)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void DownloadingRejectsProgressOutsideZeroToOne(double progress)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallState.Downloading(progress));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallState.Queued(progress));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallState.Paused(progress));
        Assert.Throws<ArgumentOutOfRangeException>(() => InstallState.Failed(progress));
    }
}
