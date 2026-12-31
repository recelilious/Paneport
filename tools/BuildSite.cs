#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Builds the project's web site from docs/site/ into build/site/. A post is one file for each language in
// docs/site/posts/, and a page one for each in docs/site/pages/; docs/site/README.md says how to write them.
//
//   dotnet run tools/BuildSite.cs [-- --out <folder>]
//   dotnet run tools/BuildSite.cs -- --self-test       build small sites of its own, most of them with one fault
//
// It empties the folder before it writes, so it takes only an empty folder or one that it wrote itself. It writes
// nothing when a post or page lacks one of its languages, when the two languages of a post differ in a value that
// must be the same, when a page would load or run something that is not part of the site, or when a link or picture
// inside the site leads nowhere.
// Exit codes: 0 built, 1 the site has a fault, 2 usage or a folder that it does not take.

#:property PublishAot=false

using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

if (args is ["--self-test"])
{
    return SelfTest.Run();
}

var source = Path.Combine("docs", "site");
var target = args switch
{
    [] => Path.Combine("build", "site"),
    ["--out", var folder] => folder,
    _ => null,
};
if (target is null || !Directory.Exists(source))
{
    Console.Error.WriteLine("usage, from the repository root: dotnet run tools/BuildSite.cs [-- --out <folder> | --self-test]");
    return 2;
}

var site = new Site(source);
if (site.Faults.Count > 0)
{
    // Under GitHub Actions each fault also stands beside the change, as with the other tools.
    var annotate = Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true";
    foreach (var fault in site.Faults.Distinct())
    {
        Console.Error.WriteLine($"error: {fault}");
        if (annotate)
        {
            Console.WriteLine($"::error title=Web site::{fault.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A")}");
        }
    }

    return 1;
}

if (site.WriteTo(target) is { } refusal)
{
    Console.Error.WriteLine($"error: {refusal}");
    return 2;
}

Console.WriteLine($"Built {site.Pages.Count} pages with {site.PostCount} posts in {target}.");
return 0;

internal sealed record Language(string Code, string Suffix, string Build, string Download, string About, string Install,
    string Source, string Expired, string Older, string Newer, string All, string DayFormat);

internal sealed record Entry(string Name, Dictionary<string, string> Values, string Body)
{
    public bool Has(string name) => Values.ContainsKey(name);

    public string Value(string name) => Values.GetValueOrDefault(name, "");
}

// The whole site, read from a folder and kept in memory until it is written.
internal sealed class Site
{
    private const string Repository = "https://github.com/recelilious/Paneport";
    private const int PostsOnAPage = 10;

    // GitHub shows this page for a wrong address, however deep it is, so its links begin with the place of the site. All
    // other pages lie beside each other and name only the file.
    private const string NotFound = "404.html";
    private const string Root = "/Paneport/";

    // GitHub Pages leaves the files as they are when this file is there. Its text says who wrote the folder.
    private const string Mark = ".nojekyll";
    private const string MarkText = "Written by tools/BuildSite.cs, which empties this folder before it writes.\n";

    // The values of a post that has a test build: all of them or none.
    private static readonly string[] s_buildValues = ["version", "run", "artifact", "size", "until"];
    private static readonly string[] s_day = ["yyyy-MM-dd"];
    private static readonly string[] s_dayOrTime = ["yyyy-MM-dd", "yyyy-MM-dd HH:mm"];
    private static readonly string[] s_numberValues = ["run", "artifact", "size"];

    private static readonly Language[] s_languages =
    [
        new("en", "", "test build", "Download", "{0} MB. You need to be signed in to GitHub, which deletes it after {1}.", "How to install",
            "Source code", "No longer there", "Older posts", "Newer posts", "All posts", "MMMM d, yyyy"),
        new("zh-CN", "_zh_CN", "测试包", "下载", "{0} MB，登录 GitHub 才能下载，{1}以后会被删掉。", "怎么安装",
            "源代码", "已经下不到了", "更早的帖子", "新一点的帖子", "全部帖子", "yyyy 年 M 月 d 日"),
    ];

    private readonly string _source;

    public Site(string source)
    {
        _source = source;
        var posts = s_languages.ToDictionary(language => language, language => ReadAll("posts", language)
            .OrderByDescending(TimeOf).ToList());
        ComparePosts(posts[s_languages[0]], posts[s_languages[1]]);
        PostCount = posts[s_languages[0]].Count;
        foreach (var language in s_languages)
        {
            AddPages(language, posts[language]);
        }

        Pages[NotFound] = ReadText(NotFound);
        CheckPages();
        CheckAssets();
    }

    public List<string> Faults { get; } = [];

    // Two names that differ only in their case are one file on some systems.
    public Dictionary<string, string> Pages { get; } = new(StringComparer.OrdinalIgnoreCase);

    public int PostCount { get; }

    // Why the site is not written into this folder, or null. What is in the folder goes, so a folder with anything that
    // this tool did not write is refused, and so is every folder in which the repository or the sources lie.
    public string? RefusalOf(string target)
    {
        if (Holds(target, ".") || Holds(target, _source) || Holds(_source, target))
        {
            return $"{target} holds the repository or the sources of the site, and the folder is emptied first.";
        }

        var mark = Path.Combine(target, Mark);
        return Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any() && !(File.Exists(mark) && File.ReadAllText(mark) == MarkText)
            ? $"{target} holds files that this tool did not write, and the folder is emptied first. Name a new folder."
            : null;
    }

    // Null when the site is written, and otherwise why it is not.
    public string? WriteTo(string target)
    {
        if (RefusalOf(target) is { } refusal)
        {
            return refusal;
        }

        // The folder itself stays, for a terminal or a preview that stands in it, and so does the mark, for a run that is cut off.
        var folder = Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, Mark), MarkText);
        foreach (var old in folder.GetFileSystemInfos().Where(old => old.Name != Mark))
        {
            if (old is DirectoryInfo oldFolder)
            {
                oldFolder.Delete(recursive: true);
            }
            else
            {
                old.Delete();
            }
        }

        Directory.CreateDirectory(Path.Combine(target, "images"));
        foreach (var (name, text) in Pages)
        {
            File.WriteAllText(Path.Combine(target, name), text);
        }

        foreach (var file in ListAssets())
        {
            File.Copy(Path.Combine(_source, file), Path.Combine(target, file));
        }

        return null;
    }

    private static bool Holds(string folder, string path)
    {
        var way = Path.GetRelativePath(folder, path).Replace('\\', '/');
        return !Path.IsPathRooted(way) && way != ".." && !way.StartsWith("../", StringComparison.Ordinal);
    }

    private void AddPages(Language language, List<Entry> posts)
    {
        var latest = posts.FirstOrDefault(post => post.Has("run"));
        var homeFile = $"home{language.Suffix}.html";
        var home = nameLatest(homeFile, ReadText(homeFile));
        var pages = Math.Max(1, (posts.Count + PostsOnAPage - 1) / PostsOnAPage);
        for (var page = 0; page < pages; page++)
        {
            var name = page == 0 ? "index" : $"older-{page}";
            var body = new List<string> { page == 0 ? home : "", "<section class=\"wrap stream\" id=\"posts\">\n" };
            foreach (var post in posts.Skip(page * PostsOnAPage).Take(PostsOnAPage))
            {
                body.Add(RenderPost(post, language, "h2", linked: true, main: post == latest));
            }

            body.Add("<nav class=\"turn\">");
            if (page > 0)
            {
                body.Add(RenderButton(page == 1 ? "index" : $"older-{page - 1}", language.Newer, language));
            }

            if (page + 1 < pages)
            {
                body.Add(RenderButton($"older-{page + 1}", language.Older, language));
            }

            AddPage(name, language, null, "progress", string.Concat(body) + "</nav>\n</section>\n");
        }

        foreach (var post in posts)
        {
            AddPage(post.Name, language, post.Value("title"), "progress", "<section class=\"wrap stream\">\n"
                + RenderPost(post, language, "h1", linked: false, main: true)
                + $"<nav class=\"turn\">{RenderButton("index", language.All, language)}</nav>\n</section>\n");
        }

        foreach (var page in ReadAll("pages", language))
        {
            var title = page.Value("title");
            var path = $"pages/{page.Name}{language.Suffix}.html";
            AddPage(page.Name, language, title, page.Name,
                $"<div class=\"wrap page\">\n{OpenTitle("h1", title)}{Escape(title)}</h1>\n{RenderParts(path, nameLatest(path, page.Body))}</div>\n");
        }

        // The home page and the other pages may name the newest test build and link to it. They hold text, links and
        // pictures, and no code of their own: what runs in a visitor's browser is in site.js alone.
        string nameLatest(string path, string text)
        {
            Faults.AddRange(Regex.Matches(text, "<(?:script|style|link|meta|base|iframe|object|embed|form)\\b|\\son[a-z]+=|javascript:", RegexOptions.IgnoreCase)
                .Select(match => $"{path} holds \"{match.Value.Trim()}\". A page holds text, links and pictures only."));
            if (latest is null)
            {
                return text.Replace("{{version}}", "");
            }

            if (text.Contains("{{download}}", StringComparison.Ordinal) && !text.Contains("{{until}}", StringComparison.Ordinal))
            {
                Faults.Add($"{path} links the newest test build with {{{{download}}}}, but no element around it has {{{{until}}}}.");
            }

            return text.Replace("{{version}}", $"{language.Build} {Escape(latest.Value("version"))}")
                .Replace("{{download}}", PackageOf(latest))
                .Replace("{{source}}", RunOf(latest))
                .Replace("{{about}}", AboutOf(latest, language))
                .Replace("{{until}}", UntilOf(latest, language));
        }
    }

    private void AddPage(string name, Language language, string? title, string section, string body)
    {
        var layout = ReadText($"layout{language.Suffix}.html");
        var page = layout.Replace("{{title}}", title is null ? "" : $"{Escape(title)} · ").Replace("{{page}}", name).Replace("{{body}}", body);
        // The entry of the menu to which the page belongs is marked.
        var file = $"{name}{language.Suffix}.html";
        if (!Pages.TryAdd(file, Regex.Replace(page, " data-section=\"([a-z]+)\"", match => match.Groups[1].Value == section ? " aria-current=\"page\"" : "")))
        {
            Faults.Add($"Two pages would be {file}. A post needs a name that no page and no part of the home page has.");
        }
    }

    private IEnumerable<string> ListAssets() => Directory.GetFiles(_source, "*.css")
        .Concat(Directory.GetFiles(_source, "*.js"))
        .Concat(Directory.GetFiles(Path.Combine(_source, "images")))
        .Select(file => Path.GetRelativePath(_source, file).Replace('\\', '/'));

    private string ReadText(string name)
    {
        var file = Path.Combine(_source, name);
        if (File.Exists(file))
        {
            return File.ReadAllText(file).ReplaceLineEndings("\n");
        }

        Faults.Add($"{name} is not there.");
        return "";
    }

    private List<Entry> ReadAll(string folder, Language language)
    {
        var found = new List<Entry>();
        var names = Directory.GetFiles(Path.Combine(_source, folder)).Select(file => Path.GetFileName(file)!).ToList();
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            var stem = Path.GetFileNameWithoutExtension(name);
            var chinese = stem.EndsWith("_zh_CN", StringComparison.Ordinal);
            if (chinese != (language.Suffix.Length > 0))
            {
                continue;
            }

            var plain = chinese ? stem[..^6] : stem;
            if (!names.Contains(plain + (chinese ? "" : "_zh_CN") + Path.GetExtension(name)))
            {
                Faults.Add($"{folder}/{name} has no file in the other language.");
            }

            found.Add(ReadEntry($"{folder}/{name}", plain, folder == "posts"));
        }

        return found;
    }

    private Entry ReadEntry(string path, string name, bool isPost)
    {
        var text = ReadText(path);
        var end = text.StartsWith("---\n", StringComparison.Ordinal) ? text.IndexOf("\n---\n", StringComparison.Ordinal) : -1;
        var values = new Dictionary<string, string>();
        if (end < 0)
        {
            Faults.Add($"{path} does not begin with a block of values between two lines of ---.");
            return new(name, values, "");
        }

        foreach (var line in text[4..end].Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var colon = line.IndexOf(':', StringComparison.Ordinal);
            if (colon < 1)
            {
                Faults.Add($"{path}: \"{line}\" is not a name and a value.");
                continue;
            }

            values[line[..colon].Trim()] = line[(colon + 1)..].Trim();
        }

        string[] needed = !isPost ? ["title"] : s_buildValues.Any(values.ContainsKey) ? ["title", "date", .. s_buildValues] : ["title", "date"];
        Faults.AddRange(needed.Where(value => string.IsNullOrEmpty(values.GetValueOrDefault(value))).Select(value => $"{path} has no \"{value}\"."));
        Faults.AddRange(s_numberValues.Where(value => values.TryGetValue(value, out var number) && !Regex.IsMatch(number, "^[0-9]+$"))
            .Select(value => $"{path}: \"{value}\" is not a number."));
        checkDate("date", s_dayOrTime, "2026-12-31 or 2026-12-31 09:30");
        checkDate("until", s_day, "2026-12-31");

        var body = text[(end + 5)..];
        return new(name, values, isPost ? RenderMarkdown(path, body) : body);

        void checkDate(string value, string[] forms, string example)
        {
            if (values.TryGetValue(value, out var date) && !DateTime.TryParseExact(date, forms, CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                Faults.Add($"{path}: \"{value}\" is not a date such as {example}.");
                values[value] = "2000-01-01";
            }
        }
    }

    private static DateTime TimeOf(Entry post) =>
        DateTime.TryParseExact(post.Value("date"), s_dayOrTime, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : default;

    private void ComparePosts(List<Entry> english, List<Entry> chinese)
    {
        foreach (var (one, two) in english.Join(chinese, post => post.Name, post => post.Name, (one, two) => (one, two)))
        {
            Faults.AddRange(s_buildValues.Prepend("date").Where(value => one.Value(value) != two.Value(value))
                .Select(value => $"posts/{one.Name}: \"{value}\" is not the same in both languages."));
        }

        Faults.AddRange(english.GroupBy(TimeOf).Where(group => group.Count() > 1)
            .Select(group => $"{string.Join(" and ", group.Select(post => $"posts/{post.Name}"))} have the same date. A time behind it says which is newer."));
    }

    private void CheckPages()
    {
        var known = Pages.Keys.Concat(ListAssets()).ToHashSet();
        foreach (var (name, text) in Pages)
        {
            Faults.AddRange(Regex.Matches(text, "\\{\\{[^{}]*\\}*").Select(match => $"{name} holds {match.Value}, for which the build has no value."));
            // A link may lead anywhere. Everything else that names an address loads it, and that comes from the site itself.
            Faults.AddRange(Regex.Matches(text, "<(?!a\\s)[a-z]+\\s[^>]*?(?:href|src|srcset|data|poster|action)=\"((?:[a-z]+:|//)[^\"]*)\"", RegexOptions.IgnoreCase)
                .Select(match => $"{name} loads {match.Groups[1].Value}, which is not part of the site."));
            foreach (Match match in Regex.Matches(text, "(?:href|src|srcset)=\"([^\"#:]*)(?:#([^\"]*))?\""))
            {
                var to = match.Groups[1].Length > 0 ? match.Groups[1].Value : name;
                var place = match.Groups[2].Value;
                if (name == NotFound)
                {
                    if (!to.StartsWith(Root, StringComparison.Ordinal))
                    {
                        Faults.Add($"{name} leads to {to}. Its links have to begin with {Root}.");
                        continue;
                    }

                    to = to[Root.Length..];
                }

                if (!known.Contains(to))
                {
                    Faults.Add($"{name} leads to {to}, which is not part of the site.");
                }
                else if (place.Length > 0 && Pages.TryGetValue(to, out var page) && !page.Contains($" id=\"{place}\"", StringComparison.Ordinal))
                {
                    Faults.Add($"{name} leads to the place \"{place}\" of {to}, which is not there.");
                }
            }
        }
    }

    private void CheckAssets()
    {
        foreach (var file in ListAssets())
        {
            if (file.StartsWith("images/", StringComparison.Ordinal))
            {
                if (!file.EndsWith(".png", StringComparison.Ordinal))
                {
                    Faults.Add($"{file} is not a PNG file, the one kind of picture that the site has.");
                }
            }
            else if (Regex.Match(ReadText(file), "https?:|@import|[\"'(]//") is { Success: true } address)
            {
                Faults.Add($"{file} holds {address.Value}. The style and the script load nothing from elsewhere.");
            }
        }
    }

    // The run that built a package also keeps the archive of its source, which a public build has to offer (C-0009 section 6).
    private static string RunOf(Entry post) => $"{Repository}/actions/runs/{Escape(post.Value("run"))}";

    private static string PackageOf(Entry post) => $"{RunOf(post)}/artifacts/{Escape(post.Value("artifact"))}";

    private static string AboutOf(Entry post, Language language) =>
        string.Format(CultureInfo.InvariantCulture, language.About, Escape(post.Value("size")), FormatDay(post.Value("until"), language));

    // On that day the script of the site puts these words in place of the button inside the element.
    private static string UntilOf(Entry post, Language language) => $"data-until=\"{post.Value("until")}\" data-expired=\"{language.Expired}\"";

    private static string RenderPost(Entry post, Language language, string heading, bool linked, bool main)
    {
        var name = Escape(post.Value("title"));
        var head = linked ? $"<a href=\"{post.Name}{language.Suffix}.html\">{name}</a>" : name;
        var version = Escape(post.Value("version"));
        var text = new List<string>
        {
            $"<article id=\"{post.Name}\">\n<header><time datetime=\"{post.Value("date").Split(' ')[0]}\">{FormatDay(post.Value("date"), language)}</time>",
            post.Has("version") ? $"<span class=\"version\">{version}</span>" : "",
            $"</header>\n<div class=\"text\">\n{OpenTitle(heading, post.Value("title"))}{head}</{heading}>\n",
            post.Body,
        };
        if (post.Has("run"))
        {
            text.Add($"<div class=\"download\" {UntilOf(post, language)}><div><strong>{language.Build} {version}</strong>");
            text.Add($"<span>{AboutOf(post, language)}</span><span><a href=\"install{language.Suffix}.html\">{language.Install}</a>");
            text.Add($" <a href=\"{RunOf(post)}\">{language.Source}</a></span></div>");
            text.Add($"<a class=\"button{(main ? " main" : "")}\" href=\"{PackageOf(post)}\">{language.Download}</a></div>\n");
        }

        text.Add("</div>\n</article>\n");
        return string.Concat(text);
    }

    // A part of a page is a heading and what follows it up to the next one. On a wide screen the heading stands beside the rest.
    private string RenderParts(string path, string body)
    {
        var parts = Regex.Split(body, "^(?=<h2[ >])", RegexOptions.Multiline);
        if (Regex.Count(body, "<h2[ >]") != parts.Length - 1 || Regex.Count(body, "</h2>") != parts.Length - 1)
        {
            Faults.Add($"{path}: each <h2> has to begin its line and to end with </h2>.");
            return body;
        }

        return parts[0] + string.Concat(parts.Skip(1).Select(part =>
        {
            var end = part.IndexOf("</h2>", StringComparison.Ordinal) + "</h2>".Length;
            return $"<section class=\"part\">\n{part[..end]}\n<div>\n{part[end..].TrimStart()}</div>\n</section>\n";
        }));
    }

    private static string FormatDay(string date, Language language) =>
        DateOnly.TryParseExact(date.Split(' ')[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
            ? day.ToString(language.DayFormat, CultureInfo.InvariantCulture)
            : "";

    private static string RenderButton(string page, string text, Language language) =>
        $"<a class=\"button\" href=\"{page}{language.Suffix}.html\">{text}</a>";

    // A browser breaks a Chinese line between any two characters, also inside a word. A title with spaces breaks there (site.css).
    private static string OpenTitle(string heading, string title) => title.Contains(' ') ? $"<{heading} class=\"spaced\">" : $"<{heading}>";

    private static string Escape(string text) => WebUtility.HtmlEncode(text);

    // The part of Markdown that the posts need: headings, paragraphs, lists, quotes as notes, pictures on a line of
    // their own, links, bold and code. Everything else is text; HTML is shown, not run. An empty line parts one block from
    // the next, and only lists and notes have more than one line.
    private string RenderMarkdown(string path, string text)
    {
        var html = new List<string>();
        foreach (var block in Regex.Split(text.Trim(), "\n{2,}"))
        {
            var lines = block.Split('\n');
            if (block.StartsWith("![", StringComparison.Ordinal))
            {
                html.Add(RenderPicture(path, block));
            }
            else if (lines.All(line => line.StartsWith("- ", StringComparison.Ordinal)))
            {
                html.Add($"<ul>{string.Concat(lines.Select(line => $"<li>{RenderInline(path, line[2..])}</li>"))}</ul>\n");
            }
            else if (lines.All(line => Regex.IsMatch(line, "^[0-9]+\\. ")))
            {
                html.Add($"<ol>{string.Concat(lines.Select(line => $"<li>{RenderInline(path, line[(line.IndexOf(' ', StringComparison.Ordinal) + 1)..])}</li>"))}</ol>\n");
            }
            else if (lines.All(line => line.StartsWith("> ", StringComparison.Ordinal)))
            {
                html.Add($"<p class=\"note\">{RenderInline(path, string.Join(' ', lines.Select(line => line[2..])))}</p>\n");
            }
            else if (lines.Length > 1)
            {
                Faults.Add($"{path}: \"{lines[0]}\" and the line below it need an empty line between them.");
            }
            else if (block.StartsWith("## ", StringComparison.Ordinal))
            {
                html.Add($"<h3>{RenderInline(path, block[3..])}</h3>\n");
            }
            else if (block.StartsWith('#'))
            {
                Faults.Add($"{path}: \"{block}\" is not a heading of a post, which begins with \"## \".");
            }
            else if (block.Length > 0)
            {
                html.Add($"<p>{RenderInline(path, block)}</p>\n");
            }
        }

        return string.Concat(html);
    }

    // A picture names its size, so that the text below it does not jump when it arrives. One in the shape of an iPhone's
    // screen (2622 by 1206 on the 17 Pro, and the same shape on the others) is shown as the phone, any other as it is.
    private string RenderPicture(string path, string block)
    {
        var picture = Regex.Match(block, "^!\\[([^\\]]*)\\]\\(\\.\\./images/([^)\\s/]+)\\)$");
        var file = Path.Combine(_source, "images", picture.Groups[2].Value);
        if (!picture.Success || !File.Exists(file))
        {
            Faults.Add($"{path}: \"{block}\" is not a picture of the site, such as ![What it shows](../images/name.png) on a line of its own.");
            return "";
        }

        var size = "";
        var look = "";
        // The first bytes of a PNG hold its width and height.
        Span<byte> head = stackalloc byte[24];
        using var stream = File.OpenRead(file);
        if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) == head.Length && head[1..4].SequenceEqual("PNG"u8))
        {
            var width = BinaryPrimitives.ReadInt32BigEndian(head[16..]);
            var height = BinaryPrimitives.ReadInt32BigEndian(head[20..]);
            size = $" width=\"{width}\" height=\"{height}\"";
            look = ((double)Math.Max(width, height) / Math.Min(width, height)) switch
            {
                > 2.14 and < 2.21 => $" class=\"screen{(height > width ? " upright" : "")}\"",
                _ => "",
            };
        }

        return $"<img src=\"images/{Escape(picture.Groups[2].Value)}\"{look}{size} alt=\"{Escape(picture.Groups[1].Value)}\" loading=\"lazy\">\n";
    }

    // A post names a page of the site or another post by its file in the repository, so that the link works there too.
    // In the site all pages lie beside each other.
    private string RenderInline(string path, string text)
    {
        text = Regex.Replace(Escape(text), "`([^`]+)`", "<code>$1</code>");
        text = Regex.Replace(text, "\\*\\*(.+?)\\*\\*", "<strong>$1</strong>");
        // An address may hold a pair of parentheses.
        return Regex.Replace(text, "\\[([^\\]]+)\\]\\(((?:[^()]|\\([^()]*\\))*)\\)", match =>
        {
            var to = match.Groups[2].Value;
            var inside = Regex.Match(to, "^(?:\\.\\./pages/([A-Za-z0-9_-]+)\\.html|([A-Za-z0-9_-]+)\\.md)(#[A-Za-z0-9_-]+)?$");
            if (inside.Success)
            {
                to = $"{inside.Groups[1].Value}{inside.Groups[2].Value}.html{inside.Groups[3].Value}";
            }
            else if (!to.StartsWith("https://", StringComparison.Ordinal))
            {
                Faults.Add($"{path}: a link leads to \"{to}\". It must be https://, ../pages/name.html or the file of another post, name.md.");
            }

            return $"<a href=\"{to}\">{match.Groups[1].Value}</a>";
        });
    }
}

// Builds a small site with two posts and one page, and then the same site with one fault at a time. Each fault must
// be found, with the name of the file that holds it.
internal static class SelfTest
{
    private static readonly string s_folder = Path.Combine(Path.GetTempPath(), $"paneport-site-{Guid.NewGuid():N}");
    private static readonly (string Suffix, string Other)[] s_languages = [("", "_zh_CN"), ("_zh_CN", "")];
    private const string BuildValues = "version: 1\nrun: 11\nartifact: 22\nsize: 5\nuntil: 2026-03-04\n";
    private static int s_total;
    private static int s_failed;

    public static int Run()
    {
        Console.WriteLine("Self-test of tools/BuildSite.cs, on small sites of its own.");
        try
        {
            TestCleanSite();
            TestManyPosts();
            TestForms();
            TestFolders();
            Console.WriteLine("Each fault is found and named:");
            ExpectFault("posts/2026-01-02-first.md has no file in the other language", ("posts/2026-01-02-first_zh_CN.md", _ => null));
            ExpectFault("pages/about_zh_CN.html has no file in the other language", ("pages/about.html", _ => null));
            ExpectFault("posts/2026-01-02-first: \"size\" is not the same", Swap("posts/2026-01-02-first_zh_CN.md", "size: 5", "size: 6"));
            ExpectFault("posts/2026-01-02-first.md has no \"artifact\"", Swap("posts/2026-01-02-first.md", "artifact: 22\n", ""));
            ExpectFault("posts/2026-01-03-second.md has no \"run\"", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-03\nversion: 2"));
            ExpectFault("posts/2026-01-02-first.md: \"run\" is not a number", Swap("posts/2026-01-02-first.md", "run: 11", "run: https://example.com/11"));
            ExpectFault("posts/2026-01-03-second.md: \"date\" is not a date", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 3 January"));
            ExpectFault("posts/2026-01-03-second.md: \"date\" is not a date", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-03 7:00"));
            ExpectFault("posts/2026-01-02-first.md: \"until\" is not a date", Swap("posts/2026-01-02-first.md", "until: 2026-03-04", "until: 2026-03-04 end"));
            ExpectFault("posts/2026-01-02-first and posts/2026-01-03-second have the same date", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-02"), Swap("posts/2026-01-03-second_zh_CN.md", "date: 2026-01-03", "date: 2026-01-02"));
            ExpectFault("posts/2026-01-03-second.md has no \"title\"", Swap("posts/2026-01-03-second.md", "title: The second", "title:"));
            ExpectFault("posts/2026-01-03-second.md does not begin with a block of values", ("posts/2026-01-03-second.md", _ => "Only text.\n"));
            ExpectFault("posts/2026-01-03-second.md: \"no value\" is not a name and a value", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-03\nno value"));
            ExpectFault("pages/about.html has no \"title\"", Swap("pages/about.html", "title: About us", "name: About us"));
            ExpectFault("Two pages would be about.html", AddPost("about"));
            ExpectFault("Two pages would be index.html", AddPost("index"));
            ExpectFault("pages/about.html: each <h2> has to begin its line", Swap("pages/about.html", "One</h2>", "One"));
            ExpectFault("pages/about.html: each <h2> has to begin its line", Swap("pages/about.html", "<h2", "<p>Text</p> <h2"));
            ExpectFault("about.html holds {{versoin}}", Swap("pages/about.html", "<p>Text</p>", "<p>{{versoin}}</p>"));
            ExpectFault("about.html holds {{download}}, for which the build has no value", [.. s_languages.Select(language => Swap($"posts/2026-01-02-first{language.Suffix}.md", BuildValues, ""))]);
            ExpectFault("pages/about.html links the newest test build with {{download}}, but no element around it has {{until}}", Swap("pages/about.html", " {{until}}", ""));
            ExpectFault("pages/about.html holds \"<script\"", Swap("pages/about.html", "<p>Text</p>", "<script src=\"site.js\"></script>"));
            ExpectFault("home.html holds \"onclick=\"", Swap("home.html", "<a ", "<a onclick=\"go()\" "));
            ExpectFault("index.html loads https://example.com/a.js", Swap("layout.html", "<title>", "<script src=\"https://example.com/a.js\"></script>\n<title>"));
            ExpectFault("index.html loads //example.com/a.png", Swap("home.html", "<a ", "<img alt=\"\" src=\"//example.com/a.png\"><a "));
            ExpectFault("site.css holds @import", ("site.css", _ => "@import \"other.css\";"));
            ExpectFault("site.js holds https:", ("site.js", _ => "fetch('https://example.com/');"));
            ExpectFault("images/phone.svg is not a PNG file", ("images/phone.svg", _ => "<svg/>"));
            ExpectFault("404.html is not there", ("404.html", _ => null));
            ExpectFault("404.html leads to index.html. Its links have to begin with /Paneport/", Swap("404.html", "/Paneport/index.html", "index.html"));
            ExpectFault("404.html leads to gone.html, which is not part of the site", Swap("404.html", "/Paneport/index.html", "/Paneport/gone.html"));
            ExpectFault("\"## Head\" and the line below it need an empty line", Swap("posts/2026-01-03-second.md", "> A note.", "## Head\nText"));
            ExpectFault("\"A sentence:\" and the line below it need an empty line", Swap("posts/2026-01-03-second.md", "> A note.", "A sentence:\n- One\n- Two"));
            ExpectFault("\"### Head\" is not a heading of a post", Swap("posts/2026-01-03-second.md", "> A note.", "### Head"));
            ExpectFault("leads to gone.html, which is not part of the site", Swap("posts/2026-01-02-first.md", "../pages/about.html#one", "../pages/gone.html"));
            ExpectFault("leads to the place \"two\" of about.html", Swap("posts/2026-01-02-first.md", "about.html#one", "about.html#two"));
            ExpectFault("posts/2026-01-02-first.md: a link leads to \"about.html#one\"", Swap("posts/2026-01-02-first.md", "../pages/about.html#one", "about.html#one"));
            ExpectFault("is not a picture of the site", Swap("posts/2026-01-02-first.md", "../images/phone.png", "../images/gone.png"));
            ExpectFault("is not a picture of the site", Swap("posts/2026-01-02-first.md", "../images/phone.png", "images/phone.png"));
        }
        finally
        {
            if (Directory.Exists(s_folder))
            {
                Directory.Delete(s_folder, recursive: true);
            }
        }

        Console.WriteLine(s_failed == 0
            ? $"Self-test passed: {s_total} of {s_total} checks as expected."
            : $"Self-test failed: {s_failed} of {s_total} checks.");
        return s_failed == 0 ? 0 : 1;
    }

    private static void TestCleanSite()
    {
        Console.WriteLine("A site without a fault:");
        var site = Make();
        Expect(site.Faults.Count == 0, $"has none{string.Concat(site.Faults.Select(fault => $" ({fault})"))}");
        var home = site.Pages["index.html"];
        var post = site.Pages["2026-01-02-first.html"];
        var about = site.Pages["about.html"];
        Expect(site.Pages.Count == 11, "has the home page, two posts and two pages in two languages, and one page for a wrong address");
        Expect(home.IndexOf("The second", StringComparison.Ordinal) < home.IndexOf("The first", StringComparison.Ordinal), "shows the newest post first");
        Expect(home.Contains("<a href=\"#posts\">test build 1</a>"), "names the newest test build on the home page");
        Expect(post.Contains("href=\"https://github.com/recelilious/Paneport/actions/runs/11/artifacts/22\""), "links the package of a post");
        Expect(post.Contains("<a href=\"https://github.com/recelilious/Paneport/actions/runs/11\">Source code</a>"), "links the run that keeps its source");
        Expect(post.Contains("<img src=\"images/phone.png\" class=\"screen\" width=\"2622\" height=\"1206\" alt=\"A game\""), "gives a picture its size and shows a phone's screen as one");
        Expect(post.Contains("<a href=\"about.html#one\">") && post.Contains("<a href=\"2026-01-03-second.html\">"), "turns links between files into links between pages");
        Expect(post.Contains("&lt;b&gt;") && !post.Contains("<b>"), "shows HTML in a post as text");
        Expect(post.Contains("<h1 class=\"spaced\">The first</h1>"), "marks a title that may break at its spaces");
        Expect(site.Pages["2026-01-02-first_zh_CN.html"].Contains(">2026 年 1 月 2 日</time>"), "writes the day as the language does");
        Expect(about.Contains("<section class=\"part\">\n<h2 id=\"one\">One</h2>\n<div>\n<p>Text</p>"), "makes a part of each heading of a page");
        Expect(about.Contains("<p data-until=\"2026-03-04\" data-expired=\"No longer there\"><a href=\"https://github.com/recelilious/Paneport/actions/runs/11/artifacts/22\">Get it</a> 5 MB."), "tells the script and the reader of a page when the package goes");
        Expect(Regex.Count(about, "aria-current") == 1 && about.Contains("<a href=\"about.html\" aria-current=\"page\">"), "marks the entry of the menu");
    }

    // What is allowed beside the plain forms.
    private static void TestForms()
    {
        Console.WriteLine("Forms that are allowed:");
        var about = Make(Swap("pages/about.html", "One</h2>\n", "One</h2> <p>Same line</p>\n")).Pages["about.html"];
        Expect(about.Contains("<h2 id=\"one\">One</h2>\n<div>\n<p>Same line</p>\n<p>Text</p>"), "text on the line of a heading");
        about = Make(("pages/about.html", _ => "---\ntitle: About us\n---\n<h2 id=\"one\">One</h2>")).Pages["about.html"];
        Expect(about.Contains("<h2 id=\"one\">One</h2>\n<div>\n</div>\n</section>"), "a page whose last line has no end");
        var day = s_languages.SelectMany(language => new[] { ("2026-01-05-early", "09:30"), ("2026-01-05-late", "12:00") }
            .Select(post => ($"posts/{post.Item1}{language.Suffix}.md", (Func<string, string?>)(_ => $"---\ntitle: {post.Item1}\ndate: 2026-01-05 {post.Item2}\n---\nText.\n"))));
        var home = Make([.. day]).Pages["index.html"];
        Expect(home.IndexOf("2026-01-05-late", StringComparison.Ordinal) < home.IndexOf("2026-01-05-early", StringComparison.Ordinal), "two posts of one day, by their time");
        var site = Make(Swap("posts/2026-01-03-second.md", "> A note.", "[A page](https://example.com/Tar_(computing)) and text."));
        Expect(site.Faults.Count == 0 && site.Pages["2026-01-03-second.html"].Contains("<a href=\"https://example.com/Tar_(computing)\">A page</a> and text."), "a link with parentheses in its address");
    }

    // The folder that is written is emptied first, so nothing else may be in it.
    private static void TestFolders()
    {
        Console.WriteLine("The folder that is written:");
        var site = Make();
        var source = Path.Combine(s_folder, "source");
        CopyFolder(Path.Combine(s_folder, $"{s_total}-0"), source);
        site = new Site(source);
        var target = Path.Combine(s_folder, "out");
        Expect(site.WriteTo(target) is null, "may be new");
        Directory.CreateDirectory(Path.Combine(target, "old"));
        File.WriteAllText(Path.Combine(target, "old", "old.html"), "");
        File.WriteAllText(Path.Combine(target, "old.html"), "");
        var written = site.WriteTo(target) is null;
        var files = Directory.GetFileSystemEntries(target, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(target, file).Replace('\\', '/')).ToHashSet();
        Expect(written && files.SetEquals([.. site.Pages.Keys, "site.css", "site.js", "images", "images/phone.png", ".nojekyll"]), "holds the site and nothing else after a second run");
        var other = Path.Combine(s_folder, "other");
        Directory.CreateDirectory(other);
        File.WriteAllText(Path.Combine(other, ".nojekyll"), "");
        File.WriteAllText(Path.Combine(other, "keep.html"), "");
        Expect(site.WriteTo(other) is not null && File.Exists(Path.Combine(other, "keep.html")), "is refused when it holds files of someone else");
        var before = CountFiles(source);
        string[] refused = [source, s_folder, Path.Combine(source, "posts"), Path.Combine(source, "new")];
        Expect(refused.All(folder => site.WriteTo(folder) is not null) && CountFiles(source) == before && !Directory.Exists(Path.Combine(source, "new")),
            "is refused when it is, holds or lies in the sources");
        // Only asked, never written: these are the repository and the folder around it.
        Expect(site.RefusalOf(".") is not null && site.RefusalOf("..") is not null && site.RefusalOf(Path.Combine("build", "never-there")) is null,
            "is refused when it is or holds the current folder, and not when it lies in it");
    }

    private static int CountFiles(string folder) => Directory.GetFiles(folder, "*", SearchOption.AllDirectories).Length;

    private static void CopyFolder(string from, string to)
    {
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }
    }

    private static void TestManyPosts()
    {
        Console.WriteLine("A site with twelve posts:");
        var more = Enumerable.Range(10, 10).SelectMany(day => s_languages.Select(language =>
            ($"posts/2026-02-{day}-more{language.Suffix}.md", (Func<string, string?>)(_ => $"---\ntitle: More\ndate: 2026-02-{day}\n---\nText.\n"))));
        var site = Make([.. more]);
        Expect(site.Faults.Count == 0 && Regex.Count(site.Pages["index.html"], "<article ") == 10, "shows ten on the home page");
        Expect(Regex.Count(site.Pages["older-1.html"], "<article ") == 2 && site.Pages["index.html"].Contains("href=\"older-1.html\""), "and the others on a page of their own");
    }

    private static void ExpectFault(string fault, params (string Path, Func<string, string?> Change)[] changes)
    {
        var faults = Make(changes).Faults;
        Expect(faults.Any(found => found.Contains(fault, StringComparison.Ordinal)), $"{fault}{(faults.Count == 0 ? " (no fault found)" : "")}");
    }

    private static (string Path, Func<string, string?> Change) Swap(string path, string old, string now) => (path, text => text.Contains(old, StringComparison.Ordinal)
        ? text.Replace(old, now, StringComparison.Ordinal)
        : throw new InvalidOperationException($"{path} of the self-test does not hold \"{old}\"."));

    // A post in both languages, under a name that is not free.
    private static (string Path, Func<string, string?> Change)[] AddPost(string name) =>
        [.. s_languages.Select(language => ($"posts/{name}{language.Suffix}.md", (Func<string, string?>)(_ => "---\ntitle: One more\ndate: 2026-01-04\n---\nText.\n")))];

    // A change gets the text of the file, empty for a new one, and gives the new text, or null to leave the file out.
    private static Site Make(params (string Path, Func<string, string?> Change)[] changes)
    {
        var folder = Path.Combine(s_folder, $"{s_total}-{changes.Length}");
        var files = new Dictionary<string, string?>
        {
            ["site.css"] = "",
            ["site.js"] = "",
            ["404.html"] = "<link rel=\"stylesheet\" href=\"/Paneport/site.css\">\n<a href=\"/Paneport/index.html\">Home</a>\n",
        };
        foreach (var (suffix, other) in s_languages)
        {
            files[$"layout{suffix}.html"] = $"<title>{{{{title}}}}Site</title>\n<link rel=\"stylesheet\" href=\"site.css\">\n<a href=\"index{suffix}.html\" data-section=\"progress\">Posts</a>\n"
                + $"<a href=\"about{suffix}.html\" data-section=\"about\">About</a>\n<a href=\"{{{{page}}}}{other}.html\">Other</a>\n{{{{body}}}}";
            files[$"home{suffix}.html"] = "<a href=\"#posts\">{{version}}</a>\n";
            files[$"pages/about{suffix}.html"] = "---\ntitle: About us\n---\n<p>Lead</p>\n<h2 id=\"one\">One</h2>\n<p>Text</p>\n<p {{until}}><a href=\"{{download}}\">Get it</a> {{about}}</p>\n";
            files[$"pages/install{suffix}.html"] = "---\ntitle: Install\n---\n<p>Text</p>\n";
            files[$"posts/2026-01-02-first{suffix}.md"] = $"---\ntitle: The first\ndate: 2026-01-02\n{BuildValues}---\n"
                + $"![A game](../images/phone.png)\n\n- [Here](../pages/about{suffix}.html#one) and [there](2026-01-03-second{suffix}.md)\n- <b>text</b>\n";
            files[$"posts/2026-01-03-second{suffix}.md"] = "---\ntitle: The second\ndate: 2026-01-03\n---\n> A note.\n";
        }

        foreach (var (path, change) in changes)
        {
            files[path] = change(files.GetValueOrDefault(path) ?? "");
        }

        foreach (var (path, text) in files.Where(file => file.Value is not null))
        {
            var file = Path.Combine(folder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, text);
        }

        // The start of a PNG of 2622 by 1206, the screen of an iPhone 17 Pro held sideways.
        Directory.CreateDirectory(Path.Combine(folder, "images"));
        File.WriteAllBytes(Path.Combine(folder, "images", "phone.png"), [0x89, .. "PNG\r\n"u8, 0x1A, 0x0A, 0, 0, 0, 13, .. "IHDR"u8, 0, 0, 0x0A, 0x3E, 0, 0, 0x04, 0xB6]);
        return new Site(folder);
    }

    private static void Expect(bool passed, string description)
    {
        s_total++;
        s_failed += passed ? 0 : 1;
        Console.WriteLine($"  {(passed ? "ok  " : "FAIL")} {description}");
    }
}
