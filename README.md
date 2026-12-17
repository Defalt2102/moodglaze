# Moodglaze

*Pick a mood, and your desktop follows.*

Moodglaze lives in the system tray as a little arched window. Click the icon and a sheet
of paper slides up from the corner, holding your moods as **postage stamps**. Pick one and
Windows takes on that mood: wallpaper, light or dark mode, accent colour and taskbar tint.
A small inked postmark marks the mood you're in.

## Moods

Six to start with: **Rainy Window, Golden Hour, Forest Hush, Midnight Tea, Snowed In,
Slow Sunday**. The dashed stamp at the end, *a mood of your own*, opens the mood maker:
a name, a few words about it, bright or dim, a colour (or *…* for any colour), and a little
picture for its stamp. Right-click one of your own stamps to tweak it or let it go.

## Your pictures

Each mood has its own pile of wallpapers. Click *tuck one in*, or just drop picture files
onto the window. Moodglaze copies them into `%AppData%\Moodglaze\pictures\<mood>`, so
moving the originals later does no harm.

- Click a picture in the pile to show it right away.
- Choose how often the pictures change: every **15 min · hour · day · never**.
- The **×** on a picture sends it to the Recycle Bin. Nothing is ever deleted outright.
- A mood with no pictures yet uses a plain wash of its own colour.

## Little settings

- Choose which parts of Windows a mood may change: wallpaper, light/dark mode,
  accent colour, taskbar tint.
- *wake up with Windows* starts Moodglaze quietly when you log in.
- **back to my usual look** puts everything back as it was before your first mood:
  wallpaper, colours and light/dark mode.

## Installing

Download **Moodglaze-win-Setup.exe** from the latest
[release](https://github.com/Defalt2102/moodglaze/releases/latest) and run it.
It installs Moodglaze for your user only, so no admin rights are needed. It also installs
the .NET 8 Desktop Runtime if it's missing, and adds a Start-menu entry.

Installed copies **update themselves**. Moodglaze checks GitHub shortly after it starts and
again every 12 hours, and downloads new versions quietly in the background. A note on the
mood sheet then says a fresher version is ready: click *tuck it in* to install it. If you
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
| `src/Moodglaze/Art/StampPainter.cs` | Procedural landscapes painted on the stamps |
| `src/Moodglaze/UI/Paper.xaml` | The look: paper, ink, hand-drawn checkboxes, circled choices, perforated stamps |
| `src/Moodglaze/UI/MoodWindow.xaml` | The tray sheet and the mood maker |

## Fonts

Fonts are bundled under the SIL Open Font License (see `src/Moodglaze/Fonts/`):
*Sill Hand* is an instance of Caveat, and *Sill Serif / Sill Display* are instances of Fraunces.
They were renamed because they're modified instances, as the OFL asks.
