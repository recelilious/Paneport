// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Prefixes;
using Paneport.Core.Storage;
using Paneport.Core.Tests.Compat;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.Prefixes;

// A container and a bundled template in a temporary folder, with helpers to build a template, to
// run the installer over it and to read a tree back as text, so that a test compares whole trees.
internal sealed class PrefixWorkspace : IDisposable
{
    public const string Windows = "drive_c/windows/";

    private readonly TemporaryFolder _folder = new();

    public PrefixWorkspace()
    {
        Container = _folder.FileOf("container");
        Template = _folder.FileOf("bundle/wine/prefix-template");
        Directory.CreateDirectory(Container);
    }

    public string Container { get; }

    public string Template { get; }

    public string PrefixesFolder => StorageLayout.PathOf(Container, StorageLayout.Prefixes);

    public string Prefix => Path.Combine(PrefixesFolder, PrefixNames.Shared);

    public FakeBackupMarks Marks { get; } = new();

    public RecordingLog Log { get; } = new();

    // Writes a template: the files by relative path, and its marker, replacing an earlier template.
    public void MakeTemplate(int version, IReadOnlyDictionary<string, string> files, params string[] replaceOnUpdate)
    {
        if (Directory.Exists(Template))
        {
            Directory.Delete(Template, recursive: true);
        }

        Directory.CreateDirectory(Template);
        foreach (var (path, content) in files)
        {
            Write(Template, path, content);
        }

        var replace = string.Join(",", replaceOnUpdate.Select(folder => $"\"{folder}\""));
        Write(
            Template,
            TemplateMarker.FileName,
            $"{{ \"schema\": 1, \"version\": {version}, \"wineRevision\": \"rev{version}\", \"replaceOnUpdate\": [{replace}] }}");
    }

    // The bundle's wine folder, which holds the sources of the materialized files.
    public string WineFolder => Path.GetDirectoryName(Template)!;

    // Writes a template whose marker lists files to materialize, each path of the prefix with its
    // source relative to the wine folder, and writes the sources that are given (a listed source
    // that is not given stays missing).
    public void MakeMaterializedTemplate(
        int version,
        IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, string> materialize,
        IReadOnlyDictionary<string, string> sources,
        params string[] replaceOnUpdate)
    {
        MakeTemplate(version, files, replaceOnUpdate);
        foreach (var (from, content) in sources)
        {
            Write(WineFolder, from, content);
        }

        var replace = string.Join(",", replaceOnUpdate.Select(folder => $"\"{folder}\""));
        var list = string.Join(",", materialize.Select(pair => $"{{ \"path\": \"{pair.Key}\", \"from\": \"{pair.Value}\" }}"));
        Write(
            Template,
            TemplateMarker.FileName,
            $"{{ \"schema\": 1, \"version\": {version}, \"wineRevision\": \"rev{version}\", \"replaceOnUpdate\": [{replace}], \"materialize\": [{list}] }}");
    }

    // Writes a template whose marker lists both files to materialize and registry rules.
    public void MakeMaterializedRegistryTemplate(
        int version,
        IReadOnlyDictionary<string, string> files,
        IReadOnlyDictionary<string, string> materialize,
        IReadOnlyDictionary<string, string> sources,
        string rules,
        params string[] replaceOnUpdate)
    {
        MakeMaterializedTemplate(version, files, materialize, sources, replaceOnUpdate);
        var path = Path.Combine(Template, TemplateMarker.FileName);
        var marker = File.ReadAllText(path);
        Write(Template, TemplateMarker.FileName, $"{marker[..^1]}, \"registry\": [{rules}] }}");
    }

    // Writes a template whose marker lists registry rules, as JSON objects.
    public void MakeRegistryTemplate(int version, IReadOnlyDictionary<string, string> files, string rules, params string[] replaceOnUpdate)
    {
        MakeTemplate(version, files, replaceOnUpdate);
        var replace = string.Join(",", replaceOnUpdate.Select(folder => $"\"{folder}\""));
        Write(
            Template,
            TemplateMarker.FileName,
            $"{{ \"schema\": 1, \"version\": {version}, \"wineRevision\": \"rev{version}\", \"replaceOnUpdate\": [{replace}], \"registry\": [{rules}] }}");
    }

    // What the installer asks for the free space, or null for one that cannot ask.
    public Func<string, long?>? FreeBytes { get; set; }

    public PrefixInstaller Installer(IPrefixFiles? files = null) =>
        new(Container, Template, files ?? new PhysicalPrefixFiles(), Marks, Log, FreeBytes);

    public Task<PrefixInstallResult> Install(IPrefixFiles? files = null) =>
        Installer(files).InstallAsync(PrefixNames.Shared, CancellationToken.None);

    public static void Write(string root, string relative, string content)
    {
        var path = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    // Every entry of a tree as "path" for a folder and "path=content" for a file, in path order. The
    // installer's list of template files is left out, since a template does not hold it; ListOf reads it.
    public static IReadOnlyList<string> Tree(string root) =>
    [
        .. new PhysicalPrefixFiles().List(root).Where(entry => entry.Path != TemplateFileList.FileName).Select(entry => entry.Kind switch
        {
            PrefixEntryKind.File => $"{entry.Path}={File.ReadAllText(Path.Combine(root, entry.Path.Replace('/', Path.DirectorySeparatorChar)))}",
            PrefixEntryKind.Symlink => $"{entry.Path}->{entry.LinkTarget}",
            _ => entry.Path + "/",
        }),
    ];

    // The paths in the installed prefix's list of template files.
    public IReadOnlySet<string> ListOf()
    {
        Assert.True(TemplateFileList.TryParse(File.ReadAllBytes(Path.Combine(Prefix, TemplateFileList.FileName)), out var paths));
        return paths;
    }

    public void Dispose() => _folder.Dispose();
}
