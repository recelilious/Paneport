// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;

namespace Paneport.DeviceTest.NativePages;

// Invented notices, because a build for the simulator carries none.
internal sealed class SampleNotices : INoticeSource
{
    private const string Index = """
        {
          "format": 1,
          "components": [
            { "name": "Bramble UI", "license": "MIT", "category": "Allowed", "sources": [], "text": "text.txt" },
            { "name": "Fernsound", "license": "LGPL-2.1-or-later", "category": "Conditional", "sources": [],
              "text": "text.txt" },
            { "name": "Harebell Fonts", "license": "OFL-1.1", "category": "Allowed", "sources": [],
              "text": "text.txt" },
            { "name": "Little Archive", "license": "BSD-2-Clause", "category": "Allowed", "sources": [],
              "text": "text.txt" },
            { "name": "Nettle Json", "license": "Apache-2.0", "category": "Allowed", "sources": [],
              "text": "text.txt" },
            { "name": "Pebble Shader Compiler", "license": "Apache-2.0 WITH LLVM-exception", "category": "Allowed",
              "sources": [], "text": "text.txt" },
            { "name": "Quince Images", "license": "Zlib", "category": "Allowed", "sources": [], "text": "text.txt" }
          ]
        }
        """;

    private const string Text = """
        Made-up license

        This text stands in for the text of a license. It has a few paragraphs, as those have, so that the picture
        shows how a long text wraps on the screen and how much of it fits.

        1. The first condition is as long as the conditions of licenses are, and it says nothing that anybody would
        have to follow, because the component does not exist.

        2. The second condition is shorter than the first.

        THE COMPONENT IS PROVIDED "AS IS", WHICH IS EASY TO SAY OF A COMPONENT THAT DOES NOT EXIST.
        """;

    public Task<string?> ReadAsync(string path, CancellationToken cancellationToken) =>
        Task.FromResult<string?>(path == NoticeIndex.Path ? Index : Text);
}
