// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using Foundation;
using Paneport.Core.Texts;
using Paneport.Core.ViewModels;
using UIKit;

namespace Paneport.IOS.Pages;

// What the sheet's list holds, and how UIKit gets its sections, cells and headers. UIKit keeps the functions
// that it is given here, so they reach this object and never the controller, which they would keep alive.
// It is an NSObject so that it may own UIKit objects.
internal sealed class AddProgramContents : NSObject
{
    // Items with a prefix carry the folder's path, the zip's name or the program's path after it.
    public const string PickItem = "pick";
    public const string ReceiveItem = "receive";
    public const string AnotherItem = "another";
    public const string CancelItem = "cancel";
    public const string FolderPrefix = "folder:";
    public const string ZipPrefix = "zip:";
    public const string ProgramPrefix = "program:";

    private const string MessageItem = "message";
    private const string ProgressItem = "progress";
    private const string NoneItem = "none";
    private const string NameItem = "name";
    private const string SizeItem = "size";
    private const string FreeItem = "free";

    private const string MessageSection = "message";
    private const string CopySection = "copy";
    private const string PickSection = "pick";
    private const string FolderSection = "folders";
    private const string NameSection = "name";
    private const string ProgramSection = "programs";
    private const string DetailSection = "details";
    private const string AnotherSection = "another";

    private const string PlainCell = "plain";
    private const string NameCell = "name";
    private const string ProgressCell = "progress";
    private const string Header = "header";
    private const string Footer = "footer";

    private readonly ImportViewModel _model;
    private readonly UIActivityIndicatorView _waiting = new(UIActivityIndicatorViewStyle.Medium);
    private readonly UICellAccessoryCustomView _waitingAccessory;

    public AddProgramContents(ImportViewModel model)
    {
        _model = model;
        _waiting.SizeToFit();
        _waitingAccessory = new UICellAccessoryCustomView(_waiting, UICellAccessoryPlacement.Trailing)
        {
            MaintainsFixedSize = true,
        };
    }

    // The sections of the snapshot, in their order.
    public IReadOnlyList<string> Sections { get; set; } = [];

    public static void Register(UICollectionView list)
    {
        list.RegisterClassForCell(typeof(UICollectionViewListCell), PlainCell);
        list.RegisterClassForCell(typeof(ProgramNameCell), NameCell);
        list.RegisterClassForCell(typeof(CopyProgressCell), ProgressCell);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Header, Header);
        list.RegisterClassForSupplementaryView(
            typeof(UICollectionViewListCell), UICollectionElementKindSectionKey.Footer, Footer);
    }

    public List<(string Name, List<string> Items)> Wanted()
    {
        if (_model.IsImporting)
        {
            return [(CopySection, [MessageItem, ProgressItem, CancelItem])];
        }

        List<(string, List<string>)> sections = [];
        if (_model.Message.Length > 0)
        {
            sections.Add((MessageSection, [MessageItem]));
        }

        if (!_model.HasCandidate)
        {
            List<string> ways = [];
            if (_model.CanPick)
            {
                ways.Add(PickItem);
            }

            if (_model.CanReceive)
            {
                ways.Add(ReceiveItem);
            }

            if (ways.Count > 0)
            {
                sections.Add((PickSection, ways));
            }

            List<string> waiting =
            [
                .. _model.Folders.Select(folder => FolderPrefix + folder.Path),
                .. _model.Zips.Select(zip => ZipPrefix + zip.Name),
            ];
            sections.Add((FolderSection, waiting.Count > 0 ? waiting : [NoneItem]));
            return sections;
        }

        sections.Add((NameSection, [NameItem]));
        if (_model.Programs.Count > 1)
        {
            sections.Add((ProgramSection, [.. _model.Programs.Select(program => ProgramPrefix + program)]));
        }

        sections.Add((DetailSection, _model.FreeSpaceText.Length > 0 ? [SizeItem, FreeItem] : [SizeItem]));
        if (_model.CanPick)
        {
            sections.Add((AnotherSection, [AnotherItem]));
        }

        return sections;
    }

    public UICollectionViewCell CreateCell(UICollectionView collection, NSIndexPath indexPath, NSObject identifier)
    {
        var item = identifier.ToString() ?? string.Empty;
        var reuse = item switch
        {
            NameItem => NameCell,
            ProgressItem => ProgressCell,
            _ => PlainCell,
        };
        var cell = (UICollectionViewCell)collection.DequeueReusableCell(reuse, indexPath);
        if (cell is ProgramNameCell name)
        {
            name.Show(_model);
        }
        else if (cell is CopyProgressCell progress)
        {
            progress.Show(_model.Progress);
        }
        else if (cell is UICollectionViewListCell plain)
        {
            Draw(plain, item);
        }

        return cell;
    }

    public UICollectionReusableView CreateSupplement(UICollectionView collection, string kind, NSIndexPath indexPath)
    {
        using var key = new NSString(kind);
        var isHeader = kind == UICollectionElementKindSectionKey.Header.ToString();
        var view = (UICollectionViewListCell)collection.DequeueReusableSupplementaryView(
            key, isHeader ? Header : Footer, indexPath);
        var index = (int)indexPath.Section;
        var content = isHeader
            ? UIListContentConfiguration.HeaderConfiguration
            : UIListContentConfiguration.FooterConfiguration;
        if (index < Sections.Count)
        {
            content.Text = isHeader ? HeaderText(Sections[index]) : FooterText(Sections[index]);
        }

        view.ContentConfiguration = content;
        return view;
    }

    public NSCollectionLayoutSection CreateSection(nint index, INSCollectionLayoutEnvironment environment)
    {
        var section = index < Sections.Count ? Sections[(int)index] : string.Empty;
        var list = new UICollectionLayoutListConfiguration(UICollectionLayoutListAppearance.InsetGrouped)
        {
            HeaderMode = section is FolderSection or ProgramSection
                ? UICollectionLayoutListHeaderMode.Supplementary
                : UICollectionLayoutListHeaderMode.None,
            FooterMode = section is FolderSection or ProgramSection or DetailSection
                ? UICollectionLayoutListFooterMode.Supplementary
                : UICollectionLayoutListFooterMode.None,
            BackgroundColor = UIColor.SystemGroupedBackground,
        };
        return NSCollectionLayoutSection.GetSection(list, environment);
    }

    private static string? HeaderText(string section) => section switch
    {
        FolderSection => AddTexts.Waiting,
        ProgramSection => TitlePageTexts.WhichStarts,
        _ => null,
    };

    private string? FooterText(string section) => section switch
    {
        FolderSection => AddTexts.IntroductionWithZips,
        ProgramSection => TitlePageTexts.CanChangeLater,
        DetailSection => _model.WayText,
        _ => null,
    };

    private void Draw(UICollectionViewListCell cell, string item)
    {
        UICellAccessory[] accessories = [];
        var tappable = false;
        var content = UIListContentConfiguration.CellConfiguration;
        if (item.StartsWith(FolderPrefix, StringComparison.Ordinal))
        {
            content.Text = Path.GetFileName(item[FolderPrefix.Length..]);
            content.Image = UIImage.GetSystemImage("folder");
            tappable = true;
        }
        else if (item.StartsWith(ZipPrefix, StringComparison.Ordinal))
        {
            content.Text = item[ZipPrefix.Length..];
            content.TextProperties.LineBreakMode = UILineBreakMode.CharacterWrap;
            content.Image = UIImage.GetSystemImage("doc.zipper");
            accessories = [new UICellAccessoryDisclosureIndicator()];
            tappable = true;
        }
        else if (item == ReceiveItem)
        {
            content = UIListContentConfiguration.SubtitleCellConfiguration;
            content.Text = ReceiveTexts.Header;
            content.Image = UIImage.GetSystemImage("desktopcomputer");
            content.SecondaryText = _model.UnfinishedText.Length > 0 ? _model.UnfinishedText : null;
            content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
            accessories = [new UICellAccessoryDisclosureIndicator()];
            tappable = true;
        }
        else if (item.StartsWith(ProgramPrefix, StringComparison.Ordinal))
        {
            var program = item[ProgramPrefix.Length..];
            content = UIListContentConfiguration.SubtitleCellConfiguration;
            var cut = Math.Max(program.LastIndexOf('/'), program.LastIndexOf('\\'));
            var file = program[(cut + 1)..];
            content.Text = file;
            content.TextProperties.LineBreakMode = Styles.WrapOf(file);
            List<string> below = cut > 0 ? [program[..cut]] : [];
            if (program == _model.LikelyProgram)
            {
                below.Add(TitlePageTexts.ProbablyThisOne);
            }

            content.SecondaryText = below.Count > 0 ? string.Join('\n', below) : null;
            content.SecondaryTextProperties.Color = UIColor.SecondaryLabel;
            if (program == _model.SelectedProgram)
            {
                accessories = [new UICellAccessoryCheckmark()];
            }

            tappable = true;
        }
        else if (item is SizeItem or FreeItem)
        {
            content = UIListContentConfiguration.ValueCellConfiguration;
            content.Text = item == SizeItem ? TitleTexts.Size : TitlePageTexts.FreeSpace;
            content.SecondaryText = item == SizeItem ? _model.SizeText : _model.FreeSpaceText;
        }
        else if (item == MessageItem)
        {
            content.Text = _model.Message;
            if (_model.IsBusy && !_model.IsImporting)
            {
                _waiting.StartAnimating();
                accessories = [_waitingAccessory];
            }
        }
        else
        {
            content.Text = item switch
            {
                PickItem => AddTexts.ChooseFolder,
                AnotherItem => TitlePageTexts.ChooseAnotherFolder,
                CancelItem => TitlePageTexts.CancelCopy,
                _ => AddTexts.NothingWaiting,
            };
            content.Image = item == PickItem ? UIImage.GetSystemImage("folder") : null;
            tappable = item != NoneItem;
        }

        content.TextProperties.Color = item == NoneItem ? UIColor.SecondaryLabel : UIColor.Label;
        cell.ContentConfiguration = content;
        cell.Accessories = accessories;
        var traits = tappable ? UIAccessibilityTrait.Button : UIAccessibilityTrait.None;
        cell.AccessibilityTraits = item.StartsWith(ProgramPrefix, StringComparison.Ordinal)
            && item[ProgramPrefix.Length..] == _model.SelectedProgram
                ? traits | UIAccessibilityTrait.Selected
                : traits;
    }
}
