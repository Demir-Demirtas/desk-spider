# Desk Spider 🕷️

![The fifteen Desk Spider species, and what happens when one gets too hungry](assets/hero.png)

A realistic little spider that lives on your Windows screen, seen from above as if it
were really sitting on the glass. It wanders around in short bursts like a real spider,
bolts when the mouse rushes at it or the screen suddenly changes, stalks its prey and sometimes your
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
* **Hunts**: release a fly (feeds 45%), a moth (60%) or a cricket (80%), or pick **Surprise**, which now and then
  brings a golden fly (100%, and full energy). The spider stalks what has landed and lunges.
* **Wraps its prey**: whatever gets stuck in its web is wrapped in silk, tied down and eaten when the spider gets
  hungry (below 60%). If a cricket, a moth or a dead spider is too much for one meal, it wraps the rest, drags it to
  its web and hangs it up there; without a web it builds one first. A web holds six of these. **Clear webs** removes
  them too, and they are gone when you quit.

![The four kinds of prey, and a spider wrapping a cricket in its web](assets/prey.png)

* **Pick it up**: drag it with the mouse and its legs flail; let go and it runs.
* **Gets hungry**: at 0% it crawls to its web, or to a corner if it has none, and stays there until you
  release prey for it.
* **Violence mode** (off until you turn it on): you get a warning when a spider drops to 15%. Below 10% its eyes
  turn red and it attacks everything: prey, your cursor and any spider that isn't a stronger species. The other
  one fights back, and the stronger species usually wins. The winner tears the loser apart and eats as much as it
  is hungry for. Poke either of them to break up a fight. **A spider that loses is gone for good.**
* **A broom**: click the remains of a spider, or pick **Sweep up remains**, and sweep over them with the mouse.
* **Fifteen species**, each with its own strength: everyday ones, furry tarantulas and a fluffy jumping spider with
  hairs you can see, a peacock spider with a striped fan, a happy-face spider, a daddy long-legs on stilts, a crab
  spider with its legs held out sideways, and one built out of cubes.
* **A whole family**: up to 6 spiders at once, each with its own name, species, colour and size.

### Control panel

Every spider gets its own tab in the panel; **+** adds another one (up to 6). Right-clicking a spider
opens a menu with the same choices for that spider.

* **Species** (strength out of 10): House spider 4, Black widow 8, Jumping spider 6, Garden spider 5, Tarantula 9,
  Peacock spider 3, Happy-face spider 2, Sapphire tarantula 9, Daddy long-legs 1, Crab spider 6, Curly tarantula 8,
  Red-knee tarantula 10, Pink-toe tarantula 7, Fluffy jumper 5, Voxel spider 7
* **Colour**: Natural, Gold, Ruby, Emerald, Ocean, Violet, Albino, Shadow
* **Size**: Tiny, Small, Medium, Large, Huge
* **Rename**, **Release prey**, **Spin a web**, **Rest**, **Send away**

The **Settings** tab holds what goes for all of them:

* **Build a web when left alone for** 1 / 3 / 5 / 10 minutes, or never
* **Break reminders**, **Hide during full-screen apps**, **Start with Windows**, **Violence mode**
* **Add a spider**, **Clear webs**, **Sweep up remains**, **Hide spiders**, **Quit**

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
* **Transparency**: every spider, web and piece of prey is a borderless layered window updated with
  `UpdateLayeredWindow` (`src/LayeredWindow.cs`). Transparent pixels let clicks through.
* **Noticing changes**: `src/ScreenWatcher.cs` compares about 700 pixels around the spider roughly three times
  a second. They stay in memory only and are overwritten by the next look.
* **Brain**: a small state machine (`src/Spider.cs`): idle, wander, flee, hunt, hunt the cursor, eat, wrap, haul, spin, rest, starve, attack, defend.
* **Fights**: `src/Fight.cs` runs a fight in rounds; the remains and the broom are in `src/Remains.cs`.
* **Prey**: `src/Prey.cs` moves it, `src/Bundle.cs` is anything wrapped in silk, `src/PreyRenderer.cs` draws both.
* **Webs**: `src/Extras.cs` builds an orb web as a list of strokes in the order a real
  orb weaver lays them; the spider walks along whichever stroke is being laid.
* **Control panel**: `src/ControlPanel.cs` is one hand-drawn window with a tab per spider. It only exists while it is open.
* **Icon**: drawn by the same renderer: `DeskSpider.exe --make-icon assets\spider.ico`.

## License

MIT, see [LICENSE](LICENSE).
