using System.Text;
using HapticsShowcase.Haptics;
using HapticsShowcase.Scenarios;
using static System.FormattableString;

namespace HapticsShowcase.Catalog;

public enum Segment { Consumer, Commercial }

/// <summary>
/// One haptics use case, scored 1–5 on four axes. <see cref="Total"/> counts value twice because a haptic that doesn't change
/// the outcome is a gimmick, however good it feels.
/// </summary>
public sealed record UseCase(
    string Id, Segment Segment, string Title, string Who, string Moment, string Feel, string Why, string Devices,
    int Value, int Wow, int Ready, int Reach, string? PrototypeId = null)
{
    public const int MaxTotal = 25;

    public int Total => 2 * Value + Wow + Ready + Reach;
}

/// <summary>One row of a prototype's "What you feel" legend: what a waveform means on that page.</summary>
/// <param name="Sources">The bus sources (as the pulse monitor names them) whose pulses of this waveform the row explains. Its
/// meaning must cover every one, so a pulse added to a model can't go unexplained.</param>
/// <param name="With">A second waveform the row explains (Release, alongside Press).</param>
public sealed record LegendRow(Waveform Waveform, string Meaning, IReadOnlyList<string> Sources, Waveform With = Waveform.None)
{
    public IReadOnlyList<Waveform> Waveforms => With == Waveform.None ? [Waveform] : [Waveform, With];
}

/// <param name="Legend">What each waveform means on the page, in the order its "What you feel" card lists them. The page, the smoke
/// test and docs/HAPTIC-LANGUAGE.md all read it from here.</param>
public sealed record Prototype(string Id, Segment Segment, string Title, string Tagline, IReadOnlyList<LegendRow> Legend)
{
    /// <summary>The waveforms the prototype pulses: every one its legend explains.</summary>
    public IReadOnlyList<Waveform> Feels { get; } = Legend.SelectMany(row => row.Waveforms).ToArray();

    /// <summary>Every waveform and source the legend explains. The app's smoke test drives the page and checks it requests exactly
    /// these pairs and sends every listed waveform.</summary>
    public IReadOnlyList<(Waveform Waveform, string Source)> Claims { get; } =
        Legend.SelectMany(row => row.Waveforms.SelectMany(w => row.Sources.Select(source => (w, source)))).ToArray();

    public bool Explains(Waveform waveform, string source) => Claims.Contains((waveform, source));
}

public static class UseCases
{
    public static IReadOnlyList<(string Axis, string Question)> Rubric { get; } =
    [
        ("Value (×2)", "How much does feeling it improve the outcome: speed, accuracy, safety, confidence or access?"),
        ("Wow", "How strongly does it land in a 60-second demo?"),
        ("Ready", "Can it be built today on Surface with the Windows haptics APIs (touchpad, Slim Pen 2) and no custom hardware?"),
        ("Reach", "How many people or seats could use it?"),
    ];

    public static IReadOnlyList<Prototype> Prototypes { get; } =
    [
        new("dj", Segment.Consumer, "DJ Scratch", "Two decks, two tracks: feel the groove, the drum hits and the cue mark as you scratch",
        [
            new(Waveform.Hover, Invariant($"Groove grain: a light tick every {TurntableModel.GrainDegrees:0}° of travel, stronger when you move fast or the groove is loud"),
                ["turntable.scratch"]),
            new(Waveform.Align, "The cue sticker on each record's hook; a pitch fader landing on 0 %; the crossfader letting a deck in or out",
                ["turntable.scratch", "turntable.pitch", "turntable.crossfader"]),
            new(Waveform.Step, Invariant($"Each kick, snare, clap, tom and stab passing under the stylus; a pitch fader: every {TurntableModel.PitchDetent * 100:0} %"),
                ["turntable.scratch", "turntable.pitch"]),
            new(Waveform.Collide, "Changing direction mid-scratch", ["turntable.scratch"]),
            new(Waveform.Grow, "A motor starting", ["turntable.start"]),
            new(Waveform.Press, "A cut button going down (Release when it comes up)", ["turntable.cut"], Waveform.Release),
        ]),
        new("safe", Segment.Consumer, "Safe Cracker", "Find the combination by feel: the tumbler catches on one number",
        [
            new(Waveform.Step, "Each number on the dial: firmer every 5, firmest every 10", ["safe.dial"]),
            new(Waveform.Align, "The tumbler dropping into its gate: the right number, turning the right way", ["safe.dial"]),
            new(Waveform.Grow, "A wheel setting: turn back, or hold still, with the tumbler in its gate", ["safe.dial", "safe.wheel"]),
            new(Waveform.Success, "The handle turns and the door opens", ["safe.handle"]),
            new(Waveform.Error, "The handle won't budge, and the wheels reset", ["safe.handle"]),
        ]),
        new("fabric", Segment.Consumer, "Feel the Fabric", "Brush six fabrics before you buy: corduroy, denim, cable knit, leather, velvet, silk",
        [
            new(Waveform.Step, "Corduroy: a firm Step on every rib you cross, and nothing along them", ["fabric.corduroy"]),
            new(Waveform.Hover, "Denim's twill, cable knit's purl rows, leather's creases, velvet against the nap, silk's faint whisper",
                ["fabric.denim", "fabric.cableknit", "fabric.leather", "fabric.velvet", "fabric.silk"]),
            new(Waveform.Collide, "Cable knit: the edges and twists of each cable", ["fabric.cableknit"]),
            new(Waveform.Success, "Added to your bag", ["fabric.bag"]),
        ]),
        new("radiology", Segment.Commercial, "Feel the Finding", "Scroll a CT stack and feel where the AI flagged a nodule",
        [
            new(Waveform.Step, "Each slice as it arrives while you read slowly; firmer inside a flagged slab", ["scan.scroll"]),
            new(Waveform.Grow, "Entering a slab the AI flagged", ["scan.scroll"]),
            new(Waveform.Align, "A finding's center slice, at any speed; window and level landing on a preset", ["scan.scroll", "scan.window"]),
            new(Waveform.Collide, "Pushing past the first or last slice", ["scan.scroll"]),
            new(Waveform.Success, "Challenge: stopped on the center slice", ["scan.challenge"]),
        ]),
        new("trading", Segment.Commercial, "Trading Desk", "Risk limits you can feel on the order ticket and levels you can feel on the chart",
        [
            new(Waveform.Hover, "Each bar the crosshair passes, stronger the wider its range", ["trading.chart"]),
            new(Waveform.Align, Invariant($"A bar testing support or resistance; the {OrderTicket.SoftLimit:N0} share desk limit; the limit landing on last"),
                ["trading.chart", "ticket.quantity", "ticket.offset"]),
            new(Waveform.Grow, "The news bar; Send arming as you hold", ["trading.chart", "ticket.hold"]),
            new(Waveform.Step, Invariant($"Every {OrderTicket.QuantityStep:N0} shares (firmer past the desk limit) and every {OrderTicket.OffsetStep:0} bps of limit"),
                ["ticket.quantity", "ticket.offset"]),
            new(Waveform.Collide, Invariant($"Pushing against the {OrderTicket.HardLimit:N0} share hard limit"), ["ticket.quantity"]),
            new(Waveform.Success, "The order passed the risk checks and routed", ["ticket.send"]),
            new(Waveform.Error, "Blocked by a risk check, or a typed quantity refused", ["ticket.send", "ticket.typed"]),
        ]),
        new("layout", Segment.Commercial, "Precision Layout", "Place machines on a factory floor: guides, collisions and clearances by feel",
        [
            new(Waveform.Grow, "Picking a machine up", ["layout.pickup"]),
            new(Waveform.Align, "A smart guide engaging: in line with another machine, a column line or an aisle edge; and a turn landing on 0°, 90°, 180° or 270°",
                ["layout.drag", "layout.rotate"]),
            new(Waveform.Collide, "Contact with a wall, a column or a machine (it then slides along); softer as a service clearance is breached, its own or another machine's; a turn that's refused, with the reason shown",
                ["layout.drag", "layout.rotate"]),
            new(Waveform.Hover, "Entering a bay", ["layout.drag"]),
            new(Waveform.Step, Invariant($"Every {LayoutModel.RotationDetent:0}° of a turn"), ["layout.rotate"]),
            new(Waveform.Success, "Dropped somewhere valid", ["layout.drop"]),
            new(Waveform.Error, "Dropped where it breaks a rule: it springs back, and the reason is shown", ["layout.drop"]),
        ]),
    ];

    private const string Pad = "Haptic touchpad";
    private const string PadPen = "Haptic touchpad, Slim Pen 2";

    public static IReadOnlyList<UseCase> All { get; } =
    [
        // Consumer
        new("dj", Segment.Consumer, "DJ scratch deck",
            "Hobby DJs, music fans, anyone at the demo table",
            "Scratching a record: finding the start of a sample and the drum hits by feel while your eyes are on the crowd and the fader",
            "Hover grains as the groove passes the needle (denser and stronger in loud passages), Step on each kick, snare and stab, Align on the cue mark, Collide on each change of direction; Step detents on the pitch fader with Align at 0%, Align as the crossfader lets a deck in or out, Press and Release on the cut buttons",
            "The cue point is where scratching lives; feeling it lets you hit it without looking, the way a DJ feels a sticker on real vinyl",
            Pad + ", mouse wheel", 5, 5, 5, 4, "dj"),
        new("safe", Segment.Consumer, "Mechanism puzzles: crack the safe",
            "Puzzle, escape-room and adventure gamers; families",
            "Turning a dial and feeling for the one number where the tumbler catches",
            "Step per number (firmer every 5 and 10), Align when the gate lines up, Grow when a wheel sets, Success when the door opens, Error on a wrong pull",
            "Haptics become the game mechanic rather than decoration: the only way to win is to feel it",
            Pad + ", mouse wheel, keyboard", 5, 4, 5, 4, "safe"),
        new("fabric", Segment.Consumer, "Feel the fabric before you buy",
            "Online shoppers; apparel and home-furnishing retailers",
            "Brushing a fingertip across a swatch on the product page",
            "Distance-driven textures generated from each weave: corduroy ridges only across the wale, denim twill, cable-knit columns, pebbled leather, velvet only against the nap, silk almost silent; Success on add to bag",
            "Texture is what a product photo can't show; even a hint of it gives shoppers more to go on before they buy",
            PadPen, 4, 5, 4, 5, "fabric"),
        new("accessibility", Segment.Consumer, "Eyes-free navigation",
            "People who are blind or have low vision; screen-reader users",
            "Moving through lists, tables and sliders without waiting for speech to catch up",
            "Step per item, Align on headings and landmarks, Collide at the ends of a list, Error when an action isn't available",
            "A fast, private channel alongside speech that says where you are; it adds to the screen reader rather than replacing it",
            PadPen, 5, 3, 4, 3),
        new("creator", Segment.Consumer, "Creator editing: snap to guides",
            "Photographers, designers, video creators",
            "Dragging layers, crops and keyframes onto guides, centers and frame boundaries",
            "Align when a new guide engages (only when slowing down), Step per frame or pixel when nudging, Collide at the canvas edge",
            "The snap is felt the moment it happens, so precise placement doesn't need a zoom-in to check",
            PadPen, 4, 3, 5, 4),
        new("pen-grain", Segment.Consumer, "Pen on paper",
            "Note-takers, sketchers, students",
            "Writing and sketching with different tools",
            "Ink, Pencil, Marker and Brush continuous waveforms while the pen is down; Eraser while erasing; Click when a lasso closes",
            "Friction cues help handwriting control and make digital ink feel like a tool rather than glass",
            "Slim Pen 2", 4, 4, 4, 4),
        new("music", Segment.Consumer, "Music making: grids and knobs",
            "Bedroom producers, music students",
            "Programming a step sequencer and turning virtual knobs while listening",
            "Step per grid cell and knob detent, Align at center pan and unity gain, Hover on each beat while scrubbing, Collide at a knob's end stop",
            "Knobs with detents can be set by feel with eyes and ears on the music, like hardware",
            PadPen, 4, 4, 4, 3),
        new("kids", Segment.Consumer, "Kids: tracing and counting",
            "Early learners, parents, teachers",
            "Tracing letters and numbers; counting objects",
            "Hover texture while on the stroke, Collide when drifting off it, Step per object counted, Success on finishing",
            "Touch reinforces shape and number alongside sight and sound",
            "Slim Pen 2, haptic touchpad", 4, 4, 4, 3),
        new("board-games", Segment.Consumer, "Board, card and dice games",
            "Casual and family gamers",
            "Rolling dice, dealing and stacking cards, moving tokens",
            "Collide as dice bounce off the rail, Step per card dealt, Align when a card snaps onto a pile, Success on a win",
            "Physical games are physical; the table's feel is half the fun",
            Pad, 3, 4, 5, 4),
        new("racing", Segment.Consumer, "Racing and sports games",
            "Laptop gamers without a controller",
            "Running over kerbs, shifting gears, contact with another car",
            "Hover grains on rumble strips, Step per gear shift, Collide on contact",
            "Controller-style feedback from the laptop's built-in input",
            Pad + ", controllers", 3, 4, 3, 5),
        new("scrolling", Segment.Consumer, "Scrolling landmarks",
            "Everyone who reads long pages",
            "Flicking through long documents, feeds and settings",
            "Step at section boundaries (only when scrolling slowly), Align on the 'you were here' marker, Collide at the top and bottom",
            "Where you are in a long scroll without reading it",
            Pad, 3, 2, 5, 5),
        new("window-snap", Segment.Consumer, "Window snapping and drag-and-drop",
            "Everyone",
            "Dragging a window to a snap zone or a file onto a folder",
            "Hover over a valid drop target, Align when a snap layout engages, Error when the drop isn't allowed",
            "Confirms the drop before you let go",
            Pad, 3, 2, 5, 5),
        new("rhythm", Segment.Consumer, "Rhythm games",
            "Rhythm and music game players",
            "Hitting notes in time",
            "Align on each hit inside the timing window, a lighter Hover on near misses, Success on a full combo",
            "Timing feedback lands faster than a visual judgment",
            Pad, 3, 4, 4, 4),
        new("breathing", Segment.Consumer, "Breathing pacer",
            "Anyone winding down; wellness apps",
            "Following paced breathing with eyes closed while slowly tracing the touchpad",
            "Grow at each inhale and Release at each exhale, only while your finger is moving",
            "A pacer you can follow without watching a screen",
            Pad, 3, 3, 5, 3),
        new("maps", Segment.Consumer, "Maps: borders and contours",
            "Travelers, hikers, students",
            "Exploring a map with a fingertip",
            "Step per contour line (closer together where it's steeper), Collide at borders, Align on points of interest",
            "You can feel how steep the terrain is",
            PadPen, 3, 4, 4, 3),
        new("text-selection", Segment.Consumer, "Text selection by feel",
            "Everyone who edits text",
            "Extending a selection a word or a sentence at a time",
            "Step per word, Align at sentence and paragraph ends, Collide at the end of the document",
            "Precise selection without squinting at the caret",
            PadPen, 3, 2, 3, 5),
        new("smart-home", Segment.Consumer, "Smart home dials",
            "Home owners",
            "Setting the thermostat or dimming lights from a dashboard",
            "Step per degree or percent, Align at the scheduled setpoint, Collide at the limits, Success on save",
            "Feels like a real dial; set it without reading the number",
            Pad, 3, 3, 4, 3),
        new("photo-culling", Segment.Consumer, "Photo culling",
            "Photographers",
            "Flicking through hundreds of shots to pick the keepers",
            "Step per photo, Align on shots the AI rates sharp, Grow at the end of a burst",
            "Keepers stand out by feel while you scan",
            Pad, 3, 3, 4, 3),
        new("ebooks", Segment.Consumer, "E-books and comics",
            "Readers",
            "Turning pages and scrubbing through chapters",
            "Release on a page turn, Step per chapter when scrubbing, Collide at the end",
            "A sense of place in a book",
            PadPen, 2, 3, 5, 4),
        new("video-call", Segment.Consumer, "Video-call controls",
            "People on calls",
            "Toggling mute and the camera, raising a hand",
            "Press on mute and Release on unmute, Align when your hand is raised",
            "Confirms the state of your mic without looking for the icon",
            Pad, 3, 2, 3, 4),
        new("focus", Segment.Consumer, "Focus timers",
            "Students, knowledge workers",
            "Setting a focus timer by spinning a dial",
            "Step per minute, Align at 25 and 50 minutes, Success on start",
            "A quick, satisfying ritual that starts the focus block",
            Pad, 2, 2, 4, 5),
        new("pets", Segment.Consumer, "Virtual pets",
            "Kids and casual gamers",
            "Stroking and playing with a virtual pet",
            "Hover texture while stroking with the fur (rougher against it), Grow when the pet is happy",
            "Delight; the pet responds to touch",
            PadPen, 2, 4, 4, 3),
        new("configurator", Segment.Consumer, "Product configurators",
            "Shoppers customizing cars, furniture and PCs",
            "Turning a 3D model and swapping options",
            "Step per option, Align at the default views, Hover on material swatches",
            "Configuring feels tactile, not like filling in a form",
            Pad, 2, 4, 4, 3),
        new("language", Segment.Consumer, "Language rhythm",
            "Language learners",
            "Practicing syllables and stress",
            "Step per syllable as you scrub through a word, Align on the stressed syllable",
            "Stress patterns you can feel, not just hear",
            PadPen, 3, 3, 3, 2),
        new("rehab", Segment.Consumer, "Hand-rehab exercises",
            "People doing fine-motor therapy at home",
            "Tracing prescribed paths and repetitions",
            "Hover texture on the path, Collide when drifting off it, Step per repetition, Success at the end of a set",
            "Feedback on every repetition, even with no therapist in the room",
            PadPen, 3, 2, 3, 2),

        // Commercial
        new("radiology", Segment.Commercial, "Medical imaging: feel the finding",
            "Radiologists; imaging-AI and PACS vendors",
            "Scrolling a CT stack at speed while an AI has flagged nodules",
            "Step per slice (only when scrolling slowly), Grow on entering a flagged slab, Align at the finding's center slice, Collide at the ends of the stack; Align when window/level lands on a preset",
            "Eyes stay on the anatomy while the AI's findings are felt rather than drawn over the image",
            PadPen, 5, 5, 4, 4, "radiology"),
        new("trading", Segment.Commercial, "Trading: risk you can feel",
            "Traders, desk heads, risk officers",
            "Sizing an order and scrubbing the tape",
            "Step per 1,000 shares (firmer past the desk limit), Align at the limit, Collide at the hard limit; Align on bars that test support or resistance; hold-to-send with Grow, then Success or Error",
            "Limits become physical, so an oversized order is felt before it is sent",
            Pad, 5, 4, 5, 3, "trading"),
        new("layout", Segment.Commercial, "CAD and factory layout",
            "Industrial engineers, facility planners, CAD users",
            "Placing machines on a floor plan with clearances, aisles and columns",
            "Grow on pickup, Align when a new guide engages (slow moves only), Collide on contact, a soft Collide when the service clearance runs into something, Hover entering a bay, Step and Align on rotation, Success or Error on drop",
            "Precise placement without zooming in, and collisions felt the instant they happen",
            PadPen, 4, 4, 5, 5, "layout"),
        new("ehr-dose", Segment.Commercial, "EHR medication dosing",
            "Physicians, pharmacists, nurses",
            "Entering a dose in an order",
            "Step per unit, firmer above the usual range, Collide at the maximum safe dose, Error on an order outside protocol",
            "The limit is felt at the moment of entry, alongside alerts that are easy to click past",
            Pad, 5, 3, 5, 3),
        new("video-timeline", Segment.Commercial, "Video and broadcast timelines",
            "Editors, broadcast operators",
            "Scrubbing to cuts, markers and frame boundaries",
            "Step per frame when jogging, Align on cuts and markers, Collide at clip ends",
            "Frame-accurate edits by feel, like a jog wheel",
            PadPen, 4, 4, 5, 4),
        new("hmi-setpoints", Segment.Commercial, "Industrial HMI setpoints",
            "Plant and process operators",
            "Adjusting a temperature, pressure or line speed on a control screen",
            "Step per increment, Align at the recipe setpoint, Collide at the engineering limit, hold-to-confirm with Grow then Success",
            "Safer setpoint changes: limits and the recipe value are felt",
            Pad, 5, 3, 4, 3),
        new("workplace-accessibility", Segment.Commercial, "Accessibility at work",
            "Employees who are blind or have low vision",
            "Navigating spreadsheets, forms and dashboards",
            "Step per cell, Align on headers, Collide at table edges, Error on invalid input",
            "Productivity and inclusion: structure is felt as well as heard",
            PadPen, 5, 3, 4, 3),
        new("bi-scrub", Segment.Commercial, "BI dashboards: scrub the data",
            "Analysts and executives",
            "Scrubbing a time series on a dashboard",
            "Hover per data point scaled by its change, Align on anomalies and targets, Collide at the ends (the Trading Desk chart shows this)",
            "Anomalies are felt during a sweep, before they are read",
            Pad, 4, 3, 5, 4),
        new("audio-post", Segment.Commercial, "Audio post and mixing",
            "Audio engineers, podcast producers",
            "Riding faders and EQ knobs; scrubbing waveforms",
            "Step per dB, Align at 0 dB, Collide at the limit, Hover grains on transients while scrubbing",
            "A console's feel on a laptop; ears stay on the mix",
            Pad, 4, 4, 5, 3),
        new("agent-activity", Segment.Commercial, "AI agent activity cues",
            "Knowledge workers using AI agents",
            "An agent you started picks up a task, finishes or needs approval",
            "Grow when an agent you launched starts a step, Success when it finishes, Align on its suggestion as you reach it (only while you're using the touchpad)",
            "Awareness of background AI work without another notification",
            Pad, 3, 4, 5, 5),
        new("teleoperation", Segment.Commercial, "Teleoperation and robotics",
            "Robot operators, remote-inspection crews",
            "Driving a robot arm or crawler near obstacles",
            "Collide at proximity thresholds, Hover texture scaled by contact force, Align at a waypoint",
            "Contact is felt remotely",
            Pad + ", controllers", 5, 5, 2, 2),
        new("bim-clash", Segment.Commercial, "BIM clash detection",
            "Architects, MEP engineers",
            "Routing ducts and pipes through a building model",
            "Collide at a clash, Align on grid lines and levels, Step per increment when nudging",
            "Clashes are felt as you route, not found in a report later",
            PadPen, 4, 4, 4, 3),
        new("soc-timeline", Segment.Commercial, "Security operations timelines",
            "SOC analysts",
            "Scrubbing an incident timeline",
            "Step per event (when slow), Align on high-severity alerts, Grow on entering a correlated attack chain",
            "Key events stand out while scanning thousands",
            Pad, 4, 3, 4, 3),
        new("gis", Segment.Commercial, "GIS and utility networks",
            "Utility planners, field engineers",
            "Tracing a pipe or cable network on a map",
            "Step at each asset, Align at junctions, Collide at service-area boundaries, Error at a break in the network",
            "Connectivity is felt while tracing",
            PadPen, 4, 3, 4, 3),
        new("spreadsheets", Segment.Commercial, "Spreadsheets",
            "Everyone in finance and operations",
            "Selecting ranges and dragging fills",
            "Step per row or column, Align at totals and table edges, Collide at the edge of the data",
            "Fewer off-by-one selections",
            Pad, 3, 2, 5, 5),
        new("whiteboard", Segment.Commercial, "Whiteboards and presentations",
            "Presenters, teachers, facilitators",
            "Arranging slides and sticky notes",
            "Align on smart guides, Step per slide while scrubbing, Collide at the slide edge",
            "Tidy layouts without fiddling",
            PadPen, 3, 3, 5, 4),
        new("logistics", Segment.Commercial, "Logistics dispatch",
            "Dispatchers, planners",
            "Dragging loads onto trucks and time slots",
            "Hover over a feasible slot, Collide at capacity, Error on an infeasible drop, Success on assignment",
            "Constraints are felt during the drag",
            Pad, 4, 4, 3, 2),
        new("contact-center", Segment.Commercial, "Contact-center next best action",
            "Customer-service agents",
            "Working a case while an AI suggests next steps",
            "Align as you reach the suggested action, Step per suggestion while scrolling, Success on wrap-up",
            "Guidance without another pop-up",
            Pad, 3, 3, 4, 4),
        new("training-sim", Segment.Commercial, "Training and procedure simulation",
            "Technicians and operators in training",
            "Practicing a procedure with switches and valves",
            "Step per switch detent, Collide at stops, Error on an out-of-order step, Success on completion",
            "Muscle memory before touching the real equipment",
            Pad, 4, 4, 3, 2),
        new("education-sims", Segment.Commercial, "STEM education simulations",
            "Students and teachers",
            "Exploring physics and chemistry simulations",
            "Grow with force, Collide on impacts, Step per unit on parameter sliders",
            "Concepts like force and resistance are felt",
            PadPen, 3, 3, 4, 4),
        new("retail-pos", Segment.Commercial, "Retail point of sale",
            "Store associates",
            "Ringing up items and applying discounts",
            "Align as each line item is added, Step per quantity, Collide at the discount limit, Success on payment",
            "Confirmation while looking at the customer",
            Pad, 3, 2, 4, 4),
        new("legal-review", Segment.Commercial, "Legal and contract review",
            "Lawyers, paralegals",
            "Scrolling long contracts and redlines",
            "Step at each clause, Align on clauses the AI flags as risky, Collide at the end",
            "Flagged clauses aren't scrolled past",
            PadPen, 3, 2, 4, 4),
        new("field-inspection", Segment.Commercial, "Field inspection",
            "Inspectors with rugged tablets",
            "Completing checklists on site",
            "Step per checklist item, Error on a missing required field, Success on submit",
            "Confirmation in noisy, bright places where screens and sounds are hard to follow",
            PadPen, 3, 2, 4, 3),
        new("lab-plates", Segment.Commercial, "Lab plate maps",
            "Lab scientists",
            "Mapping samples onto a 96- or 384-well plate",
            "Step per well, Align at row and column ends, Collide on a well already used, Error on a layout rule",
            "Fewer mis-pipetted plates",
            PadPen, 3, 3, 4, 2),
        new("auto-design", Segment.Commercial, "Automotive design review",
            "Automotive and industrial designers",
            "Judging surface curvature and materials",
            "Hover texture tracking curvature, Step at curvature breaks",
            "Surface quality is felt as well as seen",
            PadPen, 3, 5, 2, 2),
    ];

    /// <summary>A segment's use cases, best first: by total, then value, then reach, then the order above.</summary>
    public static IReadOnlyList<UseCase> Ranked(Segment segment) => All
        .Select((u, i) => (Case: u, Order: i))
        .Where(x => x.Case.Segment == segment)
        .OrderByDescending(x => x.Case.Total)
        .ThenByDescending(x => x.Case.Value)
        .ThenByDescending(x => x.Case.Reach)
        .ThenBy(x => x.Order)
        .Select(x => x.Case)
        .ToList();

    public static Prototype? PrototypeFor(UseCase useCase) => Prototypes.FirstOrDefault(p => p.Id == useCase.PrototypeId);

    /// <summary>docs/USE-CASES.md, generated from the data above.</summary>
    public static string Markdown()
    {
        var md = new StringBuilder();
        md.AppendLine("# Haptics use cases: top 25 consumer and top 25 commercial");
        md.AppendLine();
        md.AppendLine("> Generated from `src/HapticsShowcase.Core/Catalog/UseCases.cs` by `tests/HapticsShowcase.Tests --write-docs`. Edit the data, not this file.");
        md.AppendLine();
        md.AppendLine("Each use case is scored 1 to 5 on four axes. **Score = 2 × Value + Wow + Ready + Reach** (out of 25). Value counts twice because a haptic that doesn't change the outcome is a gimmick, however good it feels. Ties go to higher Value, then higher Reach.");
        md.AppendLine();
        md.AppendLine("| Axis | Question |");
        md.AppendLine("|---|---|");
        foreach (var (axis, question) in Rubric) md.AppendLine($"| {axis} | {question} |");
        md.AppendLine();
        md.AppendLine("Waveform names are the Windows haptics vocabulary (`InputHapticsManager`, `KnownSimpleHapticsControllerWaveforms`); see [HAPTIC-LANGUAGE.md](HAPTIC-LANGUAGE.md). The top three in each segment are built as working prototypes in the app.");
        foreach (var segment in Enum.GetValues<Segment>())
        {
            var ranked = Ranked(segment);
            md.AppendLine();
            md.AppendLine($"## {segment}");
            md.AppendLine();
            md.AppendLine("| # | Use case | Who | Value | Wow | Ready | Reach | Score | Prototype |");
            md.AppendLine("|---:|---|---|:-:|:-:|:-:|:-:|:-:|---|");
            for (int i = 0; i < ranked.Count; i++)
            {
                var u = ranked[i];
                string proto = PrototypeFor(u) is { } p ? $"**{p.Title}**" : "";
                md.AppendLine($"| {i + 1} | {u.Title} | {u.Who} | {u.Value} | {u.Wow} | {u.Ready} | {u.Reach} | **{u.Total}** | {proto} |");
            }
            md.AppendLine();
            md.AppendLine($"### {segment} details");
            for (int i = 0; i < ranked.Count; i++)
            {
                var u = ranked[i];
                md.AppendLine();
                md.AppendLine($"**{i + 1}. {u.Title}** ({u.Total}/{UseCase.MaxTotal}{(PrototypeFor(u) is { } p ? $", prototype: {p.Title}" : "")})");
                md.AppendLine();
                md.AppendLine($"- **The moment:** {u.Moment}.");
                md.AppendLine($"- **What you feel:** {u.Feel}.");
                md.AppendLine($"- **Why it matters:** {u.Why}.");
                md.AppendLine($"- **Devices:** {u.Devices}.");
            }
        }
        return md.ToString().Replace("\r\n", "\n");
    }
}
