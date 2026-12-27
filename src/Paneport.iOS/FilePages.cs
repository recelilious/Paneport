// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using CoreFoundation;
using Foundation;
using Paneport.Core.Files;
using Paneport.Core.Texts;
using QuickLook;
using UIKit;
using UniformTypeIdentifiers;

namespace Paneport.IOS;

// iOS's own pages of the file manager. A task completes only when its page has gone, so that the page below is
// shown again before its view model goes on. A page that iOS did not show completes too, or the file manager's
// pages would wait for ever.
internal sealed class DeviceFilePages : IFilePages
{
    private const long LookNanoseconds = 100_000_000;
    private const long LastWordNanoseconds = 500_000_000;

    // How often a page that was asked for is looked for before it counts as one that iOS did not show.
    private const int LooksForAPage = 50;

    private readonly Func<RootViewController?> _root;

    public DeviceFilePages(Func<RootViewController?> root) => _root = root;

    public Task<IPickedFiles?> PickAsync()
    {
        if (_root() is not { } root)
        {
            return Task.FromResult<IPickedFiles?>(null);
        }

        var picked = new TaskCompletionSource<IPickedFiles?>();
        var picker = new UIDocumentPickerViewController([UTTypes.Item, UTTypes.Folder], false)
        {
            AllowsMultipleSelection = true,
        };

        // The files are opened while the picker goes, and handed over when it has gone.
        var chosen = new List<NSUrl>();
        var answered = false;
        void answer(IReadOnlyList<NSUrl> urls)
        {
            if (!answered)
            {
                answered = true;
                chosen.AddRange(urls);
            }
        }

        picker.DidPickDocumentAtUrls += (_, args) => answer(args.Urls);
        picker.WasCancelled += (_, _) => answer([]);
        void finish()
        {
            answered = true;
            picked.TrySetResult(chosen.Count > 0 ? new ScopedFiles(chosen) : null);
        }

        // iOS may say what was chosen a moment after its picker has gone.
        Present(root, picker, _ =>
        {
            if (answered)
            {
                finish();
            }
            else
            {
                DispatchQueue.MainQueue.DispatchAfter(
                    new DispatchTime(DispatchTime.Now, LastWordNanoseconds), finish);
            }
        });
        return picked.Task;
    }

    public Task ShareAsync(IReadOnlyList<string> paths, Action read)
    {
        if (_root() is not { View: { } view } root)
        {
            read();
            return Task.CompletedTask;
        }

        var closed = new TaskCompletionSource();
        var gone = false;
        var done = false;
        void end()
        {
            if (gone && done)
            {
                gone = false;
                read();
            }
        }

        var sheet = new UIActivityViewController([.. paths.Select(path => (NSObject)NSUrl.FromFilename(path))], null)
        {
            // An activity can go on reading the files when the sheet has gone, and says when it is done. One that
            // the user gave up says so too, and leaves the sheet open for another.
            CompletionWithItemsHandler = (activity, completed, _, _) =>
            {
                done |= completed || activity is null;
                end();
            },

            // Saving to Photos needs a usage text, and iOS ends an app that saves without one.
            ExcludedActivityTypes = [UIActivityType.SaveToCameraRoll],
        };
        if (sheet.PopoverPresentationController is { } popover)
        {
            popover.SourceView = view;
        }

        Present(root, sheet, shown =>
        {
            gone = true;
            done |= !shown;
            closed.TrySetResult();
            end();
        });
        return closed.Task;
    }

    // QuickLook offers to hand a file on only in a bar of its own. As a child of a page without a navigation
    // controller it has none, which keeps the files that may not be shared inside the app.
    public Task PreviewAsync(string path)
    {
        if (_root() is not { } root)
        {
            return Task.CompletedTask;
        }

        var closed = new TaskCompletionSource();
        Present(root, new FilePreview(NSUrl.FromFilename(path)), _ => closed.TrySetResult());
        return closed.Task;
    }

    // Presents a page and says when it has gone, however it went, and whether iOS had shown it at all.
    private static void Present(RootViewController root, UIViewController page, Action<bool> gone)
    {
        DeviceFolderPicker.Above(root).PresentViewController(page, true, null);
        var looks = 0;
        var shown = false;
        void look()
        {
            if (page.PresentingViewController is not null)
            {
                shown = true;
            }
            else if (shown || ++looks >= LooksForAPage)
            {
                gone(shown);
                return;
            }

            DispatchQueue.MainQueue.DispatchAfter(new DispatchTime(DispatchTime.Now, LookNanoseconds), look);
        }

        look();
    }

    private sealed class ScopedFiles : IPickedFiles
    {
        private readonly List<NSUrl> _open = [];
        private readonly IReadOnlyList<NSUrl> _urls;

        public ScopedFiles(IReadOnlyList<NSUrl> urls)
        {
            _urls = urls;
            _open.AddRange(urls.Where(url => url.StartAccessingSecurityScopedResource()));
            Paths = [.. urls.Select(url => url.Path!)];
        }

        public IReadOnlyList<string> Paths { get; }

        // A coordinated read has a provider fetch what is only in the cloud, which it waits for. The security scope
        // is held by now.
        public Task FetchAsync(CancellationToken cancellationToken) => Task.Run(
            () =>
            {
                using var coordinator = new NSFileCoordinator();
                using var cancel = cancellationToken.Register(coordinator.Cancel);
                foreach (var url in _urls)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    coordinator.CoordinateRead(
                        url,
                        default(NSFileCoordinatorReadingOptions),
                        out _,
                        static read => _ = File.Exists(read.Path));
                }

                cancellationToken.ThrowIfCancellationRequested();
            },
            cancellationToken);

        public void Dispose()
        {
            foreach (var url in _open)
            {
                url.StopAccessingSecurityScopedResource();
            }

            _open.Clear();
        }
    }
}

// A file in QuickLook's view, under a button that closes it.
internal sealed class FilePreview : UIViewController
{
    private readonly QLPreviewController _preview = new();

    public FilePreview(NSUrl file) => _preview.DataSource = new OneFile(file);

    public override void ViewDidLoad()
    {
        base.ViewDidLoad();
        View!.BackgroundColor = UIColor.SystemBackground;

        // The handler reaches the page weakly: the button is in the page's own view.
        var page = new WeakReference<UIViewController>(this);
        var close = UIButton.GetButton(UIButtonConfiguration.PlainButtonConfiguration, UIAction.Create(
            FileTexts.Done,
            null,
            null,
            _ =>
            {
                if (page.TryGetTarget(out var shown))
                {
                    shown.DismissViewController(true, null);
                }
            }));
        close.TranslatesAutoresizingMaskIntoConstraints = false;
        AddChildViewController(_preview);
        var content = _preview.View!;
        content.TranslatesAutoresizingMaskIntoConstraints = false;
        View.AddSubview(content);
        View.AddSubview(close);
        NSLayoutConstraint.ActivateConstraints(
        [
            close.TopAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TopAnchor, 8),
            close.TrailingAnchor.ConstraintEqualTo(View.SafeAreaLayoutGuide.TrailingAnchor, -12),
            close.HeightAnchor.ConstraintGreaterThanOrEqualTo(44),
            content.TopAnchor.ConstraintEqualTo(close.BottomAnchor, 4),
            content.LeadingAnchor.ConstraintEqualTo(View.LeadingAnchor),
            content.TrailingAnchor.ConstraintEqualTo(View.TrailingAnchor),
            content.BottomAnchor.ConstraintEqualTo(View.BottomAnchor),
        ]);
        _preview.DidMoveToParentViewController(this);
    }

    private sealed class OneFile(NSUrl file) : QLPreviewControllerDataSource
    {
        private readonly Item _item = new(file);

        public override nint PreviewItemCount(QLPreviewController controller) => 1;

        public override IQLPreviewItem GetPreviewItem(QLPreviewController controller, nint index) => _item;
    }

    private sealed class Item(NSUrl file) : QLPreviewItem
    {
        public override NSUrl PreviewItemUrl => file;

        public override string PreviewItemTitle => file.LastPathComponent!;
    }
}
