# The baseline: Sensory Studio

[Sensory Studio](https://github.com/Windows-Design-Research/SensoryStudio) is Microsoft's exploratory haptics sample, from the
Human Centered Design team in Windows & Devices. It grew out of inclusive design research and conversations with neurodivergent
people: digital fidgeting, layered with tactile feedback.

- **Zen Garden:** rake virtual sand and move stones.
- **Power Orb:** a floating particle orb you glide over, press and squeeze.

It runs on the Logitech MX Master 4, Surface Mouse 2nd Edition and other devices that support advanced haptics on Windows.
Microsoft Design's supported-hardware list (November 2026) also includes Surface Laptop Ultra's touchpad and Surface Slim Pen 2.

## How this showcase uses it

Sensory Studio's license is pending: no open-source license has been granted yet. So this showcase:

- **copies none of its code or assets;**
- **credits and links to it**, here and on the app's About page;
- **re-implements its haptic conventions from scratch**, checked against its haptic service, in this repo's own code.

Sensory Studio is a set of calm, open-ended experiences. This showcase uses the same platform and conventions for a different job:
six task prototypes, each chosen from a ranked list of use cases ([USE-CASES.md](USE-CASES.md)), where feeling something changes
the outcome.

## Followed from Sensory Studio

| Convention | Where it lives here |
|---|---|
| Raw waveform IDs (the HID usage IDs behind `KnownSimpleHapticsControllerWaveforms`) | `Haptics/Waveform.cs`, `Platform/InputHapticsOutput.cs` |
| Haptics only when the API is present, supported, and a haptic device is connected | `InputHapticsOutput` constructor |
| Intensity = (35% + 65% × the Strength slider) × the request, so the slider's low end is still felt | `HapticBus.Scale`, `HapticBus.StrengthFloor` |
| Intensity only where the controller supports it; full strength sent plain; a refused scaled send retried without intensity | `InputHapticsOutput.Send` |
| A bounded warm-up: a Stop every 100 ms until the device answers, at most 20 tries (`InputHapticsOutput.WarmUpLimit`). An unbounded one would keep cancelling real feedback | `InputHapticsOutput.WarmUp` |
| A failed call turns haptics off for the session rather than throwing into input handling | `InputHapticsOutput.Play` |
| No controller pinned: each pulse goes to the device that most recently gave input (touchpad, pen or mouse) | `InputHapticsManager.GetForCurrentThread`, called on the UI thread |
| Its vocabulary, less Click: Hover, Collide, Align, Step, Grow, Success and Error, with Success and Error optional | `Waveforms.Language` |

`src/HapticsShowcase.Core` paths are relative to that folder; `Platform/`, `Testing/` and `Views/` are in `src/HapticsShowcase`.

## Added here

What a showcase of many prototypes needed on top:

| Addition | Where it lives |
|---|---|
| One bus for every pulse, with timing rules: textures and detents at least 16 ms apart, 24 ms of quiet after an event, and a cooldown per event (20 to 300 ms) | `Haptics/HapticBus.cs` |
| Pulses every touchpad plays. Windows' implementation guide requires Hover, Collide, Align, Step and Grow of every haptic touchpad and mouse, makes the rest optional, and forbids Click on touchpads. So no prototype uses Click, and each optional pulse goes with an explicit fallback from the five, rather than fallback 0. The Lab and the log list the waveforms the device in use reports | `WaveformInfo.Fallback` in `Haptics/Waveform.cs`, `InputHapticsOutput.Send`, `Views/Pages/LabPage.cs` |
| One pulse per input: when several could fire, a priority order picks the most important | `PulsePicker` in `HapticBus.cs` |
| A pulse monitor that draws every pulse as it fires, including the ones held back and why | `Views/Controls/PulseMonitor.cs` |
| Sound in step with the haptics, from a low-latency AudioGraph | `Platform/AudioEngine.cs`, `Audio/` |
| Continuous and pen waveforms to try in the Lab, where an error never switches haptics off | `Views/Pages/LabPage.cs` |
| Each prototype's "What you feel" legend lives in one place, and each row names the sources it covers. The page shows it, the docs are generated from it, and the smoke test fails if a page pulses a waveform from a source no row names, or if a row names one the page never pulses | `Catalog/UseCases.cs`, `Views/MainWindow.Smoke.cs` |
| A self-test and a smoke test that drive every page through its own handlers, with no injected input | `Testing/SelfTest.cs`, `Views/MainWindow.Smoke.cs` |
| A no-device mode (`--simulate-no-device`) that checks the path a PC without haptics takes, on one that has them | `AppOptions.cs`, `InputHapticsOutput` |

The full vocabulary, timing rules and every prototype's legend are in [HAPTIC-LANGUAGE.md](HAPTIC-LANGUAGE.md), generated from the
code that enforces them.

## Other sources

- [Haptics design guidelines](https://learn.microsoft.com/windows/apps/design/signature-experiences/haptics): the waveform meanings
  and when to use each.
- [Input device haptics implementation guide](https://learn.microsoft.com/windows-hardware/design/component-guidelines/input-haptics-implementation-guide):
  which waveforms a haptic touchpad or mouse must play, may play, and mustn't.
- [Implement haptic feedback in Windows apps](https://learn.microsoft.com/windows/apps/develop/input/haptics).
- [`InputHapticsManager`](https://learn.microsoft.com/uwp/api/windows.devices.haptics.inputhapticsmanager) API reference
  (Windows 11 24H2, build 26100, and later).

To try Sensory Studio itself, clone it from GitHub and follow its setup guide. It's a separate app; this showcase doesn't need it.
