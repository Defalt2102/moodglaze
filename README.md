# Moodglaze

*Pick a mood, and your desktop follows.*

Moodglaze lives in the system tray as a little arched window. Click the icon and a small
flyout rises from the corner, like Windows' own, on Mica glass, holding your moods as a
**grid of picture cards**. Pick one and
Windows takes on that mood: wallpaper, light or dark mode, accent colour and taskbar tint,
with Windows' transparency effects on so the taskbar and Start show the painting through frosted glass.
A tick and an outline in the mood's colour mark the mood you're in.
The flyout follows Windows' light or dark mode, so it changes along with the mood.
The very first time, the flyout opens by itself with three short slides (pick a mood,
make it yours, it waits in the tray); nothing changes until you pick a mood.

## Moods

Six to start with: **Rainy Window, Golden Hour, Forest Hush, Midnight Tea, Snowed In,
Slow Sunday**. The dashed *New mood* card at the end opens the mood maker:
a name, a few words about it, light or dark, a colour (or *+* for any colour), and a scene
for its card. Right-click one of your own moods to edit or delete it.

## Paintings

Every mood comes with a painting of its own place:

| Mood | The place | Painted in | When it's live |
|---|---|---|---|
| Rainy Window | a town seen through rain on the glass, a mug on the sill | watercolour | drops gather and run down the pane, lamps flicker, now and then lightning, steam off the mug |
| Golden Hour | patchwork fields at sundown | oils | clouds drift, light shafts breathe, dust motes, the grass sways, a flock goes over |
| Forest Hush | inside an old forest on a green-gold morning | light and mist (rendered in 3D) | the canopy sways, sunbeams shift through the mist, dust drifts, ferns stir |
| Midnight Tea | a moonlit lake below a sleeping village | gouache | stars twinkle, clouds pass the moon, the moon path and windows ripple, a shooting star |
| Snowed In | a cabin with one window lit, under the mountains | oils | snow falls at three depths, chimney smoke, a flickering window |
| Slow Sunday | a peach sky over the sea, a lighthouse and one small sail | watercolour | waves wash up the sand, the boat bobs, glitter on the water, gulls, the lighthouse blinks |

Each painting is painted on your PC, at your screen's own size, the first time a mood needs it,
and kept in `%AppData%\Moodglaze\painted`. That takes a few seconds. Moods of your own get the painting of the
place you chose for their stamp, tinted toward their colour.

### Live scenes

With *let the painting move* ticked (it is, to start with), the mood's painting comes alive
behind your desktop icons, drawn with three.js in a small WebView2 page, one scene on each screen.
The first time, Moodglaze paints the scene again as layers it can move (a minute or so per screen size).

- The still painting stays your real wallpaper underneath, so the lock screen and anything
  that reads the wallpaper still see it, and closing Moodglaze leaves the desktop looking the same.
- A scene rests (holds still, using almost nothing) while a window fills its screen,
  in full-screen games, while the PC is locked, and, if *Pause live scenes on battery*
  is on in Settings, while you're unplugged.
- A live mood doesn't turn its pictures over. Clicking one of your own pictures in the pile
  shows it and turns the live scene off for that mood.
- Live scenes need Microsoft Edge WebView2, which comes with Windows 10 and 11.

## Your pictures

Each mood has its own set of wallpapers. Click the dashed *+*, or just drop picture files
onto the window. Moodglaze copies them into `%AppData%\Moodglaze\pictures\<mood>`, so
moving the originals later does no harm.

- Click a picture to show it right away.
- Choose how often the pictures change: every **15 min · hour · day · never**.
- The **×** on a picture sends it to the Recycle Bin. Nothing is ever deleted outright.
- Turn off *Include Moodglaze's own picture* to keep a mood to your pictures alone.
- A mood with no pictures at all uses a plain wash of its own colour.

## Settings (the gear)

- Choose which parts of Windows a mood may change: wallpaper, light/dark mode,
  accent colour, taskbar tint.
- *Start with Windows* starts Moodglaze quietly when you log in.
- *Pause live scenes on battery* (on to start with).
- **My usual look** (at the bottom of the moods page) puts everything back as it was before
  your first mood: wallpaper, colours and light/dark mode.

## Installing

Download **Moodglaze-win-Setup.exe** from the latest
[release](https://github.com/Defalt2102/moodglaze/releases/latest) and run it.
It installs Moodglaze for your user only, so no admin rights are needed. It also installs
the .NET 8 Desktop Runtime if it's missing, and adds a Start-menu entry.

Installed copies **update themselves**. Moodglaze checks GitHub shortly after it starts and
again every 12 hours, and downloads new versions quietly in the background. A note on the
flyout then says the new version is ready: click *Restart* to install it. If you
just quit instead, it installs on its own.

Uninstalling (Settings → Apps) puts your original wallpaper and colours back.

Coming from **Windowsill**, the old name? The first start of Moodglaze moves your moods,
pictures and the *wake up with Windows* setting over. Quit Windowsill before installing.

Moodglaze isn't code-signed yet, so Windows SmartScreen may warn you on first install:
*More info → Run anyway*.

## Releasing a new version

Change the number in `version.txt` (for example to `1.2.0`) and push it to `main`. GitHub
Actions builds the installer, publishes the release, and every installed copy picks it up.
You can also start a release by hand: **Actions → release → Run workflow**.

## Building locally

```
dotnet build src/Moodglaze/Moodglaze.csproj -c Release
```

This needs the .NET 8 SDK. On Windows, you can just open `src/Moodglaze/Moodglaze.csproj`
in Visual Studio or Rider.

## Layout

| Path | What's there |
|---|---|
| `src/Moodglaze/Core/ThemeApplier.cs` | Registry and Win32 calls for wallpaper, accent, light/dark mode, and the snapshot/restore |
| `src/Moodglaze/Core/Updater.cs` | Checks for, downloads and installs new releases (Velopack + GitHub Releases) |
| `src/Moodglaze/Core/MoodEngine.cs` | Applies moods and rotates wallpapers; *wake up with Windows* |
| `src/Moodglaze/Core/PictureStore.cs` | Each mood's picture folder |
| `src/Moodglaze/Core/PaintedArt.cs` | Paints, caches and tidies each mood's wallpapers and stamp miniatures |
| `src/Moodglaze/Core/PaintedArt.Live.cs` | Paints each mood's live layers per screen size, and copies the live page next to them |
| `src/Moodglaze/Core/LiveDesktop.cs`, `DesktopLayer.cs` | The live scene host: a WebView2 page per screen behind the icons, and when it rests |
| `src/Moodglaze/Live/` | The live page: `runtime.js` (three.js set-up), `scenes.js` (one animation per mood), `glsl.js`, and three.js itself (MIT) |
| `src/Moodglaze.Art/LiveScene.cs` | Exports a scene as layers: the still plate, moving sprites, masks and `scene.json` |
| `src/Moodglaze.Art/` | The painting engine (no WPF): canvas, masks, watercolour, gouache, cut paper, and the six scenes |
| `src/Moodglaze/Art/StampPainter.cs` | The quick stamp vignettes shown until a stamp's painting is ready |
| `tools/ArtPreview/` | Renders the scenes to PNG files, to look at them without Windows; add `live` as a sixth argument to export live layers you can open with `src/Moodglaze/Live/index.html?layers=…` |
| `src/Moodglaze/UI/Theme.xaml`, `Theme.cs` | The look: Windows 11 light/dark palettes, Mica, toggles, segmented choices, mood cards |
| `src/Moodglaze/UI/MoodWindow.xaml` | The tray flyout: moods, settings and the mood maker |

## Fonts

Fonts are bundled under the SIL Open Font License (see `src/Moodglaze/Fonts/`):
*Sill Hand* is an instance of Caveat, and *Sill Serif / Sill Display* are instances of Fraunces.
They were renamed because they're modified instances, as the OFL asks.
