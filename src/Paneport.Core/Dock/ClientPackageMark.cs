// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Core.Dock;

// A package as the kept list names it: the SHA-256 of its pin and its file name.
internal sealed record ClientPackageMark(string Sha256, string File);
