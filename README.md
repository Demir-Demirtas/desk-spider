# Desk Spider 🕷️

![The twelve Desk Spider species, and the colours they come in](assets/hero.png)

A realistic little spider that lives on your Windows screen, seen from above as if it
were really sitting on the glass. It wanders around in short bursts like a real spider,
bolts when the mouse rushes at it or the screen suddenly changes, stalks flies and sometimes your
cursor, and when you leave it alone for a while it builds a real orb web in a corner and rests in it.

It's a single small `.exe` with nothing to install, and it is built to stay light: one
small native window per spider, no browser engine, and it only redraws while something
is actually moving. It hides itself while you play games or watch full-screen video.

## Download & run

1. Grab `DeskSpider.exe` from the [Releases](../../releases) page (or build it, see below).
2. Double-click it. Your spider crawls in from the edge of the screen.
3. The control panel opens with it. Closing the panel keeps the spider; click the tray icon or open
   `DeskSpider.exe` again to bring it back.

![The control panel](assets/panel.png)

Works on Windows 10 and 11 (uses .NET Framework 4.8, which is already part of Windows).
Because the exe isn't code-signed, Windows SmartScreen may warn the first time:
click **More info → Run anyway**.

## What it does

* **Moves like a real spider**: long still pauses, quick bursts, feet that stay planted
  on the screen while the body moves, and a soft shadow on the glass.
* **Gets scared**: rush at it with the mouse, poke it, switch/maximise a window, or change a lot of
  the picture close to it, and it bolts away. A slow cursor doesn't bother it.
* **Hunts your cursor**: now and then it stalks a slow cursor, pounces, holds on for a moment and backs
  off. Clicks pass through it while it does, and it never moves the real cursor.
* **Stays off the taskbar.**
* **Builds webs**: left alone for a minute (configurable), it walks to a corner and
  spins a real orb web: frame, radii, hub, then the sticky spiral from the outside in.
  It takes about a minute and a half. Then it rests head-down in the middle.
* **Hunts**: pick **Release a fly**. Flies buzz around and land now and then; the spider
  stalks a landed fly and lunges. Flies that hit a web get stuck and the spider comes to eat.
* **Pick it up**: drag it with the mouse and its legs flail; let go and it runs.
* **Twelve species**, from everyday ones to eccentric ones: a peacock spider with a striped fan, a mirror
  spider with silver plates, a spiny orb-weaver, a happy-face spider, a sapphire tarantula, a daddy long-legs
  on stilts and a crab spider with its legs held out sideways.
* **A whole family**: up to 6 spiders at once, each with its own name, species, colour and size.

### Control panel

Every spider gets its own tab in the panel; **+** adds another one (up to 6). Right-clicking a spider
opens a menu with the same choices for that spider.

* **Species**: House spider, Black widow, Jumping spider, Garden spider, Tarantula, Peacock spider,
  Mirror spider, Spiny orb-weaver, Happy-face spider, Sapphire tarantula, Daddy long-legs, Crab spider
* **Colour**: Natural, Gold, Ruby, Emerald, Ocean, Violet, Albino, Shadow
* **Size**: Tiny, Small, Medium, Large, Huge
* **Rename**, **Release a fly**, **Spin a web**, **Rest**, **Send away**

The **Settings** tab holds what goes for all of them:

* **Build a web when left alone for** 1 / 3 / 5 / 10 minutes, or never
* **Break reminders**, **Hide during full-screen apps**, **Start with Windows**
* **Add a spider**, **Clear webs**, **Hide spiders**, **Quit**

Settings are kept in `%AppData%\DeskSpider\settings.ini`.

## Building from source

You need the [.NET SDK](https://dot.net) (6 or newer, on Windows, macOS or Linux):

```
dotnet build DeskSpider.csproj -c Release
```

The exe ends up in `bin\Release\net48\DeskSpider.exe`. On Windows you can also just run
`build.bat`. Every push to GitHub builds the exe automatically (see the Actions tab), and
pushing a tag like `v1.0.0` attaches it to a release.

## How it works

* **Drawing**: the spider is drawn with code, not sprites (`src/Renderer.cs`), seen from above.
  A species is just a handful of colours and proportions (`src/Theme.cs`), so adding species and
  colours costs no memory to speak of.
  Each leg is a two-segment chain. Feet are planted in screen space and step in an
  alternating tetrapod gait when they fall too far behind, like a real spider's.
* **Transparency**: every spider, web and fly is a borderless layered window updated with
  `UpdateLayeredWindow` (`src/LayeredWindow.cs`). Transparent pixels let clicks through.
* **Noticing changes**: `src/ScreenWatcher.cs` compares about 700 pixels around the spider roughly three times
  a second. They stay in memory only and are overwritten by the next look.
* **Brain**: a small state machine (`src/Spider.cs`): idle, wander, flee, hunt, hunt the cursor, eat, spin, rest.
* **Webs**: `src/Extras.cs` builds an orb web as a list of strokes in the order a real
  orb weaver lays them; the spider walks along whichever stroke is being laid.
* **Control panel**: `src/ControlPanel.cs` is one hand-drawn window with a tab per spider. It only exists while it is open.
* **Icon**: drawn by the same renderer: `DeskSpider.exe --make-icon assets\spider.ico`.

## License

MIT, see [LICENSE](LICENSE).
