// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Library;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Library;

// The list in memory: a sync that a sign-out outlived must not bring the list back.
public sealed class OwnedAppsTests
{
    [Fact]
    public void AListOfAnEarlierEpochIsDropped()
    {
        var owned = new OwnedApps();
        var app = FakeLibrarySource.App(LibraryWorkspace.AppId, "Lantern Test App", "Lantern", 1, LibraryWorkspace.Game());
        var epoch = owned.Epoch;
        Assert.Equal([app], owned.Set([app], [], "english", null, epoch));

        owned.Clear();

        Assert.Null(owned.Set([app], [], "english", null, epoch));
        owned.Refresh(app, "english");
        Assert.Empty(owned.Ids());

        // Nor does the next account's list bring back an app that it could not fetch.
        Assert.Empty(owned.Set([], [app.AppId], "english", null, owned.Epoch)!);
    }
}
