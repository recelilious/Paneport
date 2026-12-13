// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

namespace Paneport.Tests.Fakes;

// One call of the fake background task's Report.
internal sealed record BackgroundReport(long Completed, long Total, string Title, string Subtitle);
