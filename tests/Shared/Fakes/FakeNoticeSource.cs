// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;

namespace Paneport.Tests.Fakes;

// Notices held in memory by path, made from a sample index of made-up components, for the tests of
// the licenses screen. A path that it does not hold reads as missing.
internal sealed class FakeNoticeSource : INoticeSource
{
    private readonly Dictionary<string, string> _files = new(StringComparer.Ordinal);

    // The sample: three components whose names sort as section 1 of release-engineering.md orders
    // them, one with a credit, each with a text of two paragraphs.
    public static FakeNoticeSource Sample()
    {
        var source = new FakeNoticeSource();
        source[NoticeIndex.Path] = SampleIndex;
        source["texts/01-alder-sample.txt"] = "Alder Sample\nMIT\n\nPermission is hereby granted to test.\nSecond line.\n";
        source["texts/02-birch-sample.txt"] = "Birch Sample\r\nLGPL-2.1-only\r\n\r\nThe Birch text.\r\n";
        source["texts/03-cedar-sample.txt"] = "Cedar Sample\nBSD-3-Clause\n\n\n\nThe Cedar text.";
        return source;
    }

    public const string SampleIndex = """
        {
          "format": 1,
          "components": [
            { "name": "Alder Sample", "license": "MIT", "category": "Allowed", "sources": ["Alder.Sample 1.0.0"], "text": "texts/01-alder-sample.txt" },
            { "name": "Birch Sample", "license": "LGPL-2.1-only", "category": "Conditional", "sources": ["Birch.Sample 2.0.0"], "text": "texts/02-birch-sample.txt" },
            { "name": "Cedar Sample", "license": "BSD-3-Clause", "category": "Allowed", "sources": ["example/cedar 0123456789abcdef0123456789abcdef01234567"], "text": "texts/03-cedar-sample.txt", "credit": "Portions of this software are the work of the Cedar Sample authors." }
          ]
        }
        """;

    public string this[string path]
    {
        set => _files[path] = value;
    }

    public List<string> Reads { get; } = [];

    public void Remove(string path) => _files.Remove(path);

    public Task<string?> ReadAsync(string path, CancellationToken cancellationToken)
    {
        Reads.Add(path);
        return Task.FromResult(_files.TryGetValue(path, out var text) ? text : null);
    }
}
