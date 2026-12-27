// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Files;
using Paneport.Core.ViewModels.Shelf;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Files;

/// <summary>What the pages of the file manager share.</summary>
public sealed class FileDeskTests : IDisposable
{
    private readonly FileWorkspace _workspace = new();

    public void Dispose() => _workspace.Dispose();

    [Fact]
    public void ARefusalThatCameAfterTheOneThatWasReadStays()
    {
        var fakes = new FakeServices();
        using var manager = _workspace.Manager();
        var desk = new FileDesk(manager, new FakeFilePages(), fakes.UserDefaults, fakes.Dispatcher, fakes.Time, fakes.Log);
        desk.Refuse(FileTexts.StillWorking);
        desk.Refuse(FileTexts.Refusal(FileProblem.NoSpace));

        desk.DismissRefusalCommand.Execute(FileTexts.StillWorking);
        Assert.Equal(FileTexts.Refusal(FileProblem.NoSpace), desk.Refusal);

        desk.DismissRefusalCommand.Execute(FileTexts.Refusal(FileProblem.NoSpace));
        Assert.Equal(string.Empty, desk.Refusal);
    }
}
