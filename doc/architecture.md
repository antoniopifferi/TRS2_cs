# TRS2 architecture

C# (WPF, .NET 10) rewrite of the ANSI C / LabWindows TRS programme (repo `antoniopifferi/TRS`, sources in `SOURCES/`, mainly `Measure.c`).
The C code is a read-only reference: port behaviour, not code. Fix its known quirks instead of copying them (see `port-map.md`).
Coding style: see `.github/copilot-instructions.md` (short, compact, public fields, minimal checks).

## Threads
- **GUI thread**: WPF pages only. Never talks to hardware. Only sets flags (`Continue`, `Abort`, ...) and shows cached values.
- **Worker thread**: runs one user action at a time (`Run.Measure`, `Run.Step`, later `Run.Oscill`, ...). Actions never overlap.
  Only this thread sends commands to hardware, so no locks are needed for commands.
- **Background tasks** (`Workers.StartLongRunning`): acquisition readout, data saving, later the stepper position tracker.
  Errors are re-thrown on the worker with `Workers.ThrowIfFailed()`.
- Flags written by the GUI and read by the worker are `volatile`. `Run.Abort` (`public static volatile bool`) is cleared at the start of `Measure`, checked at each loop pass and in `Step.WaitPos`.
- Display updates are throttled (a few Hz), independent of the acquisition rate.

## Main loop
Same structure as C `KernelGen`: for each loop index, `loopGet` → `decideAction` → execute the `Action` flags in a fixed order.
New features are added as new `Action` flags, not as special cases inside the loop.
Loop order (Dec 2026): LOOP5 (index 4) is the fastest, inner loop; LOOP1 (index 0) the slowest, outer loop. `LoopGet` splits the counter from LOOP5 down;
in `DecideAction` a loop is new (its steppers move) when every faster loop is at 0 (`newloop[iL] = newloop[iL+1] && firstloop[iL+1]`).
The data file follows this order: the archive of each loop pass is written in measurement order.

## Step (stepper / actuator)
Abstract `Step` + one subclass per device (`StepMicro`, `StepTest`). The base class has the logic, subclasses only the device I/O (`...Dev` methods).
No `Task` inside `Step`: the controller is already asynchronous, so starting a move just means not waiting for it.

| Method | Meaning | C original |
|---|---|---|
| `Go(goal)` | clamp to `MinHw/MaxHw`, store direction, send the command, return immediately | `MoveStep(Wait=FALSE)` |
| `WaitPos(pos)` | poll every 20 ms until the position has **passed** `pos` in the move direction, or stalled (no change for max(2/`FreqActual`, 0.5 s): message on Display), or `Run.Abort` (then `Stop`) | `WaitPos` |
| `Wait()` | `WaitPos(Goal)` | `WaitStep` |
| `Move(goal)` | `Go(goal); Wait();` | `MoveStep(Wait=TRUE)` |
| `Stop()` | send stop, `Dir = 0`, then `Tell()` (the motor decelerates) | `StopStep` |
| `Tell()` | real position from the device, cached in public `Pos` and shown on the Display page | `TellPos` |
| `SetVel(freq)` | set speed; set per motion (CONT, Trim), restore `Freq` afterwards | `SetVel` |
| `Estimate(t)` | position from time: trapezoid profile (`FreqMin`, `FreqDelta`, `FreqActual`) from the last real `(t0, p0)` | new, phase 4 (with Trim) |

Public fields: `Pos` (last real position, hardware steps), `Goal`, `Dir` (+1, -1, 0 = not moving), `FreqActual`.
`Go` computes `Dir` from the cached `Pos`; if `Dir == 0` nothing is sent and `WaitPos` returns at once.
The position is shown on the Display page only at the end of `WaitPos` and in `Stop`, not at every poll.
Stepper `Mode`: `SINGLE` and `CONT` move and wait one at a time; `MULTI` steppers are started together and waited afterwards (C: `Mode != STEP_MULTI`). Real continuous motion (`StartCont`/`WaitCont`) is phase 2.

Usage patterns:
- Multi-step: `Go` for all steppers, then `WaitPos` for all.
- Continuous: `SetVel; Go(stop); spc start; WaitPos(intermediate)...; WaitPos(stop)`.
- Trim CONT: `Go(far); loop { wait time/spc/pos; measure; if (success) { Stop(); break; } }; Tell(); Move(best)`.
- Run.Step: `Init; Move(goal); [Oscill]; [Move(home)]; Close`.

Slow position readout (up to ~50 ms): use `Estimate(t)` for real-time decisions. Real readings are timestamped at the midpoint between request and reply and reset `(t0, p0)`.
Later (phase 5): a per-stepper tracker task polls `Tell` during motion (then `Go/Stop` need a lock on the port); fast acquisitions are timestamped and given positions afterwards by interpolation between real readings.
Long-term: stepper pulses into a spare Time Tagger input for exact positions in the photon time base.

Why no threads in `Step`: an earlier version ran each move in a `Task` with a `CancellationTokenSource`; it was replaced (Dec 2026) because only blocking moves were used, it had a dispose/cancel race, and polling for exact equality could hang forever.

## Spc (acquisition)
Abstract `Spc` + devices (`SpcSwab`, `SpcTest`). For fast continuous scans: acquire continuously and split into time bins; no start/stop per acquisition.

## Roi (Region of Interest)
A ROI is a page (histogram) plus a range `First..Last` (bins). 32 ROIs, used by the Display (all ROIs) and by Trim (one ROI, by index).
Three layers, one job each:
- **`Set.Roi[32]`** (`Page, First, Last, Fract`): settings, edited in the GUI and saved in JSON.
  `Set.RoiMode` fills the table from `Set.Range` (`[0]=Ref`, `[1]=Sig`, each `First, Last, Fract`) via `Set.FillRoi()`:
  `REF`/`SIG`: row k = page k with that range · `REFSIG_`: row k = page k/2, even rows Ref, odd rows Sig · `MANUAL`: free, table editable (otherwise read-only).
  One table only: back to an automatic mode overwrites the manual rows. `FillRoi` is always called on the global `Set` (during JSON loading the new object is half-filled; its saved table is already right).
- **`Run.roi[32]`** (`Roi` objects): frozen copy made by `Run.InitRoi()` (Measure and Oscilloscope), plus results. Range clipped to `0..NumBins-1`; `Valid` = page exists and `First <= Last`.
  `ShowRoi` and the zoom ROI are frozen too: `Show` = all ROIs if `ShowRoi`, else only the zoom ROI (for speed).
- **`Display.Roi()`**: sends a copy of the results (`RoiResult[]`) and the frozen zoom index; `DisplayPage` fills the result columns and the big zoom box with `BeginInvoke`.

`Roi.Calc(slice)`: one pass for Area (total counts, no background), Max (counts), Peak (ps, `bin * BinWidth`); then Width (ps) between the two crossings of `Fract * Max` around the peak, linearly interpolated (Fract 0.5 = FWHM). `Fract = 0`: Width = `(Last - First) * BinWidth`.
Cost: a few µs per ROI, so results are recomputed each loop, never cached across loops. `CalcRoi` runs in `Loop` (`Action.CalcRoi`) and in `Oscill`; `Display.Roi` via `Action.DisplayRoi`.
Trim calls `roi[i].Calc` for its own ROI only and does not display. `Run.CheckTrim()` (Measure only) stops at Init if a Trim in use (`Step >= 0`) points to a ROI that is not `Valid`. `Trim.Roi` defaults to 0 (ROI_01).
Results live only in `Run.roi` and in the Display rows: never in `Set`, never saved.

## Phases
0 Scope · 1 Core cleanup (Step API, flags, Close, errors) · 2 Measure parity with C (same settings → same data) · 3 Run.Step · 4 Trim · 5 Performance (tracker, continuous fast scans, background saving) · 6 Extras.
Each phase: port → test with `StepTest`/`SpcTest` → test on hardware → update `port-map.md` → commit.

## Status
- Phase 1 partly done: Step API (`Go`/`WaitPos`/`Wait`/`Move`/`Stop`/`Tell`), `Run.Abort`, `MULTI` moves, steppers closed at end of `Measure`.
- Open in phase 1: `Abort` in `Run.Oscill`; try/finally in `Measure` so devices are closed after an exception; GUI Abort button; `Set.Display.Continue` volatile.
- To check on hardware: MICRO with negative goals (`MoveDev` sends `goal - 1`); a "stopped at" message on Display reveals it.
- ROI done (Dec 2026): `Set.Roi`/`RoiMode`/`Range`, `Roi.Calc`, `Run.InitRoi`/`CheckTrim`/`CalcRoi`, `Display.Roi`, ROI table and zoom box on `DisplayPage`.
- Postponed: non-blocking, throttled display (`UpdatePlot` still uses `Dispatcher.Invoke`, so the worker waits for each repaint).
- `.github/copilot-instructions.md` still has an old "Step Movement Behavior" section (task-based moves): to be deleted by hand (protected file).

## Working method
- One chat per task (e.g. "port AutoTrim"); first message: read `CLAUDE.md`, `doc/architecture.md`, `doc/port-map.md`.
- Explain the C behaviour and agree a plan before porting; then implement, review the diff, test on simulators and hardware.
- At the end of each task: update this file (decisions) and `port-map.md` (status), then commit.
