# The haptic language

> Generated from `src/HapticsShowcase.Core` (`Haptics/Waveform.cs`, `Haptics/HapticBus.cs`, `Catalog/UseCases.cs`) by `tests/HapticsShowcase.Tests --write-docs`. Edit the code, not this file.

Every pulse in the showcase is one of the simple-haptics waveforms Windows plays through `Windows.Devices.Haptics.InputHapticsManager`, sent by its HID usage ID (the values of `KnownSimpleHapticsControllerWaveforms`). The device decides how a waveform feels; the app decides when it plays and how strongly. The names and meanings follow Windows' haptics design guidance and Microsoft's Sensory Studio sample (see [BASELINE.md](BASELINE.md)).

## The vocabulary

| Waveform | ID | Feels like | Use it for | If the device lacks it | Priority | Cooldown |
|---|---|---|---|---|:-:|--:|
| **Hover** | `0x1008` | Light pulse | Hovering a target, entering a drop zone, fine surface texture | Every touchpad and mouse has it | 1 | 30 ms |
| **Collide** | `0x1012` | Soft pulse | Reaching a boundary or bumping into an object | Every touchpad and mouse has it | 5 | 90 ms |
| **Align** | `0x1013` | Sharp pulse | Snapping to a guide, landing on a marker | Every touchpad and mouse has it | 4 | 60 ms |
| **Step** | `0x1014` | Firm pulse | Passing a detent or a discrete value | Every touchpad and mouse has it | 2 | 20 ms |
| **Grow** | `0x1015` | Dynamic pulse | Motion, transitions and intelligent system activity | Every touchpad and mouse has it | 3 | 200 ms |
| **Click** (optional) | `0x1003` | Medium pulse | A button clicked, on mice and pens: touchpads leave it out, so it can't be mistaken for their own click | Plays Step | 2 | 20 ms |
| **Press** (optional) | `0x1006` | Button down | Pressing a virtual button | Plays Step | 2 | 30 ms |
| **Release** (optional) | `0x1007` | Button up | Releasing a virtual button | Plays Hover | 2 | 30 ms |
| **Success** (optional) | `0x1009` | Positive outcome | An action completed | Plays Grow | 6 | 300 ms |
| **Error** (optional) | `0x100A` | Negative outcome | An action was blocked or failed | Plays Collide | 6 | 300 ms |

- **Priority.** When one input could fire several pulses, only the most important is sent: Success = Error > Collide > Align > Grow > Step = Click = Press = Release > Hover. A tie goes to the stronger request.
- **Cooldown.** An event is held back if the same waveform was sent less than its cooldown ago.
- **Optional.** Windows' input haptics implementation guide requires every haptic touchpad and mouse to play Hover, Collide, Align, Step, Grow. The rest are optional, and Click is forbidden on touchpads, where it would be confused with the touchpad's own click. So an optional pulse is sent with an explicit fallback from the mandatory five, and no prototype uses Click. The Lab lists what the device in use reports it plays.

### Continuous and pen waveforms

No prototype uses these. The Lab plays each one for as long as you choose (100 to 2,000 ms), then sends Stop.

| Waveform | ID | Feels like | Use it for |
|---|---|---|---|
| Buzz | `0x1004` | Continuous buzz | Sustained alert (Lab only) |
| Rumble | `0x1005` | Continuous rumble | Sustained low texture (Lab only) |
| Ink | `0x100B` | Pen: ink | Pen inking texture |
| Pencil | `0x100C` | Pen: pencil | Pen inking texture |
| Marker | `0x100D` | Pen: marker | Pen inking texture |
| Chisel marker | `0x100E` | Pen: chisel marker | Pen inking texture |
| Brush | `0x100F` | Pen: brush | Pen inking texture |
| Eraser | `0x1010` | Pen: eraser | Pen erasing texture |
| Galaxy pen | `0x1011` | Pen: galaxy | Pen inking texture |
| Stop | `0x1002` | Stops feedback | Ends a continuous waveform; also used to warm up the device |

## Timing rules

Every pulse goes through one `HapticBus`. It applies the Haptics switch, the Strength slider and these rules, so that haptics stay signals rather than noise. A pulse is one of three kinds:

| Kind | What it is | Held back when |
|---|---|---|
| Texture | Small pulses driven by motion: a groove's grain, a fabric's weave, bars passing the crosshair | Less than 24 ms after an event, or 16 ms after any pulse |
| Detent | One pulse per discrete value: a number on the dial, a CT slice, 1,000 shares | Less than 24 ms after an event, or 16 ms after any pulse |
| Event | A moment that matters: a snap, a boundary, an outcome | The same waveform was sent less than its cooldown ago |

A muted pulse still counts for timing, so the pulse monitor shows the rhythm you would feel. The bus logs every pulse it is offered, including the ones it holds back and why: the monitor draws them, and the tests read them.

## Strength

The intensity sent is `(0.35 + 0.65 × strength) × request`, kept between 0.05 and 1. The 35% floor, which Sensory Studio uses too, keeps the slider's low end perceptible. The slider starts at 75%.

| Request | Strength 0% | Strength 25% | Strength 50% | Strength 75% (default) | Strength 100% |
|--:|--:|--:|--:|--:|--:|
| 1.00 | 0.35 | 0.51 | 0.68 | 0.84 | 1.00 |
| 0.50 | 0.18 | 0.26 | 0.34 | 0.42 | 0.50 |
| 0.10 | 0.05 | 0.05 | 0.07 | 0.08 | 0.10 |

## Five principles

1. **Meaningful.** Every pulse marks a moment: a snap, a boundary, an outcome. The 6 prototypes use 9 waveforms between them, each lists its own, and the smoke test fails if a page pulses one it doesn't list.
2. **Distinct.** One input fires at most one pulse, the most important: Success = Error > Collide > Align > Grow > Step = Click = Press = Release > Hover.
3. **Restrained.** Textures and detents at least 16 ms apart, 24 ms of quiet after an event, and a cooldown per event from 20 ms (Step and Click) to 300 ms (Success and Error).
4. **Synchronized.** Pulses fire in the input handler, on the UI thread, before the frame that draws the change. Windows sends each one to the device that most recently gave the app input, if that input was recent, so it follows whichever touchpad or pen is in use.
5. **In your control.** The Haptics switch mutes every pulse (the monitor still shows them, faint), Strength scales them with a 35% floor, and Sound has its own switch.

## The prototypes

Each prototype's "What you feel" card is drawn from the legends below. Each row also names the sources it covers, as the pulse monitor labels them. The app's smoke test drives every page and fails if a listed waveform is never sent, if the page requests a pulse no row covers, or if a row's waveform never comes from one of its sources.

| Prototype | Segment | Hover | Collide | Align | Step | Grow | Press | Release | Success | Error |
|---|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| DJ Scratch | Consumer | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |  |  |
| Safe Cracker | Consumer |  |  | ✓ | ✓ | ✓ |  |  | ✓ | ✓ |
| Feel the Fabric | Consumer | ✓ | ✓ |  | ✓ |  |  |  | ✓ |  |
| Feel the Finding | Commercial |  | ✓ | ✓ | ✓ | ✓ |  |  | ✓ |  |
| Trading Desk | Commercial | ✓ | ✓ | ✓ | ✓ | ✓ |  |  | ✓ | ✓ |
| Precision Layout | Commercial | ✓ | ✓ | ✓ | ✓ | ✓ |  |  | ✓ | ✓ |

### DJ Scratch

Consumer: Two decks, two tracks: feel the groove, the drum hits and the cue mark as you scratch.

| Waveform | On this page | Sources |
|---|---|---|
| Hover | Groove grain: a light tick every 4° of travel, stronger when you move fast or the groove is loud | `turntable.scratch` |
| Align | The cue sticker on each record's hook; a pitch fader landing on 0 %; the crossfader letting a deck in or out | `turntable.scratch`, `turntable.pitch`, `turntable.crossfader` |
| Step | Each kick, snare, clap, tom and stab passing under the stylus; a pitch fader: every 1 % | `turntable.scratch`, `turntable.pitch` |
| Collide | Changing direction mid-scratch | `turntable.scratch` |
| Grow | A motor starting | `turntable.start` |
| Press, Release | A cut button going down (Release when it comes up) | `turntable.cut` |

### Safe Cracker

Consumer: Find the combination by feel: the tumbler catches on one number.

| Waveform | On this page | Sources |
|---|---|---|
| Step | Each number on the dial: firmer every 5, firmest every 10 | `safe.dial` |
| Align | The tumbler dropping into its gate: the right number, turning the right way | `safe.dial` |
| Grow | A wheel setting: turn back, or hold still, with the tumbler in its gate | `safe.dial`, `safe.wheel` |
| Success | The handle turns and the door opens | `safe.handle` |
| Error | The handle won't budge, and the wheels reset | `safe.handle` |

### Feel the Fabric

Consumer: Brush six fabrics before you buy: corduroy, denim, cable knit, leather, velvet, silk.

| Waveform | On this page | Sources |
|---|---|---|
| Step | Corduroy: a firm Step on every rib you cross, and nothing along them | `fabric.corduroy` |
| Hover | Denim's twill, cable knit's purl rows, leather's creases, velvet against the nap, silk's faint whisper | `fabric.denim`, `fabric.cableknit`, `fabric.leather`, `fabric.velvet`, `fabric.silk` |
| Collide | Cable knit: the edges and twists of each cable | `fabric.cableknit` |
| Success | Added to your bag | `fabric.bag` |

### Feel the Finding

Commercial: Scroll a CT stack and feel where the AI flagged a nodule.

| Waveform | On this page | Sources |
|---|---|---|
| Step | Each slice as it arrives while you read slowly; firmer inside a flagged slab | `scan.scroll` |
| Grow | Entering a slab the AI flagged | `scan.scroll` |
| Align | A finding's center slice, at any speed; window and level landing on a preset | `scan.scroll`, `scan.window` |
| Collide | Pushing past the first or last slice | `scan.scroll` |
| Success | Challenge: stopped on the center slice | `scan.challenge` |

### Trading Desk

Commercial: Risk limits you can feel on the order ticket and levels you can feel on the chart.

| Waveform | On this page | Sources |
|---|---|---|
| Hover | Each bar the crosshair passes, stronger the wider its range | `trading.chart` |
| Align | A bar testing support or resistance; the 20,000 share desk limit; the limit landing on last | `trading.chart`, `ticket.quantity`, `ticket.offset` |
| Grow | The news bar; Send arming as you hold | `trading.chart`, `ticket.hold` |
| Step | Every 1,000 shares (firmer past the desk limit) and every 5 bps of limit | `ticket.quantity`, `ticket.offset` |
| Collide | Pushing against the 40,000 share hard limit | `ticket.quantity` |
| Success | The order passed the risk checks and routed | `ticket.send` |
| Error | Blocked by a risk check, or a typed quantity refused | `ticket.send`, `ticket.typed` |

### Precision Layout

Commercial: Place machines on a factory floor: guides, collisions and clearances by feel.

| Waveform | On this page | Sources |
|---|---|---|
| Grow | Picking a machine up | `layout.pickup` |
| Align | A smart guide engaging: in line with another machine, a column line or an aisle edge; and a turn landing on 0°, 90°, 180° or 270° | `layout.drag`, `layout.rotate` |
| Collide | Contact with a wall, a column or a machine (it then slides along); softer as a service clearance is breached, its own or another machine's; a turn that's refused, with the reason shown | `layout.drag`, `layout.rotate` |
| Hover | Entering a bay | `layout.drag` |
| Step | Every 15° of a turn | `layout.rotate` |
| Success | Dropped somewhere valid | `layout.drop` |
| Error | Dropped where it breaks a rule: it springs back, and the reason is shown | `layout.drop` |
