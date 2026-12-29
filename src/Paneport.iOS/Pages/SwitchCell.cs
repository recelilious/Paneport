// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Runtime.CompilerServices;
using ObjCRuntime;
using Paneport.Core.ViewModels.Shelf;
using UIKit;

namespace Paneport.IOS.Pages;

// A row with iOS's switch.
internal sealed class SwitchCell : FollowingCell
{
    // What the switch's handler reaches, as in TitleHeadCell.
    private readonly StrongBox<SwitchRowViewModel?> _row = new();
    private UISwitch? _switch;

    // UIKit makes the cells of a registered class.
    public SwitchCell(NativeHandle handle)
        : base(handle)
    {
    }

    public void Show(SwitchRowViewModel row)
    {
        _row.Value = row;
        Follow(row);
    }

    protected override void Render()
    {
        if (_row.Value is not { } row)
        {
            return;
        }

        var hasDetail = row.Detail.Length > 0;
        var content = hasDetail
            ? UIListContentConfiguration.SubtitleCellConfiguration
            : UIListContentConfiguration.CellConfiguration;
        content.Text = row.Name;
        content.SecondaryText = hasDetail ? row.Detail : null;
        content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
        ContentConfiguration = content;
        _switch ??= Build();
        _switch.SetState(row.IsOn, Window is not null);
        _switch.AccessibilityLabel = row.Name;
        _switch.AccessibilityHint = hasDetail ? row.Detail : null;
    }

    private UISwitch Build()
    {
        var made = new UISwitch();
        var shown = _row;
        made.ValueChanged += (sender, _) => shown.Value?.Change(((UISwitch)sender!).On);
        made.SizeToFit();
        Accessories =
        [
            new UICellAccessoryCustomView(made, UICellAccessoryPlacement.Trailing) { MaintainsFixedSize = true },
        ];
        return made;
    }
}
