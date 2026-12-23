// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using Paneport.Core.Compat;
using Paneport.Core.Library;
using Paneport.Core.Sessions;
using Paneport.Core.Tests.Compat;
using Xunit;

namespace Paneport.Core.Tests.Sessions;

// S6.5.4: the runtime harness's case session_config starts console.exe with what the app starts the
// title of its fixture entry with. The harness cannot run .NET, so this test holds the case, its
// expected output and the entry together.
public sealed class SessionConfigCaseTests
{
    private const string Folder = "/library/local-session-config";

    [Fact]
    public void TheHarnessCaseStartsWhatTheAppStarts()
    {
        var result = TitleEntryJson.Read(
            File.ReadAllBytes(Runtime("fixtures", "local-session-config.json")),
            CompatLayer.Device,
            TitleId.Local("session-config"));
        var settings = CompatPrecedence.Merge(TitleId.Local("session-config"), null, result.Entry);
        var (config, problem) = GameSessionConfig.Create(settings, Folder, "de-DE", "/caches", 120, ScreenPixels.Unknown);
        using var document = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "session_config.json")));
        var harness = document.RootElement;

        Assert.Null(problem);
        Assert.Equal(harness.GetProperty("program").GetString(), config!.Program);
        Assert.Equal(harness.GetProperty("arguments").EnumerateArray().Select(argument => argument.GetString()), config.Arguments);
        Assert.Equal(
            harness.GetProperty("environment").EnumerateObject().Select(variable => KeyValuePair.Create(variable.Name, variable.Value.GetString()!)),
            config.Environment);
        Assert.True(harness.GetProperty("program_folder").GetBoolean());
        Assert.Equal(Folder, config.ProgramFolder);

        List<string> expected =
        [
            .. config.Arguments.Select((argument, index) => $"= session: argument {index + 1}: {argument}"),
            @"= session: working directory: D:\",
            .. config.Environment.Select(variable => $"= session: environment: {variable.Key}={variable.Value}"),
            "= result: pass",
        ];
        Assert.Equal(expected, File.ReadAllLines(Runtime("expected", harness.GetProperty("expected").GetString()!)));
    }

    // The two cases that start their program in another folder than its own: in the install folder, and
    // in a folder beside the program's. The harness gives the prefix's drive C: as the install folder.
    [Theory]
    [InlineData("session_working_folder", @"D:\")]
    [InlineData("session_working_folder_below", @"D:\windows\system32")]
    public void TheWorkingFolderCasesStartWhatTheAppStarts(string name, string shown)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", name + ".json")));
        var harness = document.RootElement;
        var drive = Directory.CreateTempSubdirectory("paneport-tests-");
        try
        {
            drive.CreateSubdirectory("windows/system32");
            var folder = harness.GetProperty("working_folder").GetString()!;
            var settings = CompatPrecedence.Merge(TitleId.Local("session-config"), null, new TitleEntry
            {
                Id = new TitleEntryId { Slug = "session-config", ExeSha256 = [new string('a', 64)] },
                Executable = new ExecutableSpec
                {
                    Path = "paneport-tests/" + harness.GetProperty("program").GetString(),
                    WorkingDirectory = folder,
                    Arguments = ["--session"],
                },
                Architecture = TitleArchitecture.X64,
            });
            var (config, problem) = GameSessionConfig.Create(
                settings, drive.FullName, "en-US", "/caches", 120, ScreenPixels.Unknown);

            Assert.Null(problem);
            Assert.Equal(folder, config!.WorkingFolder);
            Assert.Equal(
                harness.GetProperty("environment").EnumerateObject().Select(variable => KeyValuePair.Create(variable.Name, variable.Value.GetString()!)),
                config.Environment);
            List<string> expected =
            [
                "= session: argument 1: --session",
                "= session: working directory: " + shown,
                .. config.Environment.Select(variable => $"= session: environment: {variable.Key}={variable.Value}"),
                "= result: pass",
            ];
            Assert.Equal(expected, File.ReadAllLines(Runtime("expected", harness.GetProperty("expected").GetString()!)));
        }
        finally
        {
            drive.Delete(recursive: true);
        }
    }

    // The case input_game_xinput puts a foreign xinput1_3.dll beside its program and shows that Wine
    // loads its own, which holds for a game only with the load order that the app sets.
    [Fact]
    public void TheForeignXInputCaseHasTheAppsLoadOrder()
    {
        var settings = CompatPrecedence.Merge(
            TitleId.Local("session-config"),
            null,
            TitleEntryJson.Read(
                File.ReadAllBytes(Runtime("fixtures", "local-session-config.json")),
                CompatLayer.Device,
                TitleId.Local("session-config")).Entry);
        var (config, _) = GameSessionConfig.Create(settings, Folder, "de-DE", "/caches", 120, ScreenPixels.Unknown);
        using var document = JsonDocument.Parse(File.ReadAllBytes(Runtime("cases", "input_game_xinput.json")));

        var variable = Assert.Single(document.RootElement.GetProperty("environment").EnumerateObject());
        Assert.Contains(KeyValuePair.Create(variable.Name, variable.Value.GetString()!), config!.Environment);
        Assert.Equal("WINEDLLOVERRIDES", variable.Name);
    }

    private static string Runtime(params string[] parts) =>
        CompatTestFiles.Repository(["tests", "runtime", .. parts]);
}
