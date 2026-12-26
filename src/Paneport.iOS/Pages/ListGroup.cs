// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.ComponentModel;

namespace Paneport.IOS.Pages;

// A group of rows as a list shows it. The key names it within its page, also when its texts change.
internal sealed record ListGroup(string Key, string Header, IReadOnlyList<INotifyPropertyChanged> Rows, string Footer);
