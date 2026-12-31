// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// An entry of a package that refuses the build: why, in which package, and its name as the package
// writes it. The names are those of Valve's files, so they hold no local path.
internal sealed record ClientEntryProblem(ClientInstallRefusal Refusal, string Package, string Entry);
