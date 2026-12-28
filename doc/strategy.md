# TRS2 strategy

Plan for replacing TRS (ANSI C, LabWindows) with TRS2 (C#). Approved by Antonio on 25 Dec 2026, updated on 27 Dec 2026 (changes 1 and 4 done, change 2 low priority, change 11 added) and on 28 Dec 2026 (change 12 added, change 10 done on the simulators). It replaces the old "Phases" and "Status" of `architecture.md`.
This file says **why, what and in which order**. How things work is in `architecture.md`, what is ported in `port-map.md`, how to write code in `rules.md`.

## 1. Goal
- Replace TRS on every setup still in use, and run for at least 10 years.
- Keep the spirit of TRS: one readable kernel, five loops, generic devices, no ceremony, a plain GUI.
- First setup to move: **Swabian Time Tagger + steppers + Trim**.
- TRS stays untouched and in use until TRS2 has replaced it on each setup.

## 2. Assessment

### TRS
Reference version: branch `SwabAP` (30 Oct 2026). Its `Measure.c`, `MEASURE.H`, `Trs.c` and `TRS.h` are identical to the local ones.

| Good: keep it | Bad: leave it behind |
|---|---|
| `KernelGen`: the whole measurement in 88 lines, readable from top to bottom | Special cases inside the kernel (Mamm, SC1000, DMD, OMA, ADC...): about 70 of the 312 lines of `DecideAction` |
| `DecideAction`: first *decide*, then *do*. New features are new flags | One file of 12,639 lines. A new stepper means about 8 `switch` blocks to edit, plus header and GUI |
| Five generic loops: any device on any loop | One branch per setup: 23 branches, some with work never merged (`Solus_optode` 26 commits, `BinaryTrim` 19) |
| Same function names for every device (`Init`, `Move`, `Wait`, `TellPos`, `Close`) | `ErrHandler` shows a message and then goes on measuring |
| `CompleteParmS`: all parameters fixed at the start, in one structure `P` | Waits that can hang (a serial read without timeout, a position that must match exactly) |
| Position, Break and Trim files: simple text, flexible | GUI and measurement in one thread: slow display, Abort only when the GUI is read |
| `TEST` device: runs without hardware | 32-bit: almost all vendor DLLs in the repository are 32-bit |

### TRS2 today
About 2,000 lines of C# and 900 of XAML, versus about 15,000 lines of C.

| Good | To fix |
|---|---|
| `Run`: Init → Loop → Close, as readable as `KernelGen` | ~~Data and position can go out of step~~ (done, change 1) |
| `Step`: `Go` and `Wait` separated, no threads, stall and Abort handled | **Data files are not TRS files**: 256-byte header, almost empty (TRS: 764, plus 204 per curve) |
| A new device is one small class (`StepMicro` has 54 lines) | Settings are read live: editing a loop during a measurement can stop it with an error |
| Acquisition in the background, with a ring buffer | ~~Downward loops (First > Last) go up instead: 5→0 gives 5, 6, 7, 8, 9, 10~~ (done) |
| Errors stop the measurement, close everything, then show the message | ~~A stepper with Loop = NONE stops the measurement with an error~~ (done) |
| `SpcSimDos`: a realistic simulator, better than `TEST` in TRS | ~~Steppers do not return Home at the end~~ (done); the file tag is not increased |
| ROI table frozen at Init; results sent to the GUI by events | ~~`Err` and `Store` open Windows pop-ups from the core~~ (done, change 4) |
| Settings in readable JSON | The worker waits for every plot refresh |

Seen by running the real core classes on the simulators: the data/position problem, the settings edited during a run, the downward loop, the Loop = NONE error and the missing return to Home. The other points come from reading the code.

## 3. Architecture changes (actions)

| # | Action | Stage | Status |
|---|---|---|---|
| 1 | Acquire only when nothing moves | B | **done** (27 Dec 2026), to test on hardware |
| 2 | One frozen copy of the settings, `P` | not fixed | **low priority** |
| 3 | A small record for every acquisition, `Acq` | B | **started**: start and effective time (28 Dec 2026) |
| 4 | A core without Windows, and the `Test` programme | A | **done** (27 Dec 2026) |
| 5 | Everything that takes a number is a `Step` | D, F | to do |
| 6 | A new device = one file + one line | F, G | to do |
| 7 | 64-bit only, one file per vendor DLL | F, G | to do |
| 8 | Data file: exact TRS `.DAT` + settings `.json` | C | to do |
| 9 | Display never slows the measurement | E | to do |
| 10 | Continuous motion decided in one place | B | **CONT, RANGE and XY scan done** (28 Dec 2026), to test on hardware |
| 11 | Trim | B, hardware in E | **next** |
| 12 | Who decides the end of a histogram: `Wait` | B, H | **SPC, DELAY, TIME done** (28 Dec 2026), to test on hardware |

The numbers are only names, not the order of work: the order is in section 5. First 1, then 11, then 3: they come before the devices, because everything else rests on them.

**1. Acquire only when nothing moves. Done.**
Before, the acquisition ran freely from the first loop pass and its histograms waited in a queue. After a stepper move, the kernel took the next one in the queue, which was measured before or during the move.
Test on the simulator, attenuator from 0 to 50 dB, 0.2 s per move, 0.1 s per acquisition:

| Set (dB) | 0 | 10 | 20 | 30 | 40 | 50 |
|---|---|---|---|---|---|---|
| Before | 0.0 | 4.0 | 9.0 | 14.0 | 18.9 | 24.0 |
| With the change | 0.0 | 10.0 | 20.2 | 29.9 | 39.5 | 49.5 |

Rule: whatever disturbs the measurement (move, Break, Trim) finds `Spc` stopped and leaves it stopped, and the kernel starts it again just before taking data. `Action.StopSpc` is the only place that lists the sources of trash. Only a loop with `Cont` on acquires while moving.
Two ideas were discarded. `spc.Start(time, num)`, with exactly `num` histograms: `num` has to predict the next move, Break or Trim. A flag that empties the queue: the histogram in progress arrives after the cleaning, and is partly measured during the move.
Price: `Spc` runs a little after the last useful histogram, so the Swabian tag file may contain some extra photons.

**2. One frozen copy of the settings, `P`. Low priority.**
At Init, `P` = copy of `Set`. The whole core reads `P`, the GUI edits `Set`. It is the TRS idea (`P` completed at the start). The same copy is saved next to the data file. What changes during a run (`Loop.Actual`, `Continue`) moves from `Set` to `Run`.
Until it is done, the core reads `Set` directly: do not edit the settings during a measurement. No other change needs it: for change 8, `Set` is written in the `.json` at Init.

**3. A small record for every acquisition, `Acq`.**
Loop indices, start time, effective time, overflow, real position of each stepper. It travels with its histogram. It fills the TRS sub-header, gives Trim true counts per second, and gives continuous scans their real positions. It is also the hook for time stamps from White Rabbit or other sensors.

**4. A core without Windows, and the `Test` console programme. Done.**
Pop-ups go through `Display`, like texts. The project `Test` (folder `test/`) runs the standard scans on the simulators and prints pass or fail in 2-3 minutes. It is the safety net for every change, and for students.

**5. Everything that takes a number is a `Step`.**
Leoni switch, Manny, wavemeter and DMD included. The Switch class disappears. Devices that cannot tell their position use a fixed settling time. Devices on the same COM port share it through one small `Com` class: today two axes on one port cannot both open it.

**6. A new device = one file + one line.**
One file in `src/step` or `src/spc`, one line in the list that creates devices, its name in the GUI list, and settings only if needed. No plug-ins, no interfaces, no reflection.

**7. 64-bit only, one file per vendor DLL.**
In the TRS repository only MultiHarp, TimeHarp 260 and the wavemeter have a 64-bit DLL. HydraHarp, SPC130, SC1000, Standa, PI and the DMD library need a 64-bit version from the vendor, or a direct serial protocol. **Check this before promising a device**: it is the main external risk.

**8. Data file: exact TRS `.DAT` + settings `.json` with the same name.**
Existing analysis tools keep working. The TRS header holds only LOOP3-5, the JSON holds everything.

**9. Display never slows the measurement.**
It gets a copy of the data and refreshes a few times per second. Needed for Trim and fast scans.

**10. Continuous motion decided in one place.**
`Loop.Cont` (NONE, CONT, RANGE) as in TRS, where CONT was called STEP. `Step.Mode` keeps only SINGLE and MULTI. `Cont` rules also when `Spc` starts and stops, with or without a stepper. Rules in `architecture.md`.
Next, in this order: loop indices and real positions in `Acq` (change 3), `Wait` = `POS` (change 12), then the sub-header (change 8): all five loops, only useful fields, same total length as TRS (204 bytes).

**11. Trim.**
Before a measurement, a stepper is moved until the signal in a ROI is right: counts per second (`AREA`) or `WIDTH`. It is needed by the first setup.
Same named steps as TRS, `Init` → `Auto` → `Check` → `Save`, but rewritten cleanly in its own file `src/core/Trim.cs`, with `Go`, `Stop` and `WaitPos` and without cases for single boards. In the kernel it is only one more `Action` flag, before or after Break.
It comes just after change 1, which it needs (nothing acquired during a move by mistake). Counts per second use the set time at first, and the effective time when `Acq` is there (change 3). Settings, `TrimPage` and the check of the ROI at Init are already there.
Order: step by step on the area, then continuous motion with stop at the target, then the width, then saving the positions in the `.pos` file. Each one gets its scan in `Test`, with `StepSimAtt` as attenuator and `SpcSimDos`, which averages the attenuation over the acquisition, as needed by the continuous motion. The details are agreed in its own chat.

**12. Who decides the end of a histogram: `Wait`.**
As `WaitEnd` in TRS: the board (`SPC`), the PC (`DELAY`, `TIME`), a stepper (`POS`), an external device (`MARKER`), the counts (`COUNT`). Table and rules in `architecture.md`.
Next: `POS` together with change 10, then `MARKER` on Swabian (H).
TODO for the future: `COUNT`, stop the acquisition when a number of counts is reached. It needs a quick way to read the data often.

### Not to do
Dependency injection, interfaces, async/await in the core, threads inside devices, a database, a graphic redesign, general "just in case" options.

## 4. What we port

| | Port | Drop |
|---|---|---|
| Acquisition | Swabian, MultiHarp, HydraHarp, SPC130, SC1000, simulators | SPC300, SPC630, Varro, Silena, TimeHarp, SPADlab, NIRSBox, LUCA, BCD, DEMO |
| Step | MICRO, Arduino, Standa, PI, Leoni, Manny, wavemeter, DMD (if doable), simulator | LPT, Newport, TIO, MIO, FPM, PWM, delayers, AOTF, NKT, ESP300, LT900, Chameleon, monochromator, ATT_LUCA, other switches |
| Kernel | Loops, Trim, ROI, Oscilloscope, Break, Invert, continuous motion, flow, Jump, Sync, page of each detector | `KernelMamm`, `KernelMoxy`, geometry, layout and protocol, presentation, ReInit of SC1000 inside the loop, OMA, Ophir, ADC, Chrono |

A dropped device can come back later as one new file. Page filter without geometry: a simple table, detector → page (-1 = discard).

## 5. Plan
Stages in order. F can run in parallel from the end of B. Size: S = one chat, M = 2-3 chats, L = more.

| Stage | What | Done when | Size |
|---|---|---|---|
| **A. Safety net** | Change 4 (done). Still to do: keep a few real `.DAT` files from TRS, with their settings, as reference. On GitHub, make the current TRS version the default branch | `Test` runs the standard scans (done), the reference files are saved, the default branch is set | S |
| **B. Kernel and Trim** | In this order: change 1 (done), change 11 (Trim, on the simulators), change 3, change 10. Then downward loops, Loop NONE, Invert, Break, Home at the end, skip Oscilloscope, file tag | All the scans of `Test` pass, without any `TODO B`, Trim scans included | L |
| **C. Data file** | Change 8 | Same settings → header equal to TRS, field by field; an analysis tool opens the file | S |
| **D. Swabian + MICRO** | Shared COM port, effective time from the Time Tagger, SplitFile, tests on hardware | Same sample measured with TRS and TRS2 gives the same curves within noise | M |
| **E. Step, and Trim on hardware** | `Run.Step`, change 9, then tests of Trim on the real setup | Trim reaches the same position as TRS on the real setup. Decide whether to include the binary search of branch `BinaryTrim` | M |
| **★ Milestone 1** | **First setup on TRS2.** TRS stays installed beside it as a fallback | Two weeks of normal use without going back to TRS | |
| **F. Small devices** | Arduino, Leoni, Manny, wavemeter, then Standa and PI. One device per chat, good for students | `rules.md` checklist passed, tested on the device | S each |
| **G. Boards** | MultiHarp first (its 64-bit DLL is already there), then HydraHarp (similar library), SPC130, SC1000 | Same comparison as D | M each |
| **H. Continuous and flow** | Flow with Swabian and MultiHarp, then SPC130; Jump; page table; Sync; DMD last | Continuous scan equal to step scan within noise | L |
| **I. Other setups** | One setup at a time, as in Milestone 1. Then TRS is archived | No setup needs TRS | |

If a setup needs a device earlier, move that device up. The order of A to E does not change.
Change 2 (`P`) has no fixed stage: it can be done at any time, when it is useful.

**Every two years:** move to the new long-term .NET version. .NET 10 is supported until 14 Nov 2028 ([Microsoft](https://dotnet.microsoft.com/platform/support/policy)).

## 6. Future ideas: not now
None of these is planned. The table shows that the design leaves room for them.

| Idea | Where it would enter | What we do today for it |
|---|---|---|
| Refined analysis | One more action after `CopyArchive`, on the histogram and its `Acq` | Nothing |
| Instruments on another PC | A `StepNet` or `SpcNet` device that talks to a second TRS2 | Core without Windows (change 4, done) |
| New visualization | One more listener of the `Display` events | Core never touches the GUI |
| Other sensors, co-registration | A second `Spc` with its own `Data` | No new `static` variables in `Spc`, `Step`, `Data` |
| White Rabbit timing | The start time in `Acq` comes from the hardware clock | `Acq` has a start time |

## 7. Open questions
The proposals are accepted as the working assumption. Questions 1, 3, 4, 5 and 6 need a fact from the lab: ask again when their stage starts.

| # | Question | Needed for | Proposal |
|---|---|---|---|
| 1 | Which MICRO controller? TRS2 sends text (`1G100`), both TRS versions send 4 binary bytes | D | Support only the text one |
| 2 | Sub-header effective time: TRS writes 0 unless the ADC is on | C | Write the true effective time |
| 3 | Which Standa: 8SMC1 (USB) or 8SMC4 (COM)? TRS has both | F | Only 8SMC4 |
| 4 | Which PI controller? | F | Serial protocol, without the old DLL |
| 5 | Which Sync lines are really used? The parallel port has no simple access from modern Windows | H | Arduino digital line |
| 6 | Source code of `dmd_dll` and `getbasis_dll`, to rebuild them at 64 bit? | H | Without it, no DMD |
| 7 | Also save a small text table with the `Acq` records (loops, times, real positions)? | C | Yes, as an option. It would replace the wavemeter text file |

## 8. Working method
- One chat per task, named after the stage: "B: Invert loop".
- First message: read `CLAUDE.md`, `doc/strategy.md`, `doc/rules.md` and the part of `port-map.md` involved.
- Explain what TRS does → agree the change → write it → run `Test` → test on hardware → update `port-map.md` → commit.
- This file changes only when a decision changes.
