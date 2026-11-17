# Demo script

All six prototypes take about 8 minutes; a 3-minute version is at the end. Lead with the DJ deck: it's the one people remember.

## Before you start

- **A haptic device.** A haptic touchpad (Surface Laptop Ultra, Surface Laptop 8), a Surface Slim Pen 2 on the screen, or a haptic
  mouse (Logitech MX Master 4, Surface Mouse 2nd Edition). The DEVICE line at the bottom of the left pane says what the app found.
- **Keep a hand on the touchpad.** Windows sends each pulse to the device that most recently gave input, and only if that input was
  recent. Talk with one hand on the touchpad, not with both in the air.
- **Windows settings.** Settings > Bluetooth & devices > Touchpad: turn haptic feedback on and the intensity up.
- **The strip along the bottom is the pulse monitor.** It shows the last four seconds: one bar per pulse, in its waveform's color, as
  tall as its intensity. Solid bars were sent; faint bars were muted by the Haptics switch; grey ticks were held back by the timing
  rules. Point the room at it: they see the rhythm you feel.
- **Strength** (bottom right) starts at 75%. Turn it up in a noisy room. **Sound** is on: the decks and the safe sound in step with
  the haptics.
- Open the app before the meeting and keep it open: it starts on Home, with all six prototypes a click away.

## The run

### 1. DJ Scratch (90 s): "feel the groove"

Two decks, each with its own 30.6-second track, both at 94.1 BPM in D minor so they mix: *Brass Tacks* (boom bap) on A and
*Neon Hit* (electro funk) on B. Each record starts on its hook, a brass stab on A and an orchestra stab on B, under a cue sticker.

1. Two fingers on the touchpad over deck A: scroll to move the record. Press **Cue**, then rock back and forth over the hook: a
   baby scratch.
   - **Feel:** the groove's grain, a light tick every 4° of travel, stronger when you move fast or the groove is loud; a sharp
     Align on the cue sticker; a Collide each time you change direction.
2. **Start** deck B (a Grow as it spins up), then scratch deck A over B's beat. Push A forward past its hook into its beat.
   - **Feel:** a Step on each kick, snare, clap, tom and stab as it passes under the stylus.
3. Chop with the crossfader: near either end it cuts a deck in or out, with an Align. Or hold **Cut A** or **Cut B** (or the Z
   and X keys): a Press as it goes down, a Release as it comes up.
4. Nudge a pitch fader: a Step every 1%, and an Align at zero.

> "Nothing pulses while the record just spins: the haptics follow your hand. That's the rule everywhere in this app: a pulse
> means something you did."

### 2. Safe Cracker (60 s): "the haptics are the game"

1. In **Tutorial**, turn the dial with two fingers. Each number is a Step, firmer every 5 and firmest every 10.
2. On the right number, turning the right way, the tumbler drops into its gate: a sharp Align. Turn back, or hold still, and the
   wheel sets with a Grow.
3. Switch to **Expert**: the numbers, the hints and the monitor's pulse names are hidden. Close your eyes and find a number by feel.
4. **Pull the handle:** a Success as the door opens, or an Error as the wheels reset.

### 3. Feel the Fabric (45 s): "texture is what a product photo can't show"

1. Rest a finger on the touchpad and glide over the swatch; no click needed. Slow strokes feel best.
2. **Corduroy:** across the ribs (a firm Step on each one), then along them (nothing).
3. **Velvet:** stroke up, then down: plush against the nap and smooth with it, and it keeps the trail. **Smooth the pile** resets it.
4. **Leather**, then **silk**: creases, then almost nothing. **Add to bag** ends on a Success.

### 4. Feel the Finding (90 s): "eyes on the anatomy"

1. Two fingers scroll a 120-slice synthetic chest CT in which an AI model flagged three nodules.
   - **Feel:** a Step for each slice while you read slowly, firmer inside a flagged slab; a Grow entering one; a sharp Align on a
     finding's center slice, at any speed; a Collide past the first or last slice.
2. Drag the image to set window and level: an Align on each standard preset.
3. **Challenge:** press **Feel it**, then **Eyes only**. The marks and flags hide, and the monitor stops naming pulses. Stop on the
   nodule's center slice and **Mark this slice** (or press Enter). The page scores each way: rounds on the center slice, slices off
   on average, and seconds per round.

> Synthetic data built from simple shapes: not patient data, and not for clinical use.

### 5. Trading Desk (60 s): "risk you can feel"

1. Move the crosshair across the chart: a Hover for each bar, stronger the wider its range, so volatility is felt. A bar testing
   support or resistance clicks with an Align; the news bar swells with a Grow.
2. Drag the quantity: a Step every 1,000 shares, an Align at the 20,000-share desk limit, firmer Steps past it, and a Collide
   against the 40,000-share hard limit the slider won't pass.
3. Hold **Send** (or Space) for 0.8 s: a Grow as it arms, then a Success as the order routes.
4. Try 30,000 shares: it trips the $5,000,000 notional check, and the order is blocked with an Error.

> A synthetic session for a fictional company: not market data, and not advice.

### 6. Precision Layout (60 s): "precision work with the eyes busy"

1. Pick up the CNC mill (a Grow), drag it right into the robot cell, then keep pushing down: a Collide, and it stops flush and slides
   along.
2. Drag slowly past the other machines: an Align on each smart guide. Sweep fast and it stays quiet.
3. Turn the selected machine (the buttons, R and Shift+R, or a two-finger scroll): a Step every 15°, an Align at 0°, 90°, 180° and
   270°. The robot cell can't turn where it stands: try it, and it stops with a Collide and the reason.
4. Drop somewhere valid: a Success. Drop where it breaks a rule, such as an aisle or a service clearance, and it springs back with
   an Error and the reason.

> A fictional hall: the sizes and clearances are illustrative.

### If there's time

- **Haptics lab:** glide across the tiles to feel each waveform on its own, or fire a rhythm to feel a cooldown hold pulses back.
  The device panel shows what Windows reports about the haptic device.
- **Top 25 use cases:** the 25 consumer and 25 commercial use cases, scored and ranked. The six prototypes are the top three of
  each.

## The 3-minute version

DJ Scratch (cue, a baby scratch, then scratch A over B's beat), Feel the Finding (scroll to a center slice), Trading Desk (drag to
the hard limit, hold to send). One consumer moment, two commercial ones.

## Talking points

- **Signals, not noise.** One input fires at most one pulse, the most important. Textures and detents stay at least 16 ms apart,
  events get 24 ms of quiet, and each event has its own cooldown. The About page lists the five principles and the code that keeps
  each.
- **Built on Microsoft's Sensory Studio conventions** (see [BASELINE.md](BASELINE.md)), on the Windows input haptics API.
- **Everything runs on this PC:** no network calls, no telemetry, no account.
- If asked about Copilot+, answer accurately and confirm on the SKU; don't lead with it.

## If something's off

| Symptom | Fix |
|---|---|
| The monitor shows solid bars but nothing is felt | Move a finger on the touchpad first: Windows only sends pulses to a device with recent input. Check Windows' touchpad haptics setting and intensity, and the app's Strength. |
| One kind of pulse feels weaker or different from the others | The device may not play that waveform and is playing its fallback. The Haptics lab's Waveforms line lists what the device in use plays, and what each pulse it lacks plays instead. |
| Faint bars only | The Haptics switch (bottom right) is off. |
| "No haptic touchpad, pen or mouse found" | The app still runs: pulses are shown, not felt. Demo from the monitor, or use a PC with a haptic device. |
| "Haptics switched off after an error" | Restart the app. The error is in `%LOCALAPPDATA%\SurfaceHapticsShowcase\logs`. |
| No sound | The Sound switch, then the Windows output device. The pane's DEVICE line shows whether sound is on. |

To rehearse the no-device path on a PC that has one, start the app with `--simulate-no-device`.
