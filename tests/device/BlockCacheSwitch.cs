// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Globalization;
using Paneport.Core.Logging;

namespace Paneport.DeviceTest;

// Whether the console's session keeps FEX's cache of translated blocks (docs/design/runtime-ios.md
// section 4.7), so that a tester can measure on a device what the cache saves. It is off at each
// launch of the app, and only this flavor has it: no title can choose it, and the released app names
// no place for the files. They lie in the prefix that the console uses. Pure, which
// Paneport.Core.Tests compiles too.
internal sealed class BlockCacheSwitch
{
    private const string FolderName = "paneport-block-cache";

    private static readonly KeyValuePair<string, string>[] s_variables =
    [
        new("FEX_DISKCACHE", "1"),
        new("FEX_DISKCACHEPATH", $"C:/{FolderName}/"),
    ];

    private readonly string _folder;
    private bool _isOn;

    public BlockCacheSwitch(string prefixFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(prefixFolder);
        _folder = Path.Combine(prefixFolder, "drive_c", FolderName);
    }

    // The variables for a session that starts now.
    public IReadOnlyList<KeyValuePair<string, string>> SessionVariables => _isOn ? s_variables : [];

    public DeveloperToolViewModel CreatePage(ILog log) => new(
        "Block cache",
        "FEX can keep the code that it translated in files, so that a program starts faster the next time. Turn it on before the console's session starts, and again after each launch of the app: it is off at every launch. To measure it, delete the files, then run compile.exe in two launches with the cache on and compare the times of its first pass. compile.exe ends without waiting until FEX has written its blocks, so the second launch may find only a part of them. Not yet verified on device.",
        [
            new DeveloperAction("Turn on", _ => Task.FromResult(Set(true))),
            new DeveloperAction("Turn off", _ => Task.FromResult(Set(false))),
            new DeveloperAction("Show the files", _ => Task.FromResult(Describe())),
            new DeveloperAction("Delete the files", _ => Task.FromResult(Delete())),
        ],
        log,
        Describe());

    private string Set(bool on)
    {
        _isOn = on;
        return Describe();
    }

    private string Delete()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }

        return Describe();
    }

    private string Describe()
    {
        var state = _isOn ? "On for a session that starts now." : "Off for a session that starts now.";
        if (!Directory.Exists(_folder))
        {
            return $"{state} No files.";
        }

        var files = new DirectoryInfo(_folder).GetFiles("*", SearchOption.AllDirectories);
        return string.Create(CultureInfo.InvariantCulture, $"{state} Files: {files.Length}, with {files.Sum(file => file.Length)} bytes.");
    }
}
