// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.About;

/// <summary>What the source link of a build leads to.</summary>
public enum SourceKind
{
    /// <summary>The release's page, whose assets hold every source archive.</summary>
    Release,

    /// <summary>The page of the CI run that built the app, whose artifacts hold every source archive.</summary>
    Run,

    /// <summary>The repository, which holds Paneport's own source but not the archives.</summary>
    Repository,
}
