# Web site

The sources of the project's web site for players, in English and Simplified Chinese. `tools/BuildSite.cs` builds it into `build/site/`, which is not committed.

```bash
dotnet run tools/BuildSite.cs
```

| Path | What it holds |
|---|---|
| `posts/` | The posts of the home page, one file for each language. The newest comes first, ten on a page. |
| `pages/` | The other pages in HTML, one file for each language. They hold text, links and pictures, and no code. Each `<h2>` begins its line and a part, which goes up to the next one; `<h2 class="warn">` puts a band behind it. For the newest test build stand `{{version}}`, `{{download}}` (its package), `{{source}}` (the run that built it) and `{{about}}` (its size and its last day). The element around its button has `{{until}}`, so that the button goes on that day. |
| `pages/feedback.html` | The way to the issue forms in `.github/ISSUE_TEMPLATE/`, which GitHub takes from the default branch. A form has the same questions in both languages. |
| `home.html` | The top of the home page. It shows the version of the newest test build. |
| `layout.html` | What every page has: the bar and the footer. |
| `404.html` | What GitHub shows for a wrong address, in both languages. |
| `site.css`, `site.js` | The look and the motion, by the rules below, and the choice of the language. The site loads nothing from another server, and the build refuses a page that would. |
| `images/` | Pictures of the app with invented games. |

A Chinese file has the name of the English one with `_zh_CN` behind it.

## A new post

Add two files to `posts/`, such as `2026-12-31-controls.md` and `2026-12-31-controls_zh_CN.md`, and build the site:

```text
---
title: New on-screen gamepad buttons
date: 2026-12-31
version: 0.1.0 (2543)
run: 52547978267
artifact: 18160827280
size: 232
until: 2027-03-29
---
The text of the post.
```

- `run` and `artifact` are the two numbers in the address of the package on GitHub, `…/actions/runs/<run>/artifacts/<artifact>`. `size` is in MB, and `until` is the day on which GitHub deletes the package. From then on the page says that the package is gone. A post without a test build leaves out these four and `version`.
- A post links only a package that a run of `main` built, and only when all jobs of that run passed. The package of a pull request may hold a trial that is not for players. When the phone tried the package of a branch, the post names the run of `main` that built the same files: `git diff <commit that was tried> <merge>` shows nothing. Beside each download the page links that run: the archive of the source lies there too, which every public build has to offer (section 6 of [C-0009](../contracts/C-0009-build-signing-release.md)).
- Two posts of one day need a time behind the date, such as `2026-12-26 12:00`, which orders them.
- The text may hold `## headings`, lists, `> notes`, `**bold**`, links, and pictures on a line of their own. A paragraph stands on one line, and an empty line parts it from what follows.
- A link inside the site names the file in this folder, so that it works on GitHub too: `[how to install](../pages/install.html)`, `[the first game](2026-12-24-gunbrella.md)`, `![What the picture shows](../images/play-beside-picture.png)`. A Chinese post names the Chinese file.
- The build fails when a language is missing, when a value has the wrong form or differs between the two languages, when two pages would have one name, or when a link inside the site leads nowhere. `dotnet run tools/BuildSite.cs -- --self-test` tries these faults on a small site of its own. The `checks` job of CI runs both, and asks for the links that lead out of the site.
- `--out <folder>` builds into another folder. The tool empties the folder that it writes, so it refuses one that holds anything else.

## A game that was tried

It gets a row in `pages/games.html` and `pages/games_zh_CN.html` once its record is in [docs/evidence](../evidence/README.md) and its entry in [compat/titles](../../compat/titles/README.md). A game's own cover or a picture of it never goes into the repository.

## How it looks

Colors, buttons, marks and the bar come from the app ([native-pages.md](../design/native-pages.md) section 6). The layout is that of a web page.

- **One grid.** The name in the bar, the titles, the dates of the posts and the headings of the parts share one left edge, and all texts share a second one [1]. On a phone the two become one. A heading or a date stays in sight beside a long text.
- **Lines and space, no cards.** A line and the space around it part what does not belong together [1]. Only what a player must know before installing or posting has a band of color behind it.
- **Straight edges.** Two things are round, apart from the small marks and the rings around what to tap. A button is a capsule, as in the app. A picture of the whole screen has the corners of an iPhone's display, 15.4 % of the short side, and the frame around it follows at the same distance, because corners that do not share a center look pinched or flared [2]. The build knows such a picture by its shape. A picture of a part of the screen has straight edges, like something cut out. No box lies in another box.
- **Seven sizes of type:** 13, 15, 17, 21, 28, 40 and 52 px, where a phone has 24 and 34 for the upper three, and a narrow one 28 for 34. Texts have 17 px, the size that iOS starts from [3]. Distances are steps of 8 px, and of 4 px inside a row.
- **Lines that can be read.** At most 40 Chinese characters or about 80 letters on a line, and lines that are 1.7 times as high as the letters in Chinese and 1.55 times in English [4] [5].
- **Contrast** of at least 4.5 to 1 for every text, in light and in dark, and at least 24 px of height for everything to tap outside a sentence [4]. Color alone never says anything: a mark has a shape of its own, and a link has a line under it.
- **Nothing jumps.** A picture names its size, so that the text below it stays where it is while the picture loads [6]. The build writes the size of the pictures in posts.

## How it moves

Something moves when it answers a tap or shows where a thing went, and for no other reason [7] [8].

| What | How |
|---|---|
| A tap on a button | It shrinks to 97 % for as long as it is held, in 100 ms |
| Another page | The bar stays and its line moves to the new entry, 300 ms. The old text goes in 90 ms, then the new one comes in 200 |
| A post that opens from the stream, and the way back | The post moves from its old place to its new one, 300 ms |
| A question | Its answer unfolds in 250 ms and folds up in 200. A second tap turns it round from where it stands |
| A link into the middle of a page | The place where it led is marked for a moment |
| The ring around what to tap | It closes on the button while the picture scrolls into view |
| The phones at the top of the home page | They come in once a visit, 400 ms. The text beside them does not wait |

- It starts fast and ends slowly, and what comes takes a little longer than what goes [8].
- Texts and pictures do not fly in while a visitor scrolls, and nothing moves at another speed than the page: that makes reading hard, and some people get dizzy [9].
- Who has asked the system for less motion gets none of it [4]. A browser without one of these features shows the page at once.

## Sources

Read on 2026-12-31:

1. Apple, [Human Interface Guidelines: Layout](https://developer.apple.com/design/human-interface-guidelines/layout)
2. Apple, [Get to know the new design system](https://developer.apple.com/videos/play/wwdc2025/356/), on concentric shapes
3. Apple, [Human Interface Guidelines: Typography](https://developer.apple.com/design/human-interface-guidelines/typography)
4. W3C, [WCAG 2.2](https://www.w3.org/TR/WCAG22/), success criteria 1.4.1, 1.4.3, 1.4.8, 2.3.3 and 2.5.8
5. W3C, [Requirements for Chinese Text Layout](https://www.w3.org/TR/clreq/), on the length of lines and the space between them
6. web.dev, [Optimize Cumulative Layout Shift](https://web.dev/articles/optimize-cls)
7. Apple, [Human Interface Guidelines: Motion](https://developer.apple.com/design/human-interface-guidelines/motion)
8. Nielsen Norman Group, [Executing UX Animations: Duration and Motion Characteristics](https://www.nngroup.com/articles/animation-duration/)
9. Nielsen Norman Group, [What Parallax Lacks](https://www.nngroup.com/articles/parallax-usability/)

## How the texts read

The site is for players, and nobody likes to read much. The texts say things the way a person does who has just tried them:

- What works comes first, then what does not work yet, then what comes next. No figures of speech, no slogans, no sentence that only sums up the ones before it.
- Short, plain sentences. A technical word stands only where players use it themselves, such as JIT, and one page says what it means.
- A step of a guide has one sentence on why it is needed and one or two on what to do. The buttons are named as the app names them, and a picture shows the part of the screen that counts, with a ring around what to tap. What only some readers need goes into `pages/questions.html`, where each answer opens with a tap.
- Only what a record in [docs/evidence](../evidence/README.md) or another document of the repository supports. What nobody has tried on a phone yet, the text says so.
