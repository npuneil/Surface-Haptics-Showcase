# Surface Haptics Showcase

A native Windows app (WinUI 3) that shows what haptics can do on a Surface touchpad. Scratch two records and feel the groove, crack a
safe by feel, brush fabric before you buy, feel where an AI flagged a finding on a CT, feel the risk limits on an order ticket, and
feel machines line up and bump on a factory floor. It follows the haptic conventions of Microsoft's
[Sensory Studio](https://github.com/Windows-Design-Research/SensoryStudio) sample ([how](docs/BASELINE.md)), and everything runs on
the PC.

We scored 25 consumer and 25 commercial use cases for haptics ([the lists](docs/USE-CASES.md)) and built the top three of each as
working prototypes:

| Prototype | Segment | Rank (score of 25) | What it shows | Waveforms |
|---|---|---|---|---|
| **DJ Scratch** | Consumer | 1 (24) | Two decks, two tracks: feel the groove, the drum hits and the cue mark as you scratch | Hover, Align, Step, Collide, Grow, Press, Release |
| **Safe Cracker** | Consumer | 2 (23) | Find the combination by feel: the tumbler catches on one number | Step, Align, Grow, Success, Error |
| **Feel the Fabric** | Consumer | 3 (22) | Brush six fabrics before you buy: corduroy, denim, cable knit, leather, velvet, silk | Step, Hover, Collide, Success |
| **Feel the Finding** | Commercial | 1 (23) | Scroll a CT stack and feel where the AI flagged a nodule | Step, Grow, Align, Collide, Success |
| **Trading Desk** | Commercial | 2 (22) | Risk limits you can feel on the order ticket and levels you can feel on the chart | Hover, Align, Grow, Step, Collide, Success, Error |
| **Precision Layout** | Commercial | 3 (22) | Place machines on a factory floor: guides, collisions and clearances by feel | Grow, Align, Collide, Hover, Step, Success, Error |

Presenting it? Start with the [demo script](docs/DEMO-SCRIPT.md). Setting up a PC? See [Quick start](#quick-start).

![DJ Scratch: two decks, each with its own track, the mixer, and the "What you feel" card](docs/screenshots/dj.png)

| | |
|---|---|
| ![Safe Cracker](docs/screenshots/safe.png) | ![Feel the Fabric](docs/screenshots/fabric.png) |
| ![Feel the Finding](docs/screenshots/radiology.png) | ![Trading Desk](docs/screenshots/trading.png) |
| ![Precision Layout](docs/screenshots/layout.png) | ![Top 25 use cases](docs/screenshots/usecases.png) |

The app also has a Home page, the ranked lists (*Top 25 use cases*), a *Haptics lab* where you feel each waveform on its own, and
an About page with the five principles and the credits.

## The use cases

Each use case is scored 1 to 5 on four axes: **Score = 2 × Value + Wow + Ready + Reach**, out of 25. Value counts twice because a
haptic that doesn't change the outcome is a gimmick, however good it feels. Ready means it can be built today on Surface with the
Windows haptics APIs and no custom hardware.

| # | Consumer | Score | Commercial | Score |
|---:|---|:-:|---|:-:|
| 1 | DJ scratch deck | 24 | Medical imaging: feel the finding | 23 |
| 2 | Mechanism puzzles: crack the safe | 23 | Trading: risk you can feel | 22 |
| 3 | Feel the fabric before you buy | 22 | CAD and factory layout | 22 |
| 4 | Eyes-free navigation | 20 | EHR medication dosing | 21 |
| 5 | Creator editing: snap to guides | 20 | Video and broadcast timelines | 21 |
| 6 | Pen on paper | 20 | Industrial HMI setpoints | 20 |

All 50 are in [USE-CASES.md](docs/USE-CASES.md), each with the moment it's for, what you feel, why it matters and the devices it
suits.

## How the haptics work

- **Windows' own waveforms.** Every pulse is one of the waveforms Windows plays through `InputHapticsManager`. Hover, Collide,
  Align, Step and Grow are the five every haptic touchpad and mouse must play. Press, Release, Success and Error are optional, so
  each is sent with one of those five as its fallback. No prototype uses Click:
  [Windows' implementation guide](https://learn.microsoft.com/windows-hardware/design/component-guidelines/input-haptics-implementation-guide)
  forbids it on touchpads, where it would be mistaken for the touchpad's own click. Windows sends each pulse to the touchpad, pen
  or mouse that most recently gave input, and the Haptics lab lists the waveforms that device says it plays.
- **A pulse means something you did.** Pulses follow your hand: nothing pulses while the record just spins.
- **One bus for every pulse.** It applies the Haptics switch and the Strength slider. When one input could fire several pulses, it
  sends only the most important. It also spaces them out: textures and detents at least 16 ms apart, 24 ms of quiet after an
  event, and a cooldown for each event of 20 to 300 ms.
- **The pulse monitor** along the bottom draws every pulse as it fires, with its waveform and the source that asked for it,
  including the ones muted or held back. The room sees the rhythm you feel.
- **Each prototype's "What you feel" card** comes from one table in the code, and each row names the sources it covers. The docs
  are generated from that table. The tests fail if a page pulses something its card doesn't explain, or if the card claims a pulse
  the page never sends.

The vocabulary, timing rules, strength curve and every prototype's card are in [HAPTIC-LANGUAGE.md](docs/HAPTIC-LANGUAGE.md),
generated from the code that enforces them.

## Requirements

- **Windows 11 on an Arm64 PC.** Haptics need version 24H2 (build 26100) or later.
- **A haptic device:** a Surface Laptop Ultra or Surface Laptop 8 touchpad, a Surface Slim Pen 2, or a haptic mouse such as the
  Logitech MX Master 4 or Surface Mouse 2nd Edition. We've tested only the Surface Laptop Ultra's touchpad (see
  [What we've verified](#what-weve-verified)).
- **Without one,** the app still runs. Each pulse is shown on the monitor rather than felt.

## Packages

The [Releases](https://github.com/npuneil/Surface-Haptics-Showcase/releases) page has `SurfaceHapticsShowcase-win-arm64.zip`
(64 MB). It's a self-contained folder that includes .NET 10 and the Windows App SDK, so there's no installer and no admin rights
needed. It holds the app (`SurfaceHapticsShowcase.exe`) and `Install-Shortcut.cmd`.

## Quick start

1. **Unblock and extract.** Right-click the zip, select Properties, tick Unblock, then select OK. The app isn't code-signed yet.
   Extract to a local folder such as `C:\Demos`, not a OneDrive-synced Desktop or Documents folder.
2. **Run `Install-Shortcut.cmd`** to add the app to Start and the desktop. The icon is a vinyl record with haptic ripples on
   indigo, so you can tell it apart on the desktop and the taskbar.
3. **Turn the touchpad's haptics on, and the intensity up,** in Settings > Bluetooth & devices > Touchpad.
4. **Check the PC** (optional). In PowerShell, in the app's folder:

   ```powershell
   (Start-Process .\SurfaceHapticsShowcase.exe '--self-test' -NoNewWindow -Wait -PassThru).ExitCode
   ```

   0 means all 12 required checks passed: the waveform IDs, the two DJ tracks, the audio, the CT volume, the trading session, the
   factory hall, the use-case catalog and how long each asset takes to generate. It also notes whether Windows found a haptic device.
5. **Open the app** and follow the [demo script](docs/DEMO-SCRIPT.md). Keep a finger on the touchpad: Windows sends pulses only
   to a device with recent input.

## Build from source

You need Windows 11 on Arm64 and the .NET 10 SDK. NuGet restores the Windows App SDK. `NuGet.config` uses nuget.org's v2 feed
because some corporate networks fail the TLS handshake with the v3 one. Close the app before you build it.

```powershell
# The app (Debug) and the unit tests. The tests fail if the generated docs are out of date; --write-docs regenerates them.
dotnet build src\HapticsShowcase\HapticsShowcase.csproj
dotnet run --project tests\HapticsShowcase.Tests
dotnet run --project tests\HapticsShowcase.Tests -- --write-docs

# The app is a Windows app, so use Start-Process to wait for it and read its exit code.
$exe = 'src\HapticsShowcase\bin\Debug\net10.0-windows10.0.26100.0\win-arm64\SurfaceHapticsShowcase.exe'
(Start-Process $exe '--self-test' -NoNewWindow -Wait -PassThru).ExitCode
(Start-Process $exe '--smoke', '--smoke-pages', 'dj,safe' -Wait -PassThru).ExitCode

# Everything: the unit tests, the self-test, and the UI smoke at 1440x900, at 1100x700 and as a PC with no haptic device
powershell -NoProfile -ExecutionPolicy Bypass -File tests\Native-Smoke.ps1

# The package, tested, with its zip and shortcuts, in dist\
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Build-Package.ps1 -Zip -Shortcut

# Refresh docs\screenshots from a smoke run of the package
powershell -NoProfile -ExecutionPolicy Bypass -File tools\Update-Screenshots.ps1 -Exe dist\SurfaceHapticsShowcase-win-arm64\SurfaceHapticsShowcase.exe
```

The scripts look for a .NET 10 SDK on the PATH and in the usual places. `-Dotnet <path to dotnet.exe>`, or the
`HAPTICS_SHOWCASE_DOTNET` environment variable, points them at another.

| Script | What it does | Options |
|---|---|---|
| `tests\Native-Smoke.ps1` | The unit tests, the self-test, then the UI smoke at two window sizes and with no device (about 6 minutes). Reports go to `.runtime\` | `-Quick` (the default size only, about 2 minutes), `-Screenshots`, `-Exe` (test a published exe; skips the unit tests), `-NoBuild`, `-Configuration Release`, `-TimeoutSeconds` |
| `tools\Build-Package.ps1` | Runs the unit tests, publishes a self-contained Release build to `dist\SurfaceHapticsShowcase-<runtime>\`, then runs that package's self-test and a short smoke (Home, DJ Scratch, Haptics lab and About) | `-Zip`, `-Shortcut`, `-Runtime win-arm64` or `win-x64` (by default, this PC's), `-SkipTests` |
| `tools\Update-Screenshots.ps1` | Runs the smoke at 1440x900 with screenshots, then saves half-size copies in `docs\screenshots\`. Fails if the smoke fails | `-Exe`, `-Pages` |
| `tools\Install-Shortcut.ps1` | Adds a Start menu shortcut with the app's icon and identity | `-Exe`, `-Desktop`, `-Launch` |
| `tools\Render-Icons.ps1` | Redraws `Assets\AppIcon.ico` at every size Windows uses | `-Preview <png>` |

Don't run two smokes at once.

## Command line

| Option | What it does | Exit codes |
|---|---|---|
| `--self-test` | Headless: probes the haptics API and device, synthesizes both DJ tracks, renders the audio muted, builds the CT volume, the trading session and the hall, and times each one | 0 passed, 1 a required check failed |
| `--smoke` | Opens the window without taking focus, then drives every page through UI Automation and the pages' own handlers, with no injected input. It checks what each prototype pulsed, the layout, the render and frame budgets and the audio, then exits | 0 passed, 1 a check failed or the window was closed during the run |
| `--smoke-pages TAGS` | With `--smoke`: only these pages, comma-separated (for example `dj,safe`) | |
| `--screenshots DIR` | With `--smoke`: also saves each page as PNG | |
| `--report FILE` | With `--smoke` or `--self-test`: writes the JSON report there, rather than to `reports\smoke.json` or `reports\self-test.json` in the app's data folder | |
| `--simulate-no-device` | Acts as if no haptic device is connected: pulses are shown, not felt | |
| `--page TAG` | Opens on a page: `home`, `dj`, `safe`, `fabric`, `radiology`, `trading`, `layout`, `usecases`, `lab` or `about` | |
| `--windowed`, `--width DIP --height DIP` | Opens in a window rather than maximized. A size, from 320 to 8000, implies `--windowed` | |
| `--help` | Lists the options | 0 |

A problem with the options exits with code 2.

## What we've verified

The 1.1.0 package, on our Surface Laptop Ultra (Arm64, haptic touchpad) with Windows 11 Insider Preview build 28110, on
November 17, 2026:

| Test | Result |
|---|---|
| Unit tests: the bus's timing and priority rules, the strength curve, the waveform fallbacks, each scenario model, both tracks, the catalog and the cards, and the generated docs | 64 of 64 passed |
| Self-test | 12 of 12 required checks passed |
| UI smoke (`tests\Native-Smoke.ps1 -Exe <the package> -Screenshots`) at 1440 × 900 | 245 of 245 checks passed, in 106.5 s |
| UI smoke at 1100 × 700 | 245 of 245, in 110.2 s |
| UI smoke as a PC with no haptic device (`--simulate-no-device`) | 246 of 246, in 108.6 s: 835 pulses shown and no calls to the device |
| `Build-Package.ps1`: the package's own self-test and short smoke | 12 of 12, and 89 of 89 checks |

Each full smoke run visits all ten pages and checks, among other things:

- **Every prototype's card against what its page does.** The smoke records the waveform and source of each pulse a page
  requests. Each card's rows must explain every one of them, every waveform a card lists must be sent, and every waveform and
  source a row names must be requested. All 51 pairs the six cards name were requested, and nothing else.
- **Each prototype's key controls laid out and unclipped**, at both window sizes.
- **Render budgets.** A CT slice through its window: 95% of renders within 8 ms. Velvet's trail: 95% of frames within 8 ms. The
  whole fabric swatch: every redraw within 150 ms. The per-frame budgets judge the 95th percentile, because another app on a
  shared PC can slow any one frame. Each report still shows the slowest.
- **The app's work in each frame** averaging under 4 ms; audio rendering with no errors; and no unhandled exceptions.

**The card check finds real gaps.** When we tightened it from waveforms to waveform-and-source pairs, it found three rows that
didn't mention a pulse the page sent: the DJ deck's crossfader, Precision Layout's Collide when a turn is refused, and cable
knit's Hover between its cables. All three cards now cover them. Removing two of those sources from the cards again makes a unit
test fail and name both.

What that doesn't cover yet:

- **The feel.** No automated test can feel a pulse. Windows plays a pulse only on a device with recent real input, and the smoke
  injects none, so Windows refused all 833 haptic calls the 1440 × 900 run made. The tests prove what the app asks for and when.
  How it feels needs a person, a haptic device and the [demo script](docs/DEMO-SCRIPT.md).
- **Other devices.** Only the Surface Laptop Ultra's touchpad: not yet a Surface Laptop 8, a Surface Slim Pen 2 or a haptic mouse.
- **x64.** `Build-Package.ps1 -Runtime win-x64` is there for Intel and AMD PCs, but we haven't built or run that package.
- **Other Windows builds.** Only Insider build 28110: not yet a 24H2 or 25H2 release build, or a Windows 11 too old for the haptics
  API. `--simulate-no-device` tests the path for a PC with no haptic device, but not that one.
- **Accessibility.** The smoke reaches every control through UI Automation, but nobody has reviewed the app with Narrator yet.

## Measured on our test PC

From the three smoke runs above (the ranges cover all three). The app measures the same things on any PC: run
`tests\Native-Smoke.ps1 -Exe <the app>` and read the reports.

| What | Measured |
|---|---|
| The app's work in each UI frame, over about 6,400 frames a run | 0.227 to 0.270 ms on average; the slowest 3.3 to 5.0 ms |
| A CT slice through its window, 163 renders a run | 0.25 to 0.32 ms on average; 95% within 0.57 ms; the slowest 0.93 to 1.40 ms |
| Generating all 120 CT slices, off the UI thread | 22 to 29 ms |
| The whole fabric swatch (1280 × 880 px), 6 redraws a run | 21 to 28 ms on average; the slowest 84 to 100 ms |
| Velvet's trail, 159 frames a run | 0.2 to 0.4 ms on average; 95% within 0.8 ms; the slowest 0.5 to 1.1 ms |
| Audio | 48 kHz in 10 ms quanta, with no errors |
| Synthesizing each deck's 30.6-second track in the self-test, from a cold start | 55 ms (Brass Tacks) and 40 ms (Neon Hit) |
| The slowest asset to generate in the self-test, from a cold start | 76 ms (budget 2,000 ms) |

## Where things live

| What | Where |
|---|---|
| The app's logs (`logs\showcase-<date>.log`, with any unhandled error) and test reports (`reports\`) | `%LOCALAPPDATA%\SurfaceHapticsShowcase` |
| Reports and screenshots from the test scripts | `.runtime\` in the repo |
| The package and its zip | `dist\` in the repo |

The app's own code makes no network calls (the About page's link to Sensory Studio opens in your browser). It sends no telemetry,
and it needs no account.

## Repo layout

```
src\HapticsShowcase.Core     The haptic bus and waveforms, sound synthesis, the six scenario models, the use-case catalog and the
                             cards (no Windows dependency, so it's unit-tested on its own)
src\HapticsShowcase          The app (SurfaceHapticsShowcase.exe): WinUI 3, unpackaged and self-contained. Pages, the pulse
                             monitor, Windows haptics and audio, the self-test and the smoke
tests\HapticsShowcase.Tests  Unit tests (a console runner) and the docs generator (--write-docs)
tests\Native-Smoke.ps1       Every test, end to end
tools\                       Build-Package, Update-Screenshots, Install-Shortcut, Render-Icons and their shared helpers
docs\                        BASELINE.md, DEMO-SCRIPT.md, USE-CASES.md and HAPTIC-LANGUAGE.md (both generated), screenshots
```

## Fine print

- [Sensory Studio](https://github.com/Windows-Design-Research/SensoryStudio) is Microsoft's exploratory haptics sample. Its license
  is pending, so this repo copies none of its code or assets. It follows Sensory Studio's conventions and credits it here, in
  [BASELINE.md](docs/BASELINE.md) and on the app's About page.
- All the data is synthetic. The CT volume is built from simple shapes: it isn't patient data, and it isn't for clinical use.
  CTSO and its trading session are fictional: not market data, and not advice. The factory hall is fictional, and its sizes and
  clearances are illustrative. The products and prices in *Feel the Fabric* are made up.
- Every sound is synthesized in the app at 48 kHz, with no samples. The DJ decks' two original 30.6-second tracks, both at
  94.1 BPM in D minor, are composed in code: *Brass Tacks* (boom bap: a brass stab, swung drums, Rhodes and upright bass) and
  *Neon Hit* (electro funk: an orchestra stab, an 808 kit, synth bass and a string pad).
- The app icon is an original drawing.
- We present Surface Laptop Ultra as a Builder PC. If asked about Copilot+, answer accurately and confirm on the SKU.
