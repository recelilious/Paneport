// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json.Serialization;

namespace Paneport.Core.Settings;

// The settings file as JSON: a version, so that a later layout can be told apart, and one field
// per setting of AppSettings. Fields that a later version adds are ignored by this one.
internal sealed class SettingsDocument
{
    public const int CurrentVersion = 1;

    [JsonPropertyName("version")]
    public int Version { get; set; }

    [JsonPropertyName("locale")]
    public string? Locale { get; set; }

    // Optional: a file from before the setting, or a value that this version does not know, gives the default.
    [JsonPropertyName("touchMouseMode")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? TouchMouseMode { get; set; }

    // Optional like the touch mode, each on its own: the points are used when the two together are valid.
    [JsonPropertyName("heatPreset")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? HeatPreset { get; set; }

    [JsonPropertyName("heatNormalRate")]
    [JsonConverter(typeof(LenientInt32Converter))]
    public int? HeatNormalRate { get; set; }

    [JsonPropertyName("heatHighRate")]
    [JsonConverter(typeof(LenientInt32Converter))]
    public int? HeatHighRate { get; set; }

    [JsonPropertyName("shelfView")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? ShelfView { get; set; }

    [JsonPropertyName("shelfSource")]
    [JsonConverter(typeof(LenientStringConverter))]
    public string? ShelfSource { get; set; }

    [JsonPropertyName("shelfShowsTools")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? ShelfShowsTools { get; set; }

    [JsonPropertyName("downloadsOnWifiOnly")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? DownloadsOnWifiOnly { get; set; }

    [JsonPropertyName("developerMode")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? DeveloperMode { get; set; }

    [JsonPropertyName("preparationWorked")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? PreparationWorked { get; set; }

    [JsonPropertyName("touchMouseExplained")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? TouchMouseExplained { get; set; }

    [JsonPropertyName("keyboardAtTheTop")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? KeyboardAtTheTop { get; set; }

    [JsonPropertyName("keyboardOpacity")]
    [JsonConverter(typeof(LenientInt32Converter))]
    public int? KeyboardOpacity { get; set; }

    [JsonPropertyName("prefixesNoted")]
    [JsonConverter(typeof(LenientBooleanConverter))]
    public bool? PrefixesNoted { get; set; }

    // Left out until the first start has begun.
    [JsonPropertyName("firstStart")]
    [JsonConverter(typeof(LenientStringConverter))]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FirstStart { get; set; }
}
