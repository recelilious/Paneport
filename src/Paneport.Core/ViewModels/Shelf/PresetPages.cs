// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.Controls;
using Paneport.Core.Hosting;
using Paneport.Core.Library;
using Paneport.Core.Logging;

namespace Paneport.Core.ViewModels.Shelf;

// What the pages of the control presets are made of, which a head with no presets lacks.
internal sealed record PresetPages(ControlPresetLibrary Library, ControlPresetDesk Desk, ITextClipboard? Clipboard)
{
    public PresetsPageViewModel Open(TitleId? place, string name, ILog log) =>
        new(place, name, Library, Desk, Clipboard, log);
}
