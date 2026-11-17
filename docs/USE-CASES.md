# Haptics use cases: top 25 consumer and top 25 commercial

> Generated from `src/HapticsShowcase.Core/Catalog/UseCases.cs` by `tests/HapticsShowcase.Tests --write-docs`. Edit the data, not this file.

Each use case is scored 1 to 5 on four axes. **Score = 2 × Value + Wow + Ready + Reach** (out of 25). Value counts twice because a haptic that doesn't change the outcome is a gimmick, however good it feels. Ties go to higher Value, then higher Reach.

| Axis | Question |
|---|---|
| Value (×2) | How much does feeling it improve the outcome: speed, accuracy, safety, confidence or access? |
| Wow | How strongly does it land in a 60-second demo? |
| Ready | Can it be built today on Surface with the Windows haptics APIs (touchpad, Slim Pen 2) and no custom hardware? |
| Reach | How many people or seats could use it? |

Waveform names are the Windows haptics vocabulary (`InputHapticsManager`, `KnownSimpleHapticsControllerWaveforms`); see [HAPTIC-LANGUAGE.md](HAPTIC-LANGUAGE.md). The top three in each segment are built as working prototypes in the app.

## Consumer

| # | Use case | Who | Value | Wow | Ready | Reach | Score | Prototype |
|---:|---|---|:-:|:-:|:-:|:-:|:-:|---|
| 1 | DJ scratch deck | Hobby DJs, music fans, anyone at the demo table | 5 | 5 | 5 | 4 | **24** | **DJ Scratch** |
| 2 | Mechanism puzzles: crack the safe | Puzzle, escape-room and adventure gamers; families | 5 | 4 | 5 | 4 | **23** | **Safe Cracker** |
| 3 | Feel the fabric before you buy | Online shoppers; apparel and home-furnishing retailers | 4 | 5 | 4 | 5 | **22** | **Feel the Fabric** |
| 4 | Eyes-free navigation | People who are blind or have low vision; screen-reader users | 5 | 3 | 4 | 3 | **20** |  |
| 5 | Creator editing: snap to guides | Photographers, designers, video creators | 4 | 3 | 5 | 4 | **20** |  |
| 6 | Pen on paper | Note-takers, sketchers, students | 4 | 4 | 4 | 4 | **20** |  |
| 7 | Music making: grids and knobs | Bedroom producers, music students | 4 | 4 | 4 | 3 | **19** |  |
| 8 | Kids: tracing and counting | Early learners, parents, teachers | 4 | 4 | 4 | 3 | **19** |  |
| 9 | Board, card and dice games | Casual and family gamers | 3 | 4 | 5 | 4 | **19** |  |
| 10 | Racing and sports games | Laptop gamers without a controller | 3 | 4 | 3 | 5 | **18** |  |
| 11 | Scrolling landmarks | Everyone who reads long pages | 3 | 2 | 5 | 5 | **18** |  |
| 12 | Window snapping and drag-and-drop | Everyone | 3 | 2 | 5 | 5 | **18** |  |
| 13 | Rhythm games | Rhythm and music game players | 3 | 4 | 4 | 4 | **18** |  |
| 14 | Breathing pacer | Anyone winding down; wellness apps | 3 | 3 | 5 | 3 | **17** |  |
| 15 | Maps: borders and contours | Travelers, hikers, students | 3 | 4 | 4 | 3 | **17** |  |
| 16 | Text selection by feel | Everyone who edits text | 3 | 2 | 3 | 5 | **16** |  |
| 17 | Smart home dials | Home owners | 3 | 3 | 4 | 3 | **16** |  |
| 18 | Photo culling | Photographers | 3 | 3 | 4 | 3 | **16** |  |
| 19 | E-books and comics | Readers | 2 | 3 | 5 | 4 | **16** |  |
| 20 | Video-call controls | People on calls | 3 | 2 | 3 | 4 | **15** |  |
| 21 | Focus timers | Students, knowledge workers | 2 | 2 | 4 | 5 | **15** |  |
| 22 | Virtual pets | Kids and casual gamers | 2 | 4 | 4 | 3 | **15** |  |
| 23 | Product configurators | Shoppers customizing cars, furniture and PCs | 2 | 4 | 4 | 3 | **15** |  |
| 24 | Language rhythm | Language learners | 3 | 3 | 3 | 2 | **14** |  |
| 25 | Hand-rehab exercises | People doing fine-motor therapy at home | 3 | 2 | 3 | 2 | **13** |  |

### Consumer details

**1. DJ scratch deck** (24/25, prototype: DJ Scratch)

- **The moment:** Scratching a record: finding the start of a sample and the drum hits by feel while your eyes are on the crowd and the fader.
- **What you feel:** Hover grains as the groove passes the needle (denser and stronger in loud passages), Step on each kick, snare and stab, Align on the cue mark, Collide on each change of direction; Step detents on the pitch fader with Align at 0%, Align as the crossfader lets a deck in or out, Press and Release on the cut buttons.
- **Why it matters:** The cue point is where scratching lives; feeling it lets you hit it without looking, the way a DJ feels a sticker on real vinyl.
- **Devices:** Haptic touchpad, mouse wheel.

**2. Mechanism puzzles: crack the safe** (23/25, prototype: Safe Cracker)

- **The moment:** Turning a dial and feeling for the one number where the tumbler catches.
- **What you feel:** Step per number (firmer every 5 and 10), Align when the gate lines up, Grow when a wheel sets, Success when the door opens, Error on a wrong pull.
- **Why it matters:** Haptics become the game mechanic rather than decoration: the only way to win is to feel it.
- **Devices:** Haptic touchpad, mouse wheel, keyboard.

**3. Feel the fabric before you buy** (22/25, prototype: Feel the Fabric)

- **The moment:** Brushing a fingertip across a swatch on the product page.
- **What you feel:** Distance-driven textures generated from each weave: corduroy ridges only across the wale, denim twill, cable-knit columns, pebbled leather, velvet only against the nap, silk almost silent; Success on add to bag.
- **Why it matters:** Texture is what a product photo can't show; even a hint of it gives shoppers more to go on before they buy.
- **Devices:** Haptic touchpad, Slim Pen 2.

**4. Eyes-free navigation** (20/25)

- **The moment:** Moving through lists, tables and sliders without waiting for speech to catch up.
- **What you feel:** Step per item, Align on headings and landmarks, Collide at the ends of a list, Error when an action isn't available.
- **Why it matters:** A fast, private channel alongside speech that says where you are; it adds to the screen reader rather than replacing it.
- **Devices:** Haptic touchpad, Slim Pen 2.

**5. Creator editing: snap to guides** (20/25)

- **The moment:** Dragging layers, crops and keyframes onto guides, centers and frame boundaries.
- **What you feel:** Align when a new guide engages (only when slowing down), Step per frame or pixel when nudging, Collide at the canvas edge.
- **Why it matters:** The snap is felt the moment it happens, so precise placement doesn't need a zoom-in to check.
- **Devices:** Haptic touchpad, Slim Pen 2.

**6. Pen on paper** (20/25)

- **The moment:** Writing and sketching with different tools.
- **What you feel:** Ink, Pencil, Marker and Brush continuous waveforms while the pen is down; Eraser while erasing; Click when a lasso closes.
- **Why it matters:** Friction cues help handwriting control and make digital ink feel like a tool rather than glass.
- **Devices:** Slim Pen 2.

**7. Music making: grids and knobs** (19/25)

- **The moment:** Programming a step sequencer and turning virtual knobs while listening.
- **What you feel:** Step per grid cell and knob detent, Align at center pan and unity gain, Hover on each beat while scrubbing, Collide at a knob's end stop.
- **Why it matters:** Knobs with detents can be set by feel with eyes and ears on the music, like hardware.
- **Devices:** Haptic touchpad, Slim Pen 2.

**8. Kids: tracing and counting** (19/25)

- **The moment:** Tracing letters and numbers; counting objects.
- **What you feel:** Hover texture while on the stroke, Collide when drifting off it, Step per object counted, Success on finishing.
- **Why it matters:** Touch reinforces shape and number alongside sight and sound.
- **Devices:** Slim Pen 2, haptic touchpad.

**9. Board, card and dice games** (19/25)

- **The moment:** Rolling dice, dealing and stacking cards, moving tokens.
- **What you feel:** Collide as dice bounce off the rail, Step per card dealt, Align when a card snaps onto a pile, Success on a win.
- **Why it matters:** Physical games are physical; the table's feel is half the fun.
- **Devices:** Haptic touchpad.

**10. Racing and sports games** (18/25)

- **The moment:** Running over kerbs, shifting gears, contact with another car.
- **What you feel:** Hover grains on rumble strips, Step per gear shift, Collide on contact.
- **Why it matters:** Controller-style feedback from the laptop's built-in input.
- **Devices:** Haptic touchpad, controllers.

**11. Scrolling landmarks** (18/25)

- **The moment:** Flicking through long documents, feeds and settings.
- **What you feel:** Step at section boundaries (only when scrolling slowly), Align on the 'you were here' marker, Collide at the top and bottom.
- **Why it matters:** Where you are in a long scroll without reading it.
- **Devices:** Haptic touchpad.

**12. Window snapping and drag-and-drop** (18/25)

- **The moment:** Dragging a window to a snap zone or a file onto a folder.
- **What you feel:** Hover over a valid drop target, Align when a snap layout engages, Error when the drop isn't allowed.
- **Why it matters:** Confirms the drop before you let go.
- **Devices:** Haptic touchpad.

**13. Rhythm games** (18/25)

- **The moment:** Hitting notes in time.
- **What you feel:** Align on each hit inside the timing window, a lighter Hover on near misses, Success on a full combo.
- **Why it matters:** Timing feedback lands faster than a visual judgment.
- **Devices:** Haptic touchpad.

**14. Breathing pacer** (17/25)

- **The moment:** Following paced breathing with eyes closed while slowly tracing the touchpad.
- **What you feel:** Grow at each inhale and Release at each exhale, only while your finger is moving.
- **Why it matters:** A pacer you can follow without watching a screen.
- **Devices:** Haptic touchpad.

**15. Maps: borders and contours** (17/25)

- **The moment:** Exploring a map with a fingertip.
- **What you feel:** Step per contour line (closer together where it's steeper), Collide at borders, Align on points of interest.
- **Why it matters:** You can feel how steep the terrain is.
- **Devices:** Haptic touchpad, Slim Pen 2.

**16. Text selection by feel** (16/25)

- **The moment:** Extending a selection a word or a sentence at a time.
- **What you feel:** Step per word, Align at sentence and paragraph ends, Collide at the end of the document.
- **Why it matters:** Precise selection without squinting at the caret.
- **Devices:** Haptic touchpad, Slim Pen 2.

**17. Smart home dials** (16/25)

- **The moment:** Setting the thermostat or dimming lights from a dashboard.
- **What you feel:** Step per degree or percent, Align at the scheduled setpoint, Collide at the limits, Success on save.
- **Why it matters:** Feels like a real dial; set it without reading the number.
- **Devices:** Haptic touchpad.

**18. Photo culling** (16/25)

- **The moment:** Flicking through hundreds of shots to pick the keepers.
- **What you feel:** Step per photo, Align on shots the AI rates sharp, Grow at the end of a burst.
- **Why it matters:** Keepers stand out by feel while you scan.
- **Devices:** Haptic touchpad.

**19. E-books and comics** (16/25)

- **The moment:** Turning pages and scrubbing through chapters.
- **What you feel:** Release on a page turn, Step per chapter when scrubbing, Collide at the end.
- **Why it matters:** A sense of place in a book.
- **Devices:** Haptic touchpad, Slim Pen 2.

**20. Video-call controls** (15/25)

- **The moment:** Toggling mute and the camera, raising a hand.
- **What you feel:** Press on mute and Release on unmute, Align when your hand is raised.
- **Why it matters:** Confirms the state of your mic without looking for the icon.
- **Devices:** Haptic touchpad.

**21. Focus timers** (15/25)

- **The moment:** Setting a focus timer by spinning a dial.
- **What you feel:** Step per minute, Align at 25 and 50 minutes, Success on start.
- **Why it matters:** A quick, satisfying ritual that starts the focus block.
- **Devices:** Haptic touchpad.

**22. Virtual pets** (15/25)

- **The moment:** Stroking and playing with a virtual pet.
- **What you feel:** Hover texture while stroking with the fur (rougher against it), Grow when the pet is happy.
- **Why it matters:** Delight; the pet responds to touch.
- **Devices:** Haptic touchpad, Slim Pen 2.

**23. Product configurators** (15/25)

- **The moment:** Turning a 3D model and swapping options.
- **What you feel:** Step per option, Align at the default views, Hover on material swatches.
- **Why it matters:** Configuring feels tactile, not like filling in a form.
- **Devices:** Haptic touchpad.

**24. Language rhythm** (14/25)

- **The moment:** Practicing syllables and stress.
- **What you feel:** Step per syllable as you scrub through a word, Align on the stressed syllable.
- **Why it matters:** Stress patterns you can feel, not just hear.
- **Devices:** Haptic touchpad, Slim Pen 2.

**25. Hand-rehab exercises** (13/25)

- **The moment:** Tracing prescribed paths and repetitions.
- **What you feel:** Hover texture on the path, Collide when drifting off it, Step per repetition, Success at the end of a set.
- **Why it matters:** Feedback on every repetition, even with no therapist in the room.
- **Devices:** Haptic touchpad, Slim Pen 2.

## Commercial

| # | Use case | Who | Value | Wow | Ready | Reach | Score | Prototype |
|---:|---|---|:-:|:-:|:-:|:-:|:-:|---|
| 1 | Medical imaging: feel the finding | Radiologists; imaging-AI and PACS vendors | 5 | 5 | 4 | 4 | **23** | **Feel the Finding** |
| 2 | Trading: risk you can feel | Traders, desk heads, risk officers | 5 | 4 | 5 | 3 | **22** | **Trading Desk** |
| 3 | CAD and factory layout | Industrial engineers, facility planners, CAD users | 4 | 4 | 5 | 5 | **22** | **Precision Layout** |
| 4 | EHR medication dosing | Physicians, pharmacists, nurses | 5 | 3 | 5 | 3 | **21** |  |
| 5 | Video and broadcast timelines | Editors, broadcast operators | 4 | 4 | 5 | 4 | **21** |  |
| 6 | Industrial HMI setpoints | Plant and process operators | 5 | 3 | 4 | 3 | **20** |  |
| 7 | Accessibility at work | Employees who are blind or have low vision | 5 | 3 | 4 | 3 | **20** |  |
| 8 | BI dashboards: scrub the data | Analysts and executives | 4 | 3 | 5 | 4 | **20** |  |
| 9 | Audio post and mixing | Audio engineers, podcast producers | 4 | 4 | 5 | 3 | **20** |  |
| 10 | AI agent activity cues | Knowledge workers using AI agents | 3 | 4 | 5 | 5 | **20** |  |
| 11 | Teleoperation and robotics | Robot operators, remote-inspection crews | 5 | 5 | 2 | 2 | **19** |  |
| 12 | BIM clash detection | Architects, MEP engineers | 4 | 4 | 4 | 3 | **19** |  |
| 13 | Security operations timelines | SOC analysts | 4 | 3 | 4 | 3 | **18** |  |
| 14 | GIS and utility networks | Utility planners, field engineers | 4 | 3 | 4 | 3 | **18** |  |
| 15 | Spreadsheets | Everyone in finance and operations | 3 | 2 | 5 | 5 | **18** |  |
| 16 | Whiteboards and presentations | Presenters, teachers, facilitators | 3 | 3 | 5 | 4 | **18** |  |
| 17 | Logistics dispatch | Dispatchers, planners | 4 | 4 | 3 | 2 | **17** |  |
| 18 | Training and procedure simulation | Technicians and operators in training | 4 | 4 | 3 | 2 | **17** |  |
| 19 | Contact-center next best action | Customer-service agents | 3 | 3 | 4 | 4 | **17** |  |
| 20 | STEM education simulations | Students and teachers | 3 | 3 | 4 | 4 | **17** |  |
| 21 | Retail point of sale | Store associates | 3 | 2 | 4 | 4 | **16** |  |
| 22 | Legal and contract review | Lawyers, paralegals | 3 | 2 | 4 | 4 | **16** |  |
| 23 | Field inspection | Inspectors with rugged tablets | 3 | 2 | 4 | 3 | **15** |  |
| 24 | Lab plate maps | Lab scientists | 3 | 3 | 4 | 2 | **15** |  |
| 25 | Automotive design review | Automotive and industrial designers | 3 | 5 | 2 | 2 | **15** |  |

### Commercial details

**1. Medical imaging: feel the finding** (23/25, prototype: Feel the Finding)

- **The moment:** Scrolling a CT stack at speed while an AI has flagged nodules.
- **What you feel:** Step per slice (only when scrolling slowly), Grow on entering a flagged slab, Align at the finding's center slice, Collide at the ends of the stack; Align when window/level lands on a preset.
- **Why it matters:** Eyes stay on the anatomy while the AI's findings are felt rather than drawn over the image.
- **Devices:** Haptic touchpad, Slim Pen 2.

**2. Trading: risk you can feel** (22/25, prototype: Trading Desk)

- **The moment:** Sizing an order and scrubbing the tape.
- **What you feel:** Step per 1,000 shares (firmer past the desk limit), Align at the limit, Collide at the hard limit; Align on bars that test support or resistance; hold-to-send with Grow, then Success or Error.
- **Why it matters:** Limits become physical, so an oversized order is felt before it is sent.
- **Devices:** Haptic touchpad.

**3. CAD and factory layout** (22/25, prototype: Precision Layout)

- **The moment:** Placing machines on a floor plan with clearances, aisles and columns.
- **What you feel:** Grow on pickup, Align when a new guide engages (slow moves only), Collide on contact, a soft Collide when the service clearance runs into something, Hover entering a bay, Step and Align on rotation, Success or Error on drop.
- **Why it matters:** Precise placement without zooming in, and collisions felt the instant they happen.
- **Devices:** Haptic touchpad, Slim Pen 2.

**4. EHR medication dosing** (21/25)

- **The moment:** Entering a dose in an order.
- **What you feel:** Step per unit, firmer above the usual range, Collide at the maximum safe dose, Error on an order outside protocol.
- **Why it matters:** The limit is felt at the moment of entry, alongside alerts that are easy to click past.
- **Devices:** Haptic touchpad.

**5. Video and broadcast timelines** (21/25)

- **The moment:** Scrubbing to cuts, markers and frame boundaries.
- **What you feel:** Step per frame when jogging, Align on cuts and markers, Collide at clip ends.
- **Why it matters:** Frame-accurate edits by feel, like a jog wheel.
- **Devices:** Haptic touchpad, Slim Pen 2.

**6. Industrial HMI setpoints** (20/25)

- **The moment:** Adjusting a temperature, pressure or line speed on a control screen.
- **What you feel:** Step per increment, Align at the recipe setpoint, Collide at the engineering limit, hold-to-confirm with Grow then Success.
- **Why it matters:** Safer setpoint changes: limits and the recipe value are felt.
- **Devices:** Haptic touchpad.

**7. Accessibility at work** (20/25)

- **The moment:** Navigating spreadsheets, forms and dashboards.
- **What you feel:** Step per cell, Align on headers, Collide at table edges, Error on invalid input.
- **Why it matters:** Productivity and inclusion: structure is felt as well as heard.
- **Devices:** Haptic touchpad, Slim Pen 2.

**8. BI dashboards: scrub the data** (20/25)

- **The moment:** Scrubbing a time series on a dashboard.
- **What you feel:** Hover per data point scaled by its change, Align on anomalies and targets, Collide at the ends (the Trading Desk chart shows this).
- **Why it matters:** Anomalies are felt during a sweep, before they are read.
- **Devices:** Haptic touchpad.

**9. Audio post and mixing** (20/25)

- **The moment:** Riding faders and EQ knobs; scrubbing waveforms.
- **What you feel:** Step per dB, Align at 0 dB, Collide at the limit, Hover grains on transients while scrubbing.
- **Why it matters:** A console's feel on a laptop; ears stay on the mix.
- **Devices:** Haptic touchpad.

**10. AI agent activity cues** (20/25)

- **The moment:** An agent you started picks up a task, finishes or needs approval.
- **What you feel:** Grow when an agent you launched starts a step, Success when it finishes, Align on its suggestion as you reach it (only while you're using the touchpad).
- **Why it matters:** Awareness of background AI work without another notification.
- **Devices:** Haptic touchpad.

**11. Teleoperation and robotics** (19/25)

- **The moment:** Driving a robot arm or crawler near obstacles.
- **What you feel:** Collide at proximity thresholds, Hover texture scaled by contact force, Align at a waypoint.
- **Why it matters:** Contact is felt remotely.
- **Devices:** Haptic touchpad, controllers.

**12. BIM clash detection** (19/25)

- **The moment:** Routing ducts and pipes through a building model.
- **What you feel:** Collide at a clash, Align on grid lines and levels, Step per increment when nudging.
- **Why it matters:** Clashes are felt as you route, not found in a report later.
- **Devices:** Haptic touchpad, Slim Pen 2.

**13. Security operations timelines** (18/25)

- **The moment:** Scrubbing an incident timeline.
- **What you feel:** Step per event (when slow), Align on high-severity alerts, Grow on entering a correlated attack chain.
- **Why it matters:** Key events stand out while scanning thousands.
- **Devices:** Haptic touchpad.

**14. GIS and utility networks** (18/25)

- **The moment:** Tracing a pipe or cable network on a map.
- **What you feel:** Step at each asset, Align at junctions, Collide at service-area boundaries, Error at a break in the network.
- **Why it matters:** Connectivity is felt while tracing.
- **Devices:** Haptic touchpad, Slim Pen 2.

**15. Spreadsheets** (18/25)

- **The moment:** Selecting ranges and dragging fills.
- **What you feel:** Step per row or column, Align at totals and table edges, Collide at the edge of the data.
- **Why it matters:** Fewer off-by-one selections.
- **Devices:** Haptic touchpad.

**16. Whiteboards and presentations** (18/25)

- **The moment:** Arranging slides and sticky notes.
- **What you feel:** Align on smart guides, Step per slide while scrubbing, Collide at the slide edge.
- **Why it matters:** Tidy layouts without fiddling.
- **Devices:** Haptic touchpad, Slim Pen 2.

**17. Logistics dispatch** (17/25)

- **The moment:** Dragging loads onto trucks and time slots.
- **What you feel:** Hover over a feasible slot, Collide at capacity, Error on an infeasible drop, Success on assignment.
- **Why it matters:** Constraints are felt during the drag.
- **Devices:** Haptic touchpad.

**18. Training and procedure simulation** (17/25)

- **The moment:** Practicing a procedure with switches and valves.
- **What you feel:** Step per switch detent, Collide at stops, Error on an out-of-order step, Success on completion.
- **Why it matters:** Muscle memory before touching the real equipment.
- **Devices:** Haptic touchpad.

**19. Contact-center next best action** (17/25)

- **The moment:** Working a case while an AI suggests next steps.
- **What you feel:** Align as you reach the suggested action, Step per suggestion while scrolling, Success on wrap-up.
- **Why it matters:** Guidance without another pop-up.
- **Devices:** Haptic touchpad.

**20. STEM education simulations** (17/25)

- **The moment:** Exploring physics and chemistry simulations.
- **What you feel:** Grow with force, Collide on impacts, Step per unit on parameter sliders.
- **Why it matters:** Concepts like force and resistance are felt.
- **Devices:** Haptic touchpad, Slim Pen 2.

**21. Retail point of sale** (16/25)

- **The moment:** Ringing up items and applying discounts.
- **What you feel:** Align as each line item is added, Step per quantity, Collide at the discount limit, Success on payment.
- **Why it matters:** Confirmation while looking at the customer.
- **Devices:** Haptic touchpad.

**22. Legal and contract review** (16/25)

- **The moment:** Scrolling long contracts and redlines.
- **What you feel:** Step at each clause, Align on clauses the AI flags as risky, Collide at the end.
- **Why it matters:** Flagged clauses aren't scrolled past.
- **Devices:** Haptic touchpad, Slim Pen 2.

**23. Field inspection** (15/25)

- **The moment:** Completing checklists on site.
- **What you feel:** Step per checklist item, Error on a missing required field, Success on submit.
- **Why it matters:** Confirmation in noisy, bright places where screens and sounds are hard to follow.
- **Devices:** Haptic touchpad, Slim Pen 2.

**24. Lab plate maps** (15/25)

- **The moment:** Mapping samples onto a 96- or 384-well plate.
- **What you feel:** Step per well, Align at row and column ends, Collide on a well already used, Error on a layout rule.
- **Why it matters:** Fewer mis-pipetted plates.
- **Devices:** Haptic touchpad, Slim Pen 2.

**25. Automotive design review** (15/25)

- **The moment:** Judging surface curvature and materials.
- **What you feel:** Hover texture tracking curvature, Step at curvature breaks.
- **Why it matters:** Surface quality is felt as well as seen.
- **Devices:** Haptic touchpad, Slim Pen 2.
