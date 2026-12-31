# App icon

| Author | Timestamp (UTC) |
|---|---|
| Claude (Anthropic), for the Paneport project | 2026-12-31T11:30Z |

What the icon of Paneport shows, its shapes and colors, how it gets into the app and what was checked. recelilious chose it on 2026-12-31, after several rounds of drafts.

<p>
  <img src="app-icon/light.svg" width="200" alt="The icon in the light look: a rounded window on a black ground, in it a low white sun, partly set, over a grey sea, and a light grey pier that runs from just above the lower edge into the window">
  <img src="app-icon/dark.svg" width="200" alt="The same icon in the dark look, with a ground that is a little lighter">
</p>

These two pictures are drawings of ours. iOS cuts the outer shape itself, so theirs is only close to it.

## 1. What it shows

A window, and a pier that runs from the viewer through it, towards a low sun over the sea: the two halves of the name, pane and port.

recelilious decided:

- **Seen straight ahead, without a lighthouse.** A lighthouse was in some of the drafts.
- **Few parts,** so that it reads at the size of the home screen: a pier of three boards, with one pair of posts at its far end.
- **Plain colors, no gradients.**
- **Black, white and greys,** out of versions in color and without. The pages of the app are black, white and grey too ([native-pages.md](native-pages.md)).
- **A small gap** between the pier and the lower edge of the icon.

C-0001 section 7 binds the icon as well: nothing in it suggests Microsoft, Valve or Apple. So the window is one pane and never four.

## 2. The shapes

The icon is [AppIcon.icon](../../src/Paneport.iOS/AppIcon.icon/icon.json), a folder in the format of Apple's Icon Composer: `icon.json`, and one SVG file for each layer. The canvas is 1024 by 1024, with the origin at the top left. From front to back:

| Layer | What it is |
|---|---|
| `boards.svg` | Three boards that get narrower with the distance. The last one ends 40 above the lower edge |
| `glints.svg` | Two short lines of light on the water, one on each side of the pier. Without color, they are what says that this is water |
| `sea.svg` | The window below the horizon, which is at 552, with two holes |
| `sun.svg` | A circle with the radius 212 around 512, 486, cut at the horizon |
| `sky.svg` | The window above the horizon |

- **The posts are the two holes in the sea.** The ground shows through them, so they have its color in every look, also where iOS makes the ground of glass.
- **The window ends where the second board ends,** at 868. The ground between it and the third board reads as the window's lower frame.
- **The sky and the sun reach 2 below the horizon,** under the sea. Without that, a thin dark line shows between them.

## 3. The colors

| Part | Light | Dark |
|---|---|---|
| Ground | `#121212` | `#1E1E1E` |
| Sky | `#3E3E3E` | `#4C4C4C` |
| Sea | `#747474` | `#808080` |
| Boards | `#D4D4D4` | `#CCCCCC` |
| Sun and glints | `#FFFFFF` | `#F4F4F4` |

- **The colors stand in `icon.json`.** The shapes in the SVG files are white, and that white is not used.
- **The clear and the tinted look have no values of their own.** iOS makes them from the brightness of the parts, and the order of the parts stays: ground, sky, sea, boards, sun. A trial with an opacity of its own for each part gave nothing better, and the sea showed through the boards.
- **Every effect is off:** glass on each layer, and highlight, shadow, translucency and blur on each group. What iOS still draws is in section 5.

## 4. How it gets into the app

- `AppHead.props` names the icon with the property `AppIcon`. .NET for iOS takes in `.icon` folders below a project by itself and hands them to Xcode's `actool`. The project of the device test flavor adds the folder, so both flavors have the same icon.
- `actool` writes `Assets.car`, two flat pictures (`AppIcon60x60@2x.png`, and one for the iPad, which it makes although the app is for the iPhone only) and the entry `CFBundleIcons` of Info.plist. `Assets.car` has 3.3 MB, because it also holds ready pictures of each look.
- **Three checks of the `ios` job look at it.** `eng/mac/check-app.sh` wants the name in Info.plist and the layers for the light, the dark and the tinted look in `Assets.car`. `tools/CheckBundle.cs` wants `Assets.car`. `tools/GenerateNotices.cs` attributes these files to Paneport.

To change the icon, edit the files, or open the folder in Icon Composer, which comes with Xcode. Change the two drawings beside this document with it.

## 5. What was checked

**With Apple's own renderer.** `ictool`, which comes with Icon Composer in Xcode 27.1, drew the icon for iOS on a macOS runner on 2026-12-31 ([run 52955113668](https://github.com/recelilious/Paneport/actions/runs/52955113668)), and a small program measured the pictures:

- **The parts are flat.** In the light and the dark look, the window, the posts and the boards have their colors of section 3 with a difference of at most 3 of 255, and the ground, away from the outer edge, of at most 6. The mean of every part is its color, to within half a step.
- **The clear and the tinted look** keep the order of brightness, and each part above the ground is even. The ground is iOS's own there.
- **iOS adds a light edge** along the top and the bottom of the whole icon. At 180 pixels, about the size on the home screen, its first pixel has a brightness of 137 of 255 on the ground of 18, and the third 36. An icon with nothing on it gets exactly the same edge, so it does not come from our layers. The gap under the pier stays visible.

**On a home screen.** In the same run, an empty app with the icon went onto the home screen of a simulated iPhone 18 Pro with iOS 27.0:

- **The colors are right there too:** at 23 points inside the picture, the mean difference is 0.6 of 255.
- **A plain picture gets the same light edge.** A second app had the same drawing as one flat picture. From the outside in, the first three pixels at the top have 140, 76 and 38 of 255 with it, and 139, 76 and 39 with the layers. So the edge belongs to iOS.
- **In the dark appearance** this home screen kept the light look of the icon.

**Not checked yet:** the icon on a real phone, in the light, the dark, the clear and the tinted look. Nobody has searched for similar icons or trademarks with the picture.

## 6. Sources

- Apple, "Creating your app icon using Icon Composer": <https://developer.apple.com/documentation/xcode/creating-your-app-icon-using-icon-composer>.
- .NET for iOS, the pull request that added `.icon` folders: <https://github.com/dotnet/macios/pull/24722>.
- The names of the keys in `icon.json`, for which no description by Apple was found: files that Icon Composer wrote for other projects, such as [Tophat's](https://github.com/Shopify/tophat/blob/3a5a32d6fae46d82c05ec0c023dfb3d070fc665b/Tophat/AppIcon.icon/icon.json) and [Tropy's](https://github.com/tropy/tropy/blob/a819648882f0183f97e8734db3a85e819a51a8cd/res/darwin/tropy.icon/icon.json). They were read for the format only.
- `ictool` of Xcode 27.1, its own help text.

The drawing is ours. No other icon was copied or used as a template.
