// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Input;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// The play field of a title entry (C-0008 section 2), in both layers.
public sealed class PlayFieldTests
{
    [Theory]
    [InlineData(CompatLayer.Bundled)]
    [InlineData(CompatLayer.Device)]
    public void EveryMemberSurvivesWritingAndReading(CompatLayer layer)
    {
        var play = new PlaySettings
        {
            Display = DisplayMode.Side,
            Controls = ControlsMode.TouchOnly,
            Touch = TouchMouseMode.Off,
            Locale = "ja-JP",
        };

        var result = TitleEntryJson.Read(
            TitleEntryJson.Write(TestEntries.Steam() with { Play = play }, layer), layer);

        Assert.Equal(play, result.Entry?.Play);
    }

    [Fact]
    public void AMemberThatIsLeftOutStaysUnset()
    {
        var result = Read("\"play\": { \"controls\": \"auto\" }");

        Assert.Equal(new PlaySettings { Controls = ControlsMode.Auto }, result.Entry?.Play);
    }

    [Theory]
    [InlineData("\"display\": \"Full\"", "$.play.display")]
    [InlineData("\"controls\": \"mouse\"", "$.play.controls")]
    [InlineData("\"touch\": \"tap\"", "$.play.touch")]
    [InlineData("\"locale\": \"zh-cn\"", "$.play.locale")]
    [InlineData("\"locale\": \"xx-XX\"", "$.play.locale")]
    public void AValueOutsideTheContractIsRefused(string member, string path)
    {
        var result = Read($"\"play\": {{ {member} }}");

        var problem = Assert.Single(result.Problems);
        Assert.Equal((CompatRule.InvalidValue, path), (problem.Rule, problem.Path));
    }

    [Fact]
    public void AnUnknownMemberIsRefused()
    {
        var result = Read("\"play\": { \"volume\": \"loud\" }");

        var problem = Assert.Single(result.Problems);
        Assert.Equal((CompatRule.UnknownField, "$.play.volume"), (problem.Rule, problem.Path));
    }

    private static TitleEntryResult Read(string field) => TitleEntryJson.Read(
        Encoding.UTF8.GetBytes($$"""
            { "schemaVersion": 1, "id": { "steamAppId": 4100000310, "slug": "copper-orchard" },
              "name": "Copper Orchard", {{field}} }
            """),
        CompatLayer.Bundled);
}
