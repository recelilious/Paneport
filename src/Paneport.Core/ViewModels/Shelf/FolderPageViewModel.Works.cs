// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using Paneport.Core.Files;

namespace Paneport.Core.ViewModels.Shelf;

// The works that start on a folder's page: each is planned, asked about where something is replaced or deleted
// or belongs to Windows or to Steam, and then run by the desk.
public sealed partial class FolderPageViewModel
{
    // The answers of an alert.
    private const int Cancelled = 0;
    private const int Yes = 1;
    private const int Other = 2;

    private TaskCompletionSource<int>? _answer;
    private TaskCompletionSource<string?>? _name;

    private static string Both(bool windows, bool steam, string windowsText, string steamText) =>
        UiLanguage.Sentences(windows ? windowsText : string.Empty, steam ? steamText : string.Empty);

    private Task<int> AskAsync(
        string title, string text, string yes, bool destructive, string? other = null)
    {
        // A page that is not shown cannot ask, and what cannot be asked is not done.
        if (!_shown)
        {
            return Task.FromResult(Cancelled);
        }

        var answer = _answer = new TaskCompletionSource<int>();
        ICommand give(int what) => new RelayCommand(() =>
        {
            if (ReferenceEquals(_answer, answer))
            {
                _answer = null;
                Question = null;
                answer.TrySetResult(what);
            }
        });
        Question = new TitleQuestion(title, text, yes, give(Yes), FileTexts.Cancel, give(Cancelled), destructive)
        {
            OtherText = other,
            Other = other is null ? null : give(Other),
        };
        return _desk.WhileAskingAsync(answer.Task);
    }

    private Task<string?> AskNameAsync(string title, string text, int selected)
    {
        if (!_shown)
        {
            return Task.FromResult<string?>(null);
        }

        var answer = _name = new TaskCompletionSource<string?>();
        void give(string? typed)
        {
            if (ReferenceEquals(_name, answer))
            {
                _name = null;
                NameQuestion = null;
                answer.TrySetResult(typed);
            }
        }

        NameQuestion = new NameQuestion(
            title,
            text,
            selected,
            FileTexts.Ok,
            new RelayCommand<string>(give),
            FileTexts.Cancel,
            new RelayCommand(() => give(null)));
        return _desk.WhileAskingAsync(answer.Task);
    }

    private void DropQuestions()
    {
        var answer = _answer;
        var name = _name;
        _answer = null;
        _name = null;
        Question = null;
        NameQuestion = null;
        answer?.TrySetResult(Cancelled);
        name?.TrySetResult(null);
    }

    // Asks for a name until the plan takes it, the player gives up, or the refusal is not about the name. A name
    // that is the old one changes nothing.
    private async Task<FilePlan?> AskForPlanAsync(
        string title,
        string first,
        int selected,
        string? unchanged,
        Func<string, Task<FilePlan>> plan,
        CancellationToken token)
    {
        var typed = first;
        while (await AskNameAsync(title, typed, selected) is { } name)
        {
            if (name == unchanged)
            {
                return null;
            }

            var planned = await plan(name);
            token.ThrowIfCancellationRequested();
            if (planned.Refusal is not { } refusal)
            {
                return planned;
            }

            if (refusal.Problem is not (FileProblem.BadName or FileProblem.NameTaken
                or FileProblem.Reserved or FileProblem.SteamProgram))
            {
                _desk.Refuse(refusal.Text);
                return null;
            }

            await _desk.RefuseAsync(refusal.Text);
            typed = name;
            selected = name.Length;
        }

        return null;
    }

    private async Task NewFolderAsync(CancellationToken token)
    {
        string name;
        try
        {
            name = await _desk.Manager.NewFolderNameAsync(_folder, token);
        }
        catch (IOException exception)
        {
            // The file manager's own sentence, which names no path.
            _desk.Refuse(exception.Message);
            return;
        }

        var plan = await AskForPlanAsync(
            FileTexts.NewFolder,
            name,
            name.Length,
            null,
            typed => _desk.Manager.PlanNewFolderAsync(_folder, typed, token),
            token);
        if (plan is not null)
        {
            await _desk.RunAsync(plan, FileAnswer.None);
        }
    }

    private async Task RenameAsync(FileItem item, CancellationToken token)
    {
        // The part before the extension is selected, which a folder has none of.
        var stem = item.Kind == FileItemKind.Folder ? item.Name : Path.GetFileNameWithoutExtension(item.Name);
        var plan = await AskForPlanAsync(
            FileTexts.Rename,
            item.Name,
            stem.Length == 0 ? item.Name.Length : stem.Length,
            item.Name,
            typed => _desk.Manager.PlanRenameAsync(item.Location, typed, token),
            token);
        if (plan is null)
        {
            return;
        }

        if ((plan.BelongsToWindows || plan.BelongsToSteam)
            && await AskAsync(
                FileTexts.RenameOne(item.Name),
                Both(plan.BelongsToWindows, plan.BelongsToSteam, FileTexts.WindowsFilesChange, FileTexts.SteamFilesChange),
                FileTexts.Rename,
                destructive: false) != Yes)
        {
            return;
        }

        await _desk.RunAsync(plan, FileAnswer.None);
    }

    private async Task DeleteAsync(List<FileItem> items, CancellationToken token)
    {
        var plan = await _desk.Manager.PlanDeleteAsync([.. items.Select(item => item.Location)], token);
        if (Refused(plan, token))
        {
            return;
        }

        var text = UiLanguage.Sentences(
            Both(plan.BelongsToWindows, plan.BelongsToSteam, FileTexts.WindowsFiles, FileTexts.SteamFiles),
            FileTexts.Gone(plan.Files, LibraryText.Size(plan.Bytes)));
        var title = items.Count == 1 ? FileTexts.DeleteOne(items[0].Name) : FileTexts.DeleteMany(items.Count);
        if (await AskAsync(title, text, FileTexts.Delete, destructive: true) != Yes)
        {
            return;
        }

        if (await _desk.RunAsync(plan, FileAnswer.None) is not null)
        {
            SetSelecting(false);
        }
    }

    private async Task UnzipAsync(FileItem archive, CancellationToken token)
    {
        var language = await _desk.ProgramLanguageAsync();
        var plan = await _desk.Manager.PlanUnzipAsync(archive.Location, language, token);
        if (!Refused(plan, token))
        {
            await _desk.RunAsync(plan, FileAnswer.None);
        }
    }

    private async Task ShareAsync(List<FileItem> items, CancellationToken token)
    {
        var plan = await _desk.Manager.PlanShareAsync([.. items.Select(item => item.Location)], token);
        if (Refused(plan, token))
        {
            return;
        }

        // Without a word the player would take the copy for the whole folder, and could delete the game after it.
        if (plan.StaysOut > 0
            && await AskAsync(
                items.Count == 1 ? FileTexts.ShareOne(items[0].Name) : FileTexts.ShareMany(items.Count),
                FileTexts.StaysOut(plan.StaysOut),
                FileTexts.Share,
                destructive: false) != Yes)
        {
            return;
        }

        if (await _desk.RunAsync(plan, FileAnswer.None) is not { } result)
        {
            return;
        }

        // The sheet would come over whatever the player went to, so a page that is gone presents none.
        if (!_shown)
        {
            await _desk.Manager.ReleaseShareAsync(result);
            return;
        }

        // An app can go on reading the files when the sheet has gone, and nothing here waits for it. Copies that
        // are not given back go at the app's next start.
        await _desk.Pages.ShareAsync(result.Paths, () => _ = _desk.Manager.ReleaseShareAsync(result));
        SetSelecting(false);
    }

    private async Task ImportAsync(CancellationToken token)
    {
        using var picked = await _desk.WhileAskingAsync(_desk.Pages.PickAsync());
        if (picked is null || picked.Paths.Count == 0)
        {
            return;
        }

        // This can wait for a download, which the bar shows with its Cancel.
        await picked.FetchAsync(token);
        var plan = await _desk.Manager.PlanImportAsync(picked.Paths, _folder, token);
        await TransferAsync(plan, [], token);
    }

    private Task PutAsync() => _desk.WorkAsync(_desk.HeldMoves ? FileWork.Move : FileWork.Copy, async token =>
    {
        var held = _desk.Held;
        if (held.Count == 0)
        {
            return;
        }

        var moves = _desk.HeldMoves;
        IReadOnlyList<FileLocation> items = [.. held.Select(item => item.Location)];
        var plan = moves
            ? await _desk.Manager.PlanMoveAsync(items, _folder, token)
            : await _desk.Manager.PlanCopyAsync(items, _folder, token);
        if (await TransferAsync(plan, moves ? held : [], token) && moves)
        {
            _desk.Forget(held);
        }
    });

    // Copy, move and import. The moved entries are those that a move takes from where they are.
    private async Task<bool> TransferAsync(FilePlan plan, IReadOnlyList<FileItem> moved, CancellationToken token)
    {
        if (Refused(plan, token))
        {
            return false;
        }

        var answer = FileAnswer.None;
        if (plan.NamesThere.Count > 0)
        {
            if (await CollisionAsync(plan) is not { } chosen)
            {
                return false;
            }

            answer = chosen;
        }
        else if (plan.Work == FileWork.Move && (plan.BelongsToWindows || plan.BelongsToSteam))
        {
            var title = moved.Count == 1 ? FileTexts.MoveOne(moved[0].Name) : FileTexts.MoveMany(moved.Count);
            var text = Both(
                plan.BelongsToWindows, plan.BelongsToSteam, FileTexts.WindowsFilesChange, FileTexts.SteamFilesChange);
            if (await AskAsync(title, text, FileTexts.Move, destructive: false) != Yes)
            {
                return false;
            }
        }

        return await _desk.RunAsync(plan, answer) is not null;
    }

    // Keep both or replace, without the one that the plan refuses, whose sentence stands below.
    private async Task<FileAnswer?> CollisionAsync(FilePlan plan)
    {
        var replaces = plan.ReplaceRefusal is null;
        var keeps = plan.KeepBothRefusal is null;
        var names = plan.NamesThere;
        // A move says that the files change wherever they belong to Windows or Steam; a copy or an import only
        // where it replaces such files, which are gone then.
        var warning = plan.Work == FileWork.Move
            ? Both(plan.BelongsToWindows, plan.BelongsToSteam, FileTexts.WindowsFilesChange, FileTexts.SteamFilesChange)
            : replaces
                ? Both(plan.BelongsToWindows, plan.BelongsToSteam, FileTexts.WindowsFiles, FileTexts.SteamFiles)
                : string.Empty;
        var text = UiLanguage.Sentences(
            warning,
            replaces && plan.JoinsFolders ? FileTexts.ReplaceJoins(plan.FilesReplaced)
                : replaces ? FileTexts.ReplacedIsGone(plan.FilesReplaced)
                : string.Empty,
            plan.ReplaceRefusal?.Text ?? string.Empty,
            plan.KeepBothRefusal?.Text ?? string.Empty);
        var title = names.Count == 1 ? FileTexts.NameThere(names[0]) : FileTexts.NamesThere(names.Count);
        var answer = await AskAsync(
            title,
            text,
            replaces ? FileTexts.Replace : FileTexts.KeepBoth,
            destructive: replaces,
            other: replaces && keeps ? FileTexts.KeepBoth : null);
        return answer switch
        {
            Yes => replaces ? FileAnswer.Replace : FileAnswer.KeepBoth,
            Other => FileAnswer.KeepBoth,
            _ => null,
        };
    }

    // A plan that was cancelled while it was made says nothing, whatever it holds.
    private bool Refused(FilePlan plan, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (plan.Refusal is not { } refusal)
        {
            return false;
        }

        _desk.Refuse(refusal.Text);
        return true;
    }
}
