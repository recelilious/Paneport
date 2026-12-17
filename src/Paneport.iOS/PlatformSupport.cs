// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.Versioning;

// The platform analyzer takes code for iOS to run on Mac Catalyst too. The app does not, and the
// background task of the downloads (BGContinuedProcessingTask) does not exist there.
[assembly: UnsupportedOSPlatform("maccatalyst")]
