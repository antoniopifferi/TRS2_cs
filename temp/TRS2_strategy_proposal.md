# TRS2 | A migration strategy for the laboratory

**Proposal for discussion · 26 December 2026 · No changes adopted**

Review of [TRS / SwabAP](https://github.com/antoniopifferi/TRS/tree/6db51d84ce0e57332b7be753f9b5b1e447ba1556) and [TRS2_cs / main](https://github.com/antoniopifferi/TRS2_cs/tree/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e).

## 1. Keep the experiment model. Rework the run.

Keep the C# application. Replace the part that coordinates movement, optimisation, acquisition and saving. Test it on three complete experiments.

Over 30 years, more than 100 users have operated more than 30 instruments with TRS. Keep their experimental vocabulary. Make it easy for one maintainer working with AI to add a driver or a scan without disturbing the rest of the system.

### What counts as a completed migration

One Windows x64 program runs representative spatial, temporal and wavelength measurements. A new actuator, acquisition board or scan pattern can be added without editing unrelated code. Keep TRS on other setups.

Keep C#, .NET 10, WPF and Visual Studio. Use one acquisition instrument per run, with multiple detector channels and actuators as needed. Keep Loop 1 outermost and Loop 5 innermost.

### Three choices

| Approach | Benefit | Cost and judgement |
| --- | --- | --- |
| Extend the present code | Quickest route to another driver. The existing controls and simulators remain useful. | More features would depend on mutable settings, shared flags and uncertain timing. Too much accumulated risk. |
| Replace the run core in stages | Keep the useful C# work. Make timing, position and data ownership explicit before adding drivers. | Requires a temporary comparison path and retesting. **Recommended.** Each stage ends in a usable experiment or a specific test. |
| Start over in C# | Maximum freedom to redesign every boundary at once. | Repeats the GUI, simulator and device work. Reconsider only if the replacement core cannot work with these parts without widespread edits. |

### Changes to the 25 December plan

Keep the frozen settings, acquisition record, simulator tests, generic kernel and restrained GUI. Bring continuous acquisition forward. Make Trim a reusable experiment operation. Give NKT a place in the first group. Move legacy .DAT support to an optional exporter. Retire the requirement to replace every setup.

> **The first test is scientific.** Can we run an attenuation scan and a continuous time series through one small kernel, with trustworthy timing in both? Resolve this before porting a catalogue of boards.

**Sources**  
[strategy.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/strategy.md) · [architecture.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/architecture.md) · [port-map.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/port-map.md) · [rules.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/rules.md) · [C# project](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/TRS2_cs.csproj)

## 2. What the two programs teach us

TRS has already solved the problem of describing many experiments in a common language. TRS2 has begun separating the devices. The most important unfinished work is connecting the two reliably.

### TRS in C · SwabAP

**Preserve the behaviour.** KernelGen separates deciding what happens from executing it. Five ordered loops, independent actuator mappings, position tables, optional breaks and Trim before or after a break explain much of the flexibility that users value. CompleteParmS resolves scan parameters before the experiment.

**Retire the coupling.** The 12,639-line Measure.c dispatches device types separately for opening, moving, stopping, reading and closing. SC1000 reinitialisation and DMD commands appear inside the general kernel. AutoTrim also knows specific boards and updates the GUI. A local change can therefore alter an unrelated experiment.

### TRS2 in C# · main

**Keep the working structure.** Run.Measure is short and has a cleanup path. Step separates starting a move from waiting. The ROI calculations, JSON settings, TEST and DOS simulators, Swabian real and virtual paths, and familiar WPF pages are useful starting points.

| Finding in the reviewed source | Consequence for the strategy |
| --- | --- |
| Run starts the SPC on the first pass. The producer queues histograms. CopyNext reads the oldest one without its acquisition context. | A plausible curve can belong to the previous position. Treat identity and timing as the first scientific acceptance test. |
| Step.WaitPos reports a stall and breaks out of its wait. Go can clamp the requested target. | Neither event establishes that the requested position was reached. Reject invalid plans and make failed settling stop a normal scan. |
| Run reads live Set values. Step indexes the assigned loop even for an unassigned axis. Direction and Invert are incomplete. | Freeze and validate once. Separate the order of visits from the physical value. Allow a Trim-only actuator with no scan loop. |
| CheckTrim validates a region, but Loop never optimises. Plot and text use synchronous WPF calls. | A settings page is weak evidence of a working feature. Verify complete runs with a slow display and with no display. |

**Current coverage.** The C# registry offers SWAB, TEST and DOS acquisition plus MICRO and TEST actuators. Of the seven priorities, only Swabian has a driver entry today. The project still lists AnyCPU and x86 alongside x64. Qualify an explicit x64 build before testing vendor libraries.

**Scope of evidence.** Static review of the published revisions and their notes. No local build, simulator run, hardware trial or analysis-file comparison was performed in this review.

**Sources**  
[KernelGen and DecideAction](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L678-L1161) · [Step dispatch](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L7171-L7567) · [AutoTrim](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L5813-L6049) · [Run](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs) · [Step](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Step.cs#L29-L125) · [Spc](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Spc.cs#L21-L62) · [Data](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Data.cs#L38-L54) · [DisplayPage](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/gui/pages/DisplayPage.xaml.cs#L149-L199) · [Roi](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Roi.cs) · [SpcDos](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcDos.cs)

## 3. One kernel, two ways to extend it

A device changes how TRS2 performs an operation. A measurement scheme changes when it performs that operation. Keep those decisions in different places.

### Keep the normal measurement readable

**Prepare.** WPF edits settings. Before touching the hardware, resolve them into one validated run plan with named axes, units, limits, loop values, positions, timing and file policy. Keep progress, cancellation and actual positions in a separate run object. Permit one active run.

**Decide.** Keep DecideAction. Return the moves, Trim, breaks and acquisition for the next point or group. Preview the same decisions without hardware, leaving feedback outcomes open. Avoid adding global flags for each new scheme.

**Execute.** One coordinator owns the run. It applies the moves, verifies readiness, runs any Trim or break in the requested order, acquires and records the result. It finishes or aborts through a common cleanup path. Decisions never mention a manufacturer.

**Setup and experiment.** Bind names such as X, Y and attenuation to controllers in a setup. Assign them to loops or Trim in the experiment. A loop can run zero, one or several Steps.

### Three experiments that should look familiar

| Experiment | What the operator specifies | What changes in the program |
| --- | --- | --- |
| 2D raster | Loop 4 is Y. Loop 5 is X. Reverse X on alternate rows. | An ordinary loop option. Save visit number and physical X independently. No specialised XY kernel. |
| Wavelength scan | Set wavelength. Trim attenuation to an ROI count rate. Measure at each wavelength. | A Step and a bounded Trim when the loop advances. The optimiser can also work with a different actuator. |
| Time series | Hold the setting fixed and acquire adjacent time windows. | One continuous acquisition request. The device supplies time boundaries. The GUI may update less often. |

### Where a genuinely new scheme belongs

Try a reference every tenth wavelength. If ordinary loops cannot express it, add a small C# routine to request a reference, restore the sample path and resume. Reuse the same execution and cleanup. Label each record as reference or sample.

> **Keep the C# modest.** Use ordinary methods, small records and a few device contracts. Keep useful base classes. Add an interface when two implementations really differ. No script language, plug-in loader, service container or general workflow editor.

**Sources**  
[Loop and Trim order](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L685-L755) · [Current loop](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs#L60-L81) · [Decision logic](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs#L161-L220) · [Loop and Trim settings](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Set.cs#L132-L189) · [architecture.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/architecture.md)

## 4. Which position produced this curve?

The relevant moment is when photons were collected. By the time the program reads the queue, the actuator may be somewhere else.

**Illustrative timing.** An exposure at A lasts 100 ms. A move and settling take 200 ms. In a free-running queue, the next frame can span 100–200 ms, during movement. B is ready at 300 ms. Its first valid exposure runs from 300–400 ms. These are illustrative times only.

At 300 ms the instrument has reached B. The next unread histogram may cover 100 to 200 ms, when it was moving. Emptying the queue at 300 ms also leaves the question of an exposure already in progress. Require a known exposure boundary.

### Two acquisition requests cover the initial scope

**Settled point or burst.** After all required moves and settling, request exactly the intended exposures. End the group before a change of state, Trim, pause or operator intervention. Give every group an identity. A preview or Trim trial can never supply the next sample.

**Continuous series.** Collect one uninterrupted stream over the requested interval and divide it using device times or markers. Demand evidence of coverage for the particular board, mode and rate. A long series of software restarts, even in a fast background task, gives no such guarantee.

### Separate continuous acquisition from continuous motion

Qualify a stationary series first. For deliberate motion, link each window to measured positions or to labelled estimates with known uncertainty. Store a commanded position as such when readback is unavailable.

A gap-free claim concerns missing time between windows. Detector dead time, lost input events and delayed display are separate quantities. Check known periodic markers, frame sequence, elapsed capture time and device loss flags. Report the resolution of the test.

**Bound every wait.** On a fault, stop acquisition and motion, preserve complete records and report cleanup failures. Return home only when the setup and outcome call for it.

> **Each driver declares its supported modes.** Refuse an unsupported continuous request before starting. Never silently substitute repeated point acquisitions. Swabian marker sequences and MultiHarp T3 are candidates to test.

**Sources**  
[Run](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs#L180-L207) · [Spc](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Spc.cs#L50-L61) · [Data](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Data.cs#L48-L54) · [SpcSwab](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcSwab.cs#L158-L226) · [MultiHarp flow](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L4030-L4104) · [Swabian measurement timing](https://www.swabianinstruments.com/static/documentation/TimeTagger/api/measurements/common_methods.html) · [Swabian marker sequences](https://www.swabianinstruments.com/static/documentation/TimeTagger/api/measurements/time_histograms.html) · [PicoQuant MultiHarp 150 example](https://www.picoquant.com/wp-content/uploads/datasheet-multiharp-150.pdf#page=2)

## 5. Seven device families, one application

Expose the quantity the experiment controls. A switch channel, wavelength and position can all be Steps, even though only one behaves like a motor.

### One registration per device type

A single list supplies driver creation and GUI choices. Add a driver, one registration, its tests and any essential settings. Keep vendor calls together. Change the general kernel only for a new experimental requirement that can be described without the device name.

Share a physical connection when several axes use one controller. A Step accepts a target and reports readiness. Position readback, speed control and continuous travel are optional. A timed settling delay can establish a policy for proceeding, but it cannot prove the actual position.

| Priority device | What it tests | First evidence to obtain |
| --- | --- | --- |
| Swabian | Existing C# path. First candidate for the pilot. | Check histogram orientation, channel pair, capture duration and overflow. Test virtual replay, then the real unit. |
| MultiHarp | Second SPC. Tests whether the design really is generic. | Verify the x64 SDK on the lab PC. Compare ordinary histograms first. Qualify T3 streaming separately if selected. |
| Arduino | First actuated scan, subject to the installed firmware. | Establish command, acknowledgement, completion and stop behaviour. The C wait routine has its body commented out. |
| Leoni switch | A discrete Step with no assumed motor feedback. | Confirm channel map, switch-rate limit and settling on the actual unit. Verify the optical path independently. |
| NKT | Wavelength and power can be separate logical Steps. | Confirm model, units, limits and which quantities are used. Share one connection if both use the same controller. |
| PI | Feedback and settling on a motion axis. | Identify the controller. Prove a supported x64 or serial path, tolerance, stop and final position before a 2D trial. |
| SPC130 | An independent SPC family and an early compatibility check. | Verify the exact board and driver. Becker & Hickl distinguishes 32-bit SPCM32x64 from native SPCM64. Test the latter on the lab PC. |

**Scope.** Bring other devices back on demand. Leave the old geometry, alternative kernels and dormant hardware branches out. Use setup files for lab differences. A vendor library present in GitHub is not evidence that the hardware works.

**Sources**  
[Leoni](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L6644-L6663) · [Arduino](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L8439-L8467) · [PI](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L9350-L9436) · [NKT](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L9979-L10018) · [NKT quantities](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L10163-L10180) · [Run](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs#L126-L145) · [port-map.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/port-map.md) · [Becker & Hickl DLL manual, p. 3](https://www.becker-hickl.com/wp-content/uploads/2025/01/SPC-DLL-2023.pdf#page=3)

## 6. Keep the curve and its context together

The smallest useful result is a histogram with enough evidence to reconstruct what the instrument was doing. The same record can support Trim, storage, display and later analysis.

### A simple native run folder

**Run settings.** Save a readable, versioned JSON snapshot of the resolved plan including units, calibration references, detector mapping, device identities, software versions and clock source. Save resolved position tables or their contents so editing the original cannot alter the history.

**Acquisition records.** Append complete, identifiable blocks with the histogram, sequence and group numbers, loop indices, actual scan values, requested and observed settings, capture times, effective exposure and validity. Distinguish measured, inferred and unknown values. Keep raw tags optional.

**Run outcome.** Record completed, aborted or failed, with the last complete record and any loss flags. A reader must recover complete blocks after interruption and detect a truncated tail. Test write errors explicitly. Resolve filenames and permissions before any motion.

**Protect the acquisition path.** Start with simple writes for slow scans. For streaming, hand complete records to a bounded queue. Save every accepted record or signal a failed run. WPF takes only the latest display snapshot at a modest rate. A slow plot can skip a refresh, never a measurement.

### Keep .DAT as an optional export

The old FIT layout explicitly carries only Loops 3 to 5. The current C# writer has a minimal 256-byte header. Neither should define the new experiment model. Export after the run only if a real analysis workflow needs it. For a five-loop scan, split by outer indices with a mapping, or refuse a lossy conversion.

Validate with the actual analysis program. Check detector order, bins, units, timing and numerical results against a reference file. A file that opens but assigns a curve to the wrong wavelength fails.

### Make Trim a normal, reusable operation

Separate **what to optimise** from **how to search**. Start with one region of interest and a count-rate target using verified effective exposure. A bounded search proposes a Step target, waits, takes a trial and evaluates the result. Add width or another criterion only with a real example.

Record the trial purpose and outcome. Define bounds, maximum trials, time limit and the action on failure. By default stop on invalid data or failed convergence. A final scientific exposure follows a successful Trim. Keep control calculations independent of which ROI the GUI shows.

> **Consider an NKT wavelength scan.** Each new wavelength invokes Trim on an attenuator, then the inner loop takes a burst of measurements. The same search can later use another Step or a different ROI without changes to the acquisition driver.

**Sources**  
[FIT layout](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/MEASURE.H#L2074-L2134) · [Loop metadata](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L2049-L2084) · [Trim criteria](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L5992-L6045) · [Store](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Store.cs) · [Konst](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Konst.cs#L24-L29) · [Run](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Run.cs#L112-L124) · [Roi](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/core/Roi.cs)

## 7. Migrate by complete experiment

Each stage has a visible test of success. Keep production TRS available. Move a setup to TRS2 only after that setup has passed its own tests.

| Stage | Work to undertake in later chats | Exit evidence |
| --- | --- | --- |
| 0   Baseline | Describe one real run of each kind. Record the shortest window, rate, channel count, timing tolerance, expected output and recovery behaviour. Check x64 SDKs and controller models early. | Three short experiment descriptions and representative TRS files. Identify the first board with a credible continuous mode. Flag hardware dependencies. |
| 1   Simulation | Separate the run from WPF. Freeze settings. Add a deterministic source and actuator alongside TEST and DOS. Capture the old timing problem as a failing test. Preview the three scans. | A small C# test program shows the planned visits and reproduces the stale-frame risk. Editing the GUI no longer changes a run. |
| 2   Trusted points | Introduce the new coordinator, settled exposures, acquisition records, recoverable output and independent display. Use the existing Swabian path first if available. | The attenuation scan passes. Demonstrate a real stepped measurement with Arduino or the first available priority actuator. Stop, abort and rerun cleanly. |
| 3   Fast series | Qualify continuous stationary capture on one board. Bring MultiHarp forward if it offers the better proven mode. Start with marker or replay tests. | At the lab rate, show the requested coverage with no unexplained gaps or missing records. Deliberately overload the path and detect loss. |
| 4   Feedback | Add bounded Trim, manual positioning and breaks as needed. Exercise Leoni and NKT. Introduce the second SPC by this stage. | A wavelength scan converges or fails explicitly. Trials stay distinct from samples. The same scheme works on two acquisition boards, one at a time. |
| 5   Coverage | Complete PI, SPC130 and any remaining priority drivers. Prove a reversing 2D scan. Add .DAT export or motion during exposure where required. | All seven families have an explicit qualification status. A new scheme and driver pass the independent change tests in section 8. |
| 6   Adoption | Run a representative long experiment on each setup to be moved. Keep a working fallback and compare the results with the agreed reference. | Selected setups pass routine use. Any blocked priority device has an explicit decision. No obligation to archive TRS. |

**Use one chat per change.** Name the experiment and the acceptance test. Ask for the smallest change that passes it. Review which files changed and label the result as simulated, replayed or hardware-tested.

**Pilot assumption.** Start with Swabian and Arduino if available. Change the device order to suit the first experiment while keeping the early timing and data checks.

**Sources**  
[strategy.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/strategy.md) · [port-map.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/port-map.md) · [SpcTest](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcTest.cs) · [StepTest](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/step/StepTest.cs) · [SpcDos](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcDos.cs) · [SpcSwab](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcSwab.cs)

## 8. How to know the strategy worked

Judge progress by measurements that can be trusted and by how little unrelated code changes when the next experiment arrives.

### Acceptance tests for the laboratory

| Test | Pass condition |
| --- | --- |
| Point identity | Repeat the old 0 to 50 dB simulator scan in 10 dB steps. With 200 ms moves and 100 ms exposures, every accepted exposure lies inside its settled interval. Test the reverse order too. |
| Scan order | A 2 by 3 reversing raster visits X = 0, 1, 2 and then 2, 1, 0. Check all six records, both Y values and the saved visit order. Test Trim without a loop and invalid step sizes. |
| Scientific meaning | Use known inputs and repeat TRS runs to set tolerances before comparison. Check rates, peak, width, bin scale and channel assignment. Test Trim at success, limits and failure. |
| Continuity and load | Measure the fastest required series with known markers. Compare display on and off. Track gaps, missed events, queue occupancy and memory over 1 to 12 hours. Inject a slow writer and overflow. |
| Interruption | Test a stalled move, missing reply, disk full, abort during exposure and application close. No false success. Verify the setup-specific stop state, readable partial data and a clean second run. |
| Two small changes | Add a new simulated Step without changing the kernel or GUI list. Add interleaved references without changing drivers. Both pass the existing tests. |

### One decision that needs experimental intent

**Swabian CORR.** The active C constructor uses sync and signal. C# passes the same signal twice. Check whether each experiment needs cross-correlation or autocorrelation using two distinguishable signals. Name the mode explicitly and record the channel pair. A historical implementation cannot resolve that choice.

### Maintain the system over ten years

Keep one tested release and setup profile per installation, with driver versions and rollback instructions. Review .NET and vendor compatibility annually. Microsoft lists support for .NET 10 through 14 November 2028. Qualify the next supported LTS on a spare PC before then.

Future analysis and viewers can read the records. A remote device can implement a Step or SPC later. Store clock identity and timing quality now. Defer networking, extra sensors, White Rabbit integration and GUI redesign until a measurement requires them.

**Sources**  
[C correlation channels](https://github.com/antoniopifferi/TRS/blob/6db51d84ce0e57332b7be753f9b5b1e447ba1556/SOURCES/Measure.c#L3401-L3416) · [C# correlation channels](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/src/spc/SpcSwab.cs#L95-L111) · [strategy.md](https://github.com/antoniopifferi/TRS2_cs/blob/a7b78ce8fda56453cb3a4e03e6d63002ab36f17e/doc/strategy.md) · [Microsoft .NET lifecycle](https://dotnet.microsoft.com/en-us/platform/support/policy)
