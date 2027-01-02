// SPDX-FileCopyrightText: 2027 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

using System.Text.Json;
using System.Text.Json.Serialization;
using Paneport.Core.Texts;

namespace Paneport.Core.Receiving;

/// <summary>The files of the page that the app gives to a computer's browser.</summary>
internal static class ReceivePage
{
    private const string ResourcePrefix = "Paneport.Receiving.";

    /// <summary>
    /// Gets a file of the page, or null. "/texts" is made anew in the app's language each time.
    /// </summary>
    /// <param name="path">"/", "/page.css", "/page.js" or "/texts".</param>
    /// <returns>The file, or null for any other path.</returns>
    internal static PageFile? Find(string path) => path switch
    {
        "/" => Embedded("page.html", "text/html; charset=utf-8"),
        "/page.css" => Embedded("page.css", "text/css; charset=utf-8"),
        "/page.js" => Embedded("page.js", "text/javascript; charset=utf-8"),
        "/texts" => Texts(),
        _ => null,
    };

    private static PageFile Embedded(string name, string contentType)
    {
        using var stream = typeof(ReceivePage).Assembly.GetManifestResourceStream(ResourcePrefix + name)!;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return new PageFile(bytes, contentType);
    }

    // Every key of the page beside its text, written out so that trimming has nothing to find by
    // name.
    private static PageFile Texts()
    {
        var texts = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["title"] = ReceivePageTexts.Title,
            ["enterCode"] = ReceivePageTexts.EnterCode,
            ["connect"] = ReceivePageTexts.Connect,
            ["wrongCode"] = ReceivePageTexts.WrongCode,
            ["busy"] = ReceivePageTexts.Busy,
            ["dropHere"] = ReceivePageTexts.DropHere,
            ["chooseFolder"] = ReceivePageTexts.ChooseFolder,
            ["chooseZip"] = ReceivePageTexts.ChooseZip,
            ["browserAsks"] = ReceivePageTexts.BrowserAsks,
            ["zipNeedsRoom"] = ReceivePageTexts.ZipNeedsRoom,
            ["emptyFolders"] = ReceivePageTexts.EmptyFolders,
            ["onlyOne"] = ReceivePageTexts.OnlyOne,
            ["otherArchive"] = ReceivePageTexts.OtherArchive,
            ["readingFolder"] = ReceivePageTexts.ReadingFolder,
            ["unreadable"] = ReceivePageTexts.Unreadable,
            ["unfinished"] = ReceivePageTexts.Unfinished,
            ["unfinishedZip"] = ReceivePageTexts.UnfinishedZip,
            ["sending"] = ReceivePageTexts.Sending,
            ["chooseOther"] = ReceivePageTexts.ChooseOther,
            ["answerOnPhone"] = ReceivePageTexts.AnswerOnPhone,
            ["kept"] = ReceivePageTexts.Kept,
            ["cutOff"] = ReceivePageTexts.CutOff,
            ["fileChanged"] = ReceivePageTexts.FileChanged,
            ["badName"] = ReceivePageTexts.BadName,
            ["sameNames"] = ReceivePageTexts.SameNames,
            ["pathTooLong"] = ReceivePageTexts.PathTooLong,
            ["noProgram"] = ReceivePageTexts.NoProgram,
            ["tooManyFiles"] = ReceivePageTexts.TooManyFiles,
            ["badList"] = ReceivePageTexts.BadList,
            ["otherFolder"] = ReceivePageTexts.OtherFolder,
            ["noRoom"] = ReceivePageTexts.NoRoom,
            ["programRuns"] = ReceivePageTexts.ProgramRuns,
            ["failed"] = ReceivePageTexts.Failed,
            ["done"] = ReceivePageTexts.Done,
        };
        var words = new ReceivePageWords(UiLanguage.IsChinese ? "zh-CN" : "en", texts);
        return new PageFile(
            JsonSerializer.SerializeToUtf8Bytes(words, ReceivePageJsonContext.Default.ReceivePageWords),
            "application/json; charset=utf-8");
    }
}

// What "/texts" gives: the language of the texts and each text under the key that the page knows it
// by.
internal sealed record ReceivePageWords(string Lang, Dictionary<string, string> Texts);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReceivePageWords))]
internal sealed partial class ReceivePageJsonContext : JsonSerializerContext;
