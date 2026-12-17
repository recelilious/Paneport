// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Paneport.Core.About;
using Paneport.Tests.Fakes;
using Xunit;

namespace Paneport.Core.Tests.About;

// S9.0.1: the notices index of release-engineering.md section 2, read from a sample of made-up
// components, and every way in which an index cannot be read.
public sealed class NoticeIndexTests
{
    [Fact]
    public void TheSampleIndexIsReadInItsOrder()
    {
        var index = NoticeIndex.Parse(FakeNoticeSource.SampleIndex);

        Assert.NotNull(index);
        Assert.Equal(1, index.Format);
        Assert.Equal(["Alder Sample", "Birch Sample", "Cedar Sample"], index.Components.Select(static component => component.Name));
        var cedar = index.Components[2];
        Assert.Equal("BSD-3-Clause", cedar.License);
        Assert.Equal("Allowed", cedar.Category);
        Assert.Equal(["example/cedar 0123456789abcdef0123456789abcdef01234567"], cedar.Sources);
        Assert.Equal("texts/03-cedar-sample.txt", cedar.Text);
        Assert.Equal("Portions of this software are the work of the Cedar Sample authors.", cedar.Credit);
        Assert.Null(index.Components[0].Credit);
    }

    [Fact]
    public void AMemberThatFormatOneDoesNotDefineIsSkipped()
    {
        var index = NoticeIndex.Parse("""{"format":1,"generator":"later","components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"texts/01-a.txt","homepage":"x"}]}""");

        Assert.NotNull(index);
        Assert.Equal("A", Assert.Single(index.Components).Name);
    }

    [Fact]
    public void AnEmptyListIsAnIndex()
    {
        var index = NoticeIndex.Parse("""{"format":1,"components":[]}""");

        Assert.NotNull(index);
        Assert.Empty(index.Components);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"format":2,"components":[]}""")]
    [InlineData("""{"components":[]}""")]
    [InlineData("""{"format":1}""")]
    [InlineData("""{"format":1,"components":null}""")]
    [InlineData("""{"format":1,"components":[],}""")]
    [InlineData("""{"format":1,"format":1,"components":[]}""")]
    [InlineData("""{"format":1,/* a comment */"components":[]}""")]
    [InlineData("""{"format":1,"components":[{"license":"MIT","category":"Allowed","sources":[],"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":null,"license":"MIT","category":"Allowed","sources":[],"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"","license":"MIT","category":"Allowed","sources":[],"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"","category":"Allowed","sources":[],"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":null,"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":""}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"../index.json"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"texts/../../x"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"/etc/hosts"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"texts\\a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"C:a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"texts//a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[],"text":"./a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[null]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":"Allowed","sources":[null],"text":"texts/a.txt"}]}""")]
    [InlineData("""{"format":1,"components":[{"name":"A","license":"MIT","category":null,"sources":[],"text":"texts/a.txt"}]}""")]
    public void AnIndexThatCannotBeReadGivesNothing(string json) => Assert.Null(NoticeIndex.Parse(json));
}
