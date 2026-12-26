// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CommunityToolkit.Mvvm.ComponentModel;

namespace Paneport.Core.ViewModels.Shelf;

/// <summary>Where the value of a setting comes from.</summary>
public enum SettingMark
{
    /// <summary>It follows the default, and the row has no mark.</summary>
    None,

    /// <summary>The player set it for this title.</summary>
    Own,

    /// <summary>The title's reviewed entry sets it.</summary>
    Recommended,
}

/// <summary>A row of a title's page whose value is chosen from a menu.</summary>
public sealed partial class SettingRowViewModel : ObservableObject
{
    internal SettingRowViewModel(string name) => Name = name;

    /// <summary>Gets what the row sets.</summary>
    public string Name { get; }

    /// <summary>Gets the value in force, or an empty text while it is not known.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SpokenValue))]
    public partial string Value { get; internal set; } = string.Empty;

    /// <summary>Gets where the value comes from.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MarkText))]
    [NotifyPropertyChangedFor(nameof(SpokenValue))]
    public partial SettingMark Mark { get; internal set; }

    /// <summary>Gets the words of the mark, or an empty text.</summary>
    public string MarkText => Mark switch
    {
        SettingMark.Own => TitlePageTexts.Own,
        SettingMark.Recommended => TitlePageTexts.Recommended,
        _ => string.Empty,
    };

    /// <summary>Gets what a screen reader says for the value and its mark.</summary>
    public string SpokenValue => Mark == SettingMark.None ? Value : $"{Value}, {MarkText}";

    /// <summary>Gets whether the menu can be opened.</summary>
    [ObservableProperty]
    public partial bool CanChange { get; internal set; }

    /// <summary>Gets the sections of the menu. The list is a new one only when an entry changed.</summary>
    [ObservableProperty]
    public partial IReadOnlyList<IReadOnlyList<ShelfMenuItem>> Menu { get; internal set; } = [];
}
