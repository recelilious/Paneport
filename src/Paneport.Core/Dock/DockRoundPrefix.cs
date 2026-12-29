// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Downloads;
using Paneport.Core.Logging;
using Paneport.Core.Prefixes;

namespace Paneport.Core.Dock;

/// <summary>
/// The prefix of the second or of the third round of the first try (<c>docs/design/dock-host.md</c>
/// section 10), which is made for one round and deleted after it. The device test flavor has one of
/// each for the life of the app and deletes with it at launch what a run left that did not come to
/// its end.
/// </summary>
/// <remarks>
/// UI thread. Each deletion waits for the one before it, so one that began at launch is over before
/// a round makes the prefix.
/// </remarks>
public sealed class DockRoundPrefix
{
    /// <summary>The prefix of the second round. No title's prefix has its name, and nothing else
    /// uses it.</summary>
    public const string Name = "dock-second-round";

    /// <summary>The prefix of the third round.</summary>
    public const string ThirdName = "dock-third-round";

    private readonly string[] _folders;
    private readonly ILog _log;
    private Task _last = Task.CompletedTask;

    /// <summary>Gets the name of the prefix.</summary>
    public string PrefixName { get; }

    /// <summary>Creates the object. Nothing is made or deleted.</summary>
    /// <param name="prefixes">What makes the prefix.</param>
    /// <param name="shaderCacheRoot">The folder of the shader caches, which can hold one for the round.</param>
    /// <param name="log">The log.</param>
    /// <param name="name">The prefix's name, <see cref="Name"/> or <see cref="ThirdName"/>.</param>
    public DockRoundPrefix(IPrefixInstaller prefixes, string shaderCacheRoot, ILog log, string name = Name)
    {
        ArgumentNullException.ThrowIfNull(prefixes);
        ArgumentException.ThrowIfNullOrWhiteSpace(shaderCacheRoot);
        ArgumentNullException.ThrowIfNull(log);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        PrefixName = name;
        var prefix = prefixes.PathOf(name);

        // An install that was cut short leaves its folder under another name.
        _folders =
        [
            prefix,
            Path.Combine(Path.GetDirectoryName(prefix)!, PrefixInstaller.StagingPrefix + name),
            Path.Combine(shaderCacheRoot, name),
        ];
        _log = log;
    }

    /// <summary>
    /// Deletes the prefix and everything else of the round. A link in it is deleted and never followed. No
    /// session may run in it.
    /// </summary>
    /// <returns>Null when nothing of it is left, and else the kind of the fault.</returns>
    public Task<string?> DeleteAsync()
    {
        var deletion = DeleteAfterAsync(_last);
        _last = deletion;
        return deletion;
    }

    // No deletion fails, so the one before never throws here.
    private async Task<string?> DeleteAfterAsync(Task before)
    {
        await before.ConfigureAwait(false);
        return await Task.Run(Delete).ConfigureAwait(false);
    }

    private string? Delete()
    {
        string? problem = null;
        foreach (var folder in _folders)
        {
            try
            {
                SafeTree.DeleteTree(folder);
            }
            catch (Exception exception)
            {
                problem ??= exception.GetType().Name;
                _log.Write(LogLevel.Warning, nameof(DockRoundPrefix), $"Deleting the files of {PrefixName} failed with {exception.GetType().Name}.");
            }
        }

        return problem;
    }
}
