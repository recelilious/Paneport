// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Downloads;

// A manifest that could not be had: Steam grants no access to it, or five attempts failed. The
// run may then read the app again and take the manifests that Steam gives now.
internal sealed class ContentGaveUp(DepotContentFailure failure) : Exception("The content could not be had.")
{
    internal DepotContentFailure Failure { get; } = failure;
}
