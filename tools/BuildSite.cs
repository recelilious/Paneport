#!/usr/bin/env dotnet
// SPDX-FileCopyrightText: 2026 recelilious and the Paneport contributors
// SPDX-License-Identifier: MIT

// Builds the project's web site from docs/site/ into build/site/. A post is one file for each language in
// docs/site/posts/, and a page one for each in docs/site/pages/; docs/site/README.md says how to write them.
//
//   dotnet run tools/BuildSite.cs [-- --out <folder>]
//   dotnet run tools/BuildSite.cs -- --self-test       build small sites of its own, most of them with one fault
//
// It writes nothing when a post or page lacks one of its languages, when the two languages of a post differ in a
// value that must be the same, or when a link or picture inside the site leads nowhere.
// Exit codes: 0 built, 1 the site has a fault, 2 usage.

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
    foreach (var fault in site.Faults)
    {
        Console.Error.WriteLine($"error: {fault}");
        if (annotate)
        {
            Console.WriteLine($"::error title=Web site::{fault.Replace("%", "%25").Replace("\r", "%0D").Replace("\n", "%0A")}");
        }
    }

    return 1;
}

site.WriteTo(target);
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

    // The values of a post that has a test build: all of them or none.
    private static readonly string[] s_buildValues = ["version", "run", "artifact", "size", "until"];
    private static readonly string[] s_dateValues = ["date", "until"];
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
            .OrderByDescending(post => post.Value("date"), StringComparer.Ordinal).ToList());
        ComparePosts(posts[s_languages[0]], posts[s_languages[1]]);
        PostCount = posts[s_languages[0]].Count;
        foreach (var language in s_languages)
        {
            AddPages(language, posts[language]);
        }

        CheckLinks();
    }

    public List<string> Faults { get; } = [];

    public Dictionary<string, string> Pages { get; } = [];

    public int PostCount { get; }

    public void WriteTo(string target)
    {
        // Only what is in the folder goes: a terminal or a preview that stands in it keeps the folder itself.
        var last = Directory.CreateDirectory(target);
        foreach (var file in last.EnumerateFiles())
        {
            file.Delete();
        }

        foreach (var folder in last.EnumerateDirectories())
        {
            folder.Delete(recursive: true);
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

        // GitHub Pages leaves the files as they are.
        File.WriteAllText(Path.Combine(target, ".nojekyll"), "");
    }

    private void AddPages(Language language, List<Entry> posts)
    {
        var latest = posts.FirstOrDefault(post => post.Has("run"));
        var home = nameLatest(ReadText($"home{language.Suffix}.html"));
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
            AddPage(page.Name, language, title, page.Name,
                $"<div class=\"wrap page\">\n{OpenTitle("h1", title)}{Escape(title)}</h1>\n{RenderParts(nameLatest(page.Body))}</div>\n");
        }

        // The home page and the other pages may name the newest test build and link to it.
        string nameLatest(string text) => text
            .Replace("{{version}}", latest is null ? "" : $"{language.Build} {Escape(latest.Value("version"))}")
            .Replace("{{download}}", latest is null ? "" : PackageOf(latest))
            .Replace("{{source}}", latest is null ? "" : RunOf(latest));
    }

    private void AddPage(string name, Language language, string? title, string section, string body)
    {
        var layout = ReadText($"layout{language.Suffix}.html");
        var page = layout.Replace("{{title}}", title is null ? "" : $"{Escape(title)} · ").Replace("{{page}}", name).Replace("{{body}}", body);
        // The entry of the menu to which the page belongs is marked.
        Pages[$"{name}{language.Suffix}.html"] = Regex.Replace(page, " data-section=\"([a-z]+)\"",
            match => match.Groups[1].Value == section ? " aria-current=\"page\"" : "");
    }

    private IEnumerable<string> ListAssets() => Directory.GetFiles(_source, "*.css")
        .Concat(Directory.GetFiles(_source, "*.js"))
        .Concat(Directory.GetFiles(Path.Combine(_source, "images")))
        .Select(file => Path.GetRelativePath(_source, file).Replace('\\', '/'));

    private string ReadText(string name) => File.ReadAllText(Path.Combine(_source, name)).ReplaceLineEndings("\n");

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
        Faults.AddRange(needed.Where(value => !values.ContainsKey(value)).Select(value => $"{path} has no \"{value}\"."));
        Faults.AddRange(s_numberValues.Where(value => values.TryGetValue(value, out var number) && !Regex.IsMatch(number, "^[0-9]+$"))
            .Select(value => $"{path}: \"{value}\" is not a number."));
        foreach (var value in s_dateValues.Where(values.ContainsKey))
        {
            if (!DateOnly.TryParseExact(values[value].Split(' ')[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            {
                Faults.Add($"{path}: \"{value}\" is not a date such as 2026-12-31.");
                values[value] = "2000-01-01";
            }
        }

        var body = text[(end + 5)..];
        return new(name, values, isPost ? RenderMarkdown(path, body) : body);
    }

    private void ComparePosts(List<Entry> english, List<Entry> chinese)
    {
        foreach (var (one, two) in english.Join(chinese, post => post.Name, post => post.Name, (one, two) => (one, two)))
        {
            Faults.AddRange(s_buildValues.Prepend("date").Where(value => one.Value(value) != two.Value(value))
                .Select(value => $"posts/{one.Name}: \"{value}\" is not the same in both languages."));
        }
    }

    private void CheckLinks()
    {
        var known = Pages.Keys.Concat(ListAssets()).ToHashSet();
        foreach (var (name, text) in Pages)
        {
            foreach (Match match in Regex.Matches(text, "(?:href|src|srcset)=\"([^\"#:]*)(?:#([^\"]*))?\""))
            {
                var to = match.Groups[1].Length > 0 ? match.Groups[1].Value : name;
                var place = match.Groups[2].Value;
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

    // The run that built a package also keeps the archive of its source, which a public build has to offer (C-0009 section 6).
    private static string RunOf(Entry post) => $"{Repository}/actions/runs/{Escape(post.Value("run"))}";

    private static string PackageOf(Entry post) => $"{RunOf(post)}/artifacts/{Escape(post.Value("artifact"))}";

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
            var until = post.Value("until");
            var about = string.Format(CultureInfo.InvariantCulture, language.About, Escape(post.Value("size")), FormatDay(until, language));
            text.Add($"<div class=\"download\" data-until=\"{until}\" data-expired=\"{language.Expired}\"><div><strong>{language.Build} {version}</strong>");
            text.Add($"<span>{about}</span><span><a href=\"install{language.Suffix}.html\">{language.Install}</a>");
            text.Add($" <a href=\"{RunOf(post)}\">{language.Source}</a></span></div>");
            text.Add($"<a class=\"button{(main ? " main" : "")}\" href=\"{PackageOf(post)}\">{language.Download}</a></div>\n");
        }

        text.Add("</div>\n</article>\n");
        return string.Concat(text);
    }

    // A part of a page is a heading and what follows it up to the next one. On a wide screen the heading stands beside the rest.
    private static string RenderParts(string body)
    {
        var parts = Regex.Split(body, "^(?=<h2[ >])", RegexOptions.Multiline);
        return parts[0] + string.Concat(parts.Skip(1).Select(part =>
        {
            var end = part.IndexOf("</h2>\n", StringComparison.Ordinal) + "</h2>\n".Length;
            return $"<section class=\"part\">\n{part[..end]}<div>\n{part[end..]}</div>\n</section>\n";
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
    // their own, links, bold and code. Everything else is text; HTML is shown, not run.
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
            else if (block.StartsWith("## ", StringComparison.Ordinal))
            {
                html.Add($"<h3>{RenderInline(path, block[3..])}</h3>\n");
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
            else if (block.Length > 0)
            {
                html.Add($"<p>{RenderInline(path, string.Join(' ', lines))}</p>\n");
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
        return Regex.Replace(text, "\\[([^\\]]+)\\]\\(([^)]*)\\)", match =>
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
    private static int s_total;
    private static int s_failed;

    public static int Run()
    {
        Console.WriteLine("Self-test of tools/BuildSite.cs, on small sites of its own.");
        try
        {
            TestCleanSite();
            TestManyPosts();
            Console.WriteLine("Each fault is found and named:");
            ExpectFault("posts/2026-01-02-first.md has no file in the other language", ("posts/2026-01-02-first_zh_CN.md", _ => null));
            ExpectFault("pages/about_zh_CN.html has no file in the other language", ("pages/about.html", _ => null));
            ExpectFault("posts/2026-01-02-first: \"size\" is not the same", Swap("posts/2026-01-02-first_zh_CN.md", "size: 5", "size: 6"));
            ExpectFault("posts/2026-01-02-first.md has no \"artifact\"", Swap("posts/2026-01-02-first.md", "artifact: 22\n", ""));
            ExpectFault("posts/2026-01-03-second.md has no \"run\"", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-03\nversion: 2"));
            ExpectFault("posts/2026-01-02-first.md: \"run\" is not a number", Swap("posts/2026-01-02-first.md", "run: 11", "run: https://example.com/11"));
            ExpectFault("posts/2026-01-03-second.md: \"date\" is not a date", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 3 January"));
            ExpectFault("posts/2026-01-03-second.md does not begin with a block of values", ("posts/2026-01-03-second.md", _ => "Only text.\n"));
            ExpectFault("posts/2026-01-03-second.md: \"no value\" is not a name and a value", Swap("posts/2026-01-03-second.md", "date: 2026-01-03", "date: 2026-01-03\nno value"));
            ExpectFault("pages/about.html has no \"title\"", Swap("pages/about.html", "title: About us", "name: About us"));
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
        Expect(site.Pages.Count == 10, "has the home page, two posts and two pages in two languages");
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
        Expect(Regex.Count(about, "aria-current") == 1 && about.Contains("<a href=\"about.html\" aria-current=\"page\">"), "marks the entry of the menu");
        var target = Path.Combine(s_folder, "out");
        Directory.CreateDirectory(Path.Combine(target, "old"));
        File.WriteAllText(Path.Combine(target, "old.html"), "");
        site.WriteTo(target);
        var files = Directory.GetFileSystemEntries(target, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(target, file).Replace('\\', '/')).ToHashSet();
        Expect(files.SetEquals([.. site.Pages.Keys, "site.css", "site.js", "images", "images/phone.png", ".nojekyll"]), "writes its files and nothing else into the folder");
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

    // A change gets the text of the file, empty for a new one, and gives the new text, or null to leave the file out.
    private static Site Make(params (string Path, Func<string, string?> Change)[] changes)
    {
        var folder = Path.Combine(s_folder, $"{s_total}-{changes.Length}");
        var files = new Dictionary<string, string?>
        {
            ["site.css"] = "",
            ["site.js"] = "",
        };
        foreach (var (suffix, other) in s_languages)
        {
            files[$"layout{suffix}.html"] = $"<title>{{{{title}}}}Site</title>\n<link rel=\"stylesheet\" href=\"site.css\">\n<a href=\"index{suffix}.html\" data-section=\"progress\">Posts</a>\n"
                + $"<a href=\"about{suffix}.html\" data-section=\"about\">About</a>\n<a href=\"{{{{page}}}}{other}.html\">Other</a>\n{{{{body}}}}";
            files[$"home{suffix}.html"] = "<a href=\"#posts\">{{version}}</a>\n";
            files[$"pages/about{suffix}.html"] = "---\ntitle: About us\n---\n<p>Lead</p>\n<h2 id=\"one\">One</h2>\n<p>Text</p>\n<a href=\"{{download}}\">Get it</a>\n";
            files[$"pages/install{suffix}.html"] = "---\ntitle: Install\n---\n<p>Text</p>\n";
            files[$"posts/2026-01-02-first{suffix}.md"] = "---\ntitle: The first\ndate: 2026-01-02\nversion: 1\nrun: 11\nartifact: 22\nsize: 5\nuntil: 2026-03-04\n---\n"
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
