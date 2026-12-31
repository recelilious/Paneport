// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Compat;

namespace Paneport.Core.Classification;

/// <summary>
/// Looks in a program's import tables for a graphics API that Paneport cannot show yet, so that a game
/// of which no picture was seen can be told from one with a fault of its own
/// (docs/design/pe-classifier.md section 7). It only reads. What it finds is likely and not certain:
/// a program can load such a library without naming it, and can name one that it never draws with.
/// </summary>
public static class GraphicsFinder
{
    /// <summary>The most files that are read for one program, itself included.</summary>
    public const int MaxFiles = 64;

    /// <summary>Finds the graphics API of a program that Paneport cannot show yet.</summary>
    /// <param name="installFolder">The full path of the title's folder.</param>
    /// <param name="program">The program, relative to the folder, with forward slashes.</param>
    /// <param name="cancellationToken">Cancels the look between files.</param>
    /// <returns>
    /// The API, or null when the program and the libraries beside it name none, name Direct3D 10 or 11
    /// too, or could not be read.
    /// </returns>
    public static GraphicsApi? FindUnsupported(
        string installFolder, string program, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(installFolder);
        ArgumentException.ThrowIfNullOrWhiteSpace(program);
        var main = Path.Combine(installFolder, program);
        var beside = LibrariesBeside(main);
        var found = new HashSet<GraphicsApi>();
        var read = new HashSet<string>(StringComparer.Ordinal) { main };
        var next = new Queue<string>(read);
        while (next.TryDequeue(out var file))
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var library in ImportsOf(file))
            {
                var name = BareName(library);
                if (beside.TryGetValue(name, out var own))
                {
                    // Windows takes the file beside the program first, also one that is named like an
                    // API and hands the calls on to another.
                    if (read.Count < MaxFiles && read.Add(own))
                    {
                        next.Enqueue(own);
                    }
                }
                else if (ApiOf(name) is { } api)
                {
                    found.Add(api);
                }
            }
        }

        // A program that names a supported one too most likely draws with that.
        return found.Contains(GraphicsApi.Direct3D11) || found.Contains(GraphicsApi.Direct3D10)
            ? null
            : found.Count > 0 ? found.Max() : null;
    }

    // OpenGL is left out: engines that draw with Direct3D 11 name its library too, and load the one
    // that they draw with by themselves.
    private static GraphicsApi? ApiOf(string name) => name switch
    {
        "d3d8" => GraphicsApi.Direct3D8,
        "d3d9" => GraphicsApi.Direct3D9,
        "d3d10" or "d3d10_1" or "d3d10core" => GraphicsApi.Direct3D10,
        "d3d11" => GraphicsApi.Direct3D11,
        "d3d12" => GraphicsApi.Direct3D12,
        "vulkan-1" => GraphicsApi.Vulkan,
        _ when name.StartsWith("d3dx9_", StringComparison.Ordinal) => GraphicsApi.Direct3D9,
        _ when name.StartsWith("d3dx10_", StringComparison.Ordinal) => GraphicsApi.Direct3D10,
        _ when name.StartsWith("d3dx11_", StringComparison.Ordinal) => GraphicsApi.Direct3D11,
        _ => null,
    };

    // Windows does not tell letter cases apart, and iOS does. A link is not followed.
    private static Dictionary<string, string> LibrariesBeside(string program)
    {
        var libraries = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Path.GetDirectoryName(program) is not { } folder)
        {
            return libraries;
        }

        var options = new EnumerationOptions { AttributesToSkip = FileAttributes.ReparsePoint };
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, "*", options))
            {
                if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                {
                    libraries.TryAdd(BareName(Path.GetFileName(file)), file);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // What was listed until then is enough for a guess.
        }

        return libraries;
    }

    private static IReadOnlyList<string> ImportsOf(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
            return PeImage.Read(stream)?.Imports ?? [];
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private static string BareName(string library)
    {
        var name = library.ToLowerInvariant();
        return name.EndsWith(".dll", StringComparison.Ordinal) ? name[..^4] : name;
    }
}
