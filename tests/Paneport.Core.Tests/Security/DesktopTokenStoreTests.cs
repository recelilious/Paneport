// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Reflection;
using Paneport.Core.Security;
using Paneport.Core.Tests.Compat;
using Paneport.Desktop.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Security;

// S7.1.9: the desktop head's token store keeps a sign-in in memory. It has nothing to write a file
// with, which the second test checks by the types of its fields. The source
// of InMemoryTokenStore is linked into this project, since the desktop head is an executable that
// no test project can reference.
public sealed class DesktopTokenStoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ASignInIsKeptForTheRunAndDeletedOnRequest()
    {
        var store = new InMemoryTokenStore();
        var saved = new SavedSignIn("account-" + Guid.NewGuid().ToString("N"), new Secret("token-" + Guid.NewGuid().ToString("N")));

        await store.WriteAsync(saved, Token);
        Assert.Equal(saved, await store.ReadAsync(Token));

        await store.DeleteAsync(Token);
        Assert.Null(await store.ReadAsync(Token));
    }

    [Fact]
    public void TheStoreHoldsNoPathAndNoFileSystemObject()
    {
        var fields = typeof(InMemoryTokenStore).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        Assert.All(fields, field =>
        {
            Assert.NotEqual(typeof(string), field.FieldType);
            Assert.NotEqual("System.IO", field.FieldType.Namespace);
        });
    }
}
