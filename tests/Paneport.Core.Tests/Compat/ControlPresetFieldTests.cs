// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text;
using Paneport.Core.Compat;
using Paneport.Core.Controls;
using Xunit;

namespace Paneport.Core.Tests.Compat;

// The controlPresets field of a title entry (C-0008 sections 2 and 7), in both layers.
public sealed class ControlPresetFieldTests
{
    [Theory]
    [InlineData(CompatLayer.Bundled)]
    [InlineData(CompatLayer.Device)]
    public void EveryMemberSurvivesWritingAndReading(CompatLayer layer)
    {
        var presets = new ControlPresetSettings
        {
            Kind = ControlPresetKind.KeyboardMouse,
            Gamepad = new() { Preset = "beside-picture", TouchMouse = true },
            KeyboardMouse = new() { Preset = "shooter", TouchMouse = false },
        };

        var result = TitleEntryJson.Read(
            TitleEntryJson.Write(TestEntries.Steam() with { ControlPresets = presets }, layer), layer);

        Assert.Equal(presets, result.Entry?.ControlPresets);
    }

    [Fact]
    public void AMemberThatIsLeftOutStaysUnset()
    {
        var result = Read("\"controlPresets\": { \"gamepad\": { \"touchMouse\": true } }");

        Assert.Equal(new ControlPresetSettings { Gamepad = new() { TouchMouse = true } }, result.Entry?.ControlPresets);
    }

    [Theory]
    [InlineData("\"kind\": \"Gamepad\"", "$.controlPresets.kind")]
    [InlineData("\"kind\": \"mouse\"", "$.controlPresets.kind")]
    [InlineData("\"gamepad\": { \"preset\": \"Standard\" }", "$.controlPresets.gamepad.preset")]
    [InlineData("\"keyboardMouse\": { \"preset\": \"\" }", "$.controlPresets.keyboardMouse.preset")]
    public void AValueOutsideTheContractIsRefused(string member, string path)
    {
        var result = Read($"\"controlPresets\": {{ {member} }}");

        var problem = Assert.Single(result.Problems);
        Assert.Equal((CompatRule.InvalidValue, path), (problem.Rule, problem.Path));
    }

    [Theory]
    [InlineData("\"volume\": 1", CompatRule.UnknownField, "$.controlPresets.volume")]
    [InlineData("\"gamepad\": { \"volume\": 1 }", CompatRule.UnknownField, "$.controlPresets.gamepad.volume")]
    [InlineData(
        "\"keyboardMouse\": { \"volume\": 1 }", CompatRule.UnknownField, "$.controlPresets.keyboardMouse.volume")]
    [InlineData(
        "\"gamepad\": { \"touchMouse\": true, \"touchMouse\": false }",
        CompatRule.DuplicateField,
        "$.controlPresets.gamepad.touchMouse")]
    public void AnUnknownOrRepeatedMemberIsRefused(string member, object rule, string path)
    {
        var result = Read($"\"controlPresets\": {{ {member} }}");

        var problem = Assert.Single(result.Problems);
        Assert.Equal(((CompatRule)rule, path), (problem.Rule, problem.Path));
    }

    [Theory]
    [InlineData("gamepad")]
    [InlineData("keyboardMouse")]
    public void OnlyTheDeviceLayerNamesAPresetOfTheUsersOwn(string kind)
    {
        var field = $"\"controlPresets\": {{ \"{kind}\": {{ \"preset\": \"own-orchard\" }} }}";

        var problem = Assert.Single(Read(field).Problems);
        Assert.Equal(
            (CompatRule.BundledLayer, $"$.controlPresets.{kind}.preset"), (problem.Rule, problem.Path));

        var device = Read(field, CompatLayer.Device);
        var chosen = device.Entry?.ControlPresets?.Of(
            kind == "gamepad" ? ControlPresetKind.Gamepad : ControlPresetKind.KeyboardMouse);
        Assert.Equal("own-orchard", chosen?.Preset);
    }

    private static TitleEntryResult Read(string field, CompatLayer layer = CompatLayer.Bundled) => TitleEntryJson.Read(
        Encoding.UTF8.GetBytes($$"""
            { "schemaVersion": 1, "id": { "steamAppId": 4100000310, "slug": "copper-orchard" },
              "name": "Copper Orchard", {{field}} }
            """),
        layer);
}
