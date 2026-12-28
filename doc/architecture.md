# TRS2 architecture

C# (WPF, .NET 10) rewrite of the ANSI C / LabWindows TRS programme (repo `antoniopifferi/TRS`, sources in `SOURCES/`, mainly `Measure.c`).
The C code (branch `SwabAP`) is a read-only reference: port behaviour, not code. Fix its known quirks instead of copying them (see `port-map.md`).
This file says how things work. Plan and reasons: `strategy.md`. Coding rules: `rules.md`.
Parts marked **[planned]** are decided but not in the code yet; the letter is the stage in `strategy.md`, "low priority" = no fixed stage.

## Threads
- **GUI thread**: WPF pages only. Never talks to hardware. Only sets flags (`Continue`, `Abort`, ...) and shows cached values.
- **Worker thread**: runs one user action at a time (`Run.Measure`, `Run.Oscilloscope`, later `Run.Step`). Actions never overlap.
  Only this thread sends commands to hardware, so no locks are needed for commands.
- **Acquisition task**: one background task inside `Spc` (`Acquire`), the only one. It fills the ring buffer of `Data`; the worker empties it (`CopyArchive`, `CopyTemp`).
- `Run.Check()` is called in every wait loop: it leaves on `Run.Abort` or on an error of the acquisition task.
- `Run.Abort` is `volatile` and cleared at Init. `Continue` is still a plain field in `Set.Display`: it moves to `Run` as `volatile` **[planned, low priority]**.
- Display **[planned, E]**: it gets a copy of the data and refreshes a few times per second. Today `UpdatePlot` uses `Dispatcher.Invoke`, so the worker waits for each repaint.

## Errors
Any error is an exception. It leaves `Init` or `Loop`, is caught once in `Run.Measure`, `Close` puts the system at rest, then the pop-up is shown and `set/Error.log` is written.
- `Err.Check(ret, device, message)` for vendor DLLs that return a code. `DevError` carries device, function and code.
- `AbortError` is the same path without pop-up.
- In `Close` each action is independent (`Safe`): a failure does not stop the others.
- Pop-ups and questions go through `Display`: `Error(text)` and `AskFile(path)`. The windows are opened in `App.xaml.cs`, on the GUI thread, and the worker waits for the answer. Without a GUI `AskFile` returns null (do not save).

## Test programme
`test/Test.csproj` is a console programme in the same solution. It compiles the files of `src/core`, `src/step` and `src/spc` without WPF, so Windows code in the core gives a compile error there.
- Scans 7-10 check timing: a PC that is busy with other programs can make them fail now and then.
- Each scan fills `Set`, calls `Run.Measure`, collects the results from the `Display` events and compares them with the expected ones. It uses simulators, its own settings and a temporary folder. Its error scans add lines to `set/Error.log`.
- `PASS`, `FAIL`, or `TODO x`: the scan checks a behaviour that comes with stage x. When it passes, delete its `todo` in `Main`.
- To run it: right-click on `Test` → Debug → Start New Instance, or `dotnet run --project test`.

## Settings: `Set` and `P` **[planned, low priority]**
- `Set`: what the GUI shows and edits, saved in `set/TRS2.json`.
- `P`: copy of `Set` made at Init, never changed during the run. The core reads only `P`. The same copy is saved next to the `.DAT`.
- What changes during a run (`Loop.Actual`, `Continue`) lives in `Run`, not in the settings.
- Take care: some `Set` classes have GUI hooks that act on the global `Set` (`FillRoi`, `NumDet`). Making the copy must not trigger them.
- Today the core reads `Set` directly. Only the ROI table is frozen. Do not edit the settings during a measurement.

## Main loop
Same structure as C `KernelGen`: for each loop pass, `LoopGet` → `DecideAction` → execute the `Action` flags in a fixed order.
New features are added as new `Action` flags, not as special cases inside the loop.
Loop order (Dec 2026): LOOP5 (index 4) is the fastest, inner loop; LOOP1 (index 0) the slowest, outer loop. `LoopGet` splits the counter from LOOP5 down;
in `DecideAction` a loop is new (its steppers move) when every faster loop is at 0 (`newloop[iL] = newloop[iL+1] && firstloop[iL+1]`).
The data file follows this order: the archive of each loop pass is written in measurement order.
With `Invert`, the file still follows the measurement order, and the sub-header has the pass number, not the inverted one (as in C).

## Acquisition and movement
Rule: a histogram is acquired entirely after the last movement, except in a loop with `Cont`.
- Whatever disturbs the measurement (move, Break, Trim) finds `Spc` stopped and leaves it stopped. The kernel starts it again just before taking data, if `Spc.Running` is false.
- `Action.StopSpc`, in `DecideAction`, lists everything that disturbs. A new source of trash adds one term there.
- Fixed order in a pass: `Stop` if something disturbs → move, and wait for all the steppers → Trim before Break **[planned, B]** → Break (Oscilloscope) → Trim after Break **[planned, B]** → `Start` if stopped → take the histogram → ROI, display, save.
- If nothing disturbs, `Spc` runs freely through the passes, without dead time.
- `Spc.Stop` ends the task, then discards the histograms not yet taken. This is safe only when the task has ended: with the task running, the histogram in progress would arrive after the cleaning. `Spc.Start` stops a running acquisition first, so what comes after it is always clean.
- `Cont` loops **[planned, H]**: they do not set `StopSpc`. `Start` first, then the steppers start, and the real position goes in `Acq`.

`Acq`: one small record per histogram, in a ring parallel to the data. `Data.Acq` is the record of the current slice. Today: start (PC clock) and effective time, both in s.
**[planned, B]** loop indices, overflow, position of each stepper. Used by the sub-header, by Trim (counts per second) and by continuous scans.
Until the sub-header is there (C), the effective time is not saved in the data file.

## End of a histogram: `Set.Spc.Wait`
It says who decides that a histogram is finished (C: `WaitEnd`).

| Wait | Who decides | Where | What is exact |
|---|---|---|---|
| `SPC` | clock of the board | `WaitDev` of each board | acquisition time |
| `DELAY` | PC clock, from the real start of the board | `Spc.WaitEnd`, same for all boards | acquisition time |
| `TIME` | PC clock, one click every `TimeMeas` | `Run.WaitEnd`, which calls `Spc.Next` | period of the loop, display and save included |
| `POS` **[planned, with `Loop.Cont`]** | the stepper passes a position | `Run.WaitEnd`: `Step.WaitPos`, then `Spc.Next`. New goal for every histogram | position |
| `MARKER` **[planned, H]** | marker of an external device | `WaitMarkerDev` of each board; Swabian: `TimeDifferences` with `next_channel` | synchronisation with the device |
| `COUNT` **[planned, later]** | counts reached | needs a quick way to read the data often, without stopping the board | counts |

- `SPC`, `DELAY`, `MARKER`: nothing to do in the kernel, `CopyArchive` waits for the next histogram. `TIME`, `POS`: `Action.WaitEnd`.
- When the board does not decide, it gets a very long time (100 h) and is stopped by `StopDev` before `GetDev`.
- `TIME`: the clicks are at t0 + n * `TimeMeas`. A late pass gives a longer histogram and a message, then the next passes catch up: no photons are lost, apart from the restart of the board. TRS instead restarts its clock with the board, so the period grows with display and save.
- `TIME`: t0 is set again when `Spc` restarts after a move, Break or Trim, so `TimeMeas` never includes them.
- `TIME` needs `Spc` running through the passes: with a `Stop` in every pass, each histogram loses the time of display and save.
- Oscilloscope: `SPC` if it is selected, otherwise `DELAY`. `Spc.Start(time, wait)` takes the mode, so Trim can use its own.
- Effective time: the nominal one for `SPC`, the PC clock for the others. A board that measures it returns its own value in `TimeEffDev` (Swabian).
- `Clock.WaitUntil`: `Sleep` can be about 15 ms late in Windows, so the last 30 ms are waited without it.

## Step (stepper / actuator)
Abstract `Step` + one subclass per device (`StepMicro`, `StepSimAtt`). The base class has the logic, subclasses only the device I/O (`...Dev` methods).
Everything that takes a number is a `Step`: motors, Leoni switch, Manny, wavemeter, DMD. There is no Switch class.
**[planned, F]** Devices without position readout: `TellPosDev` returns the goal after a fixed settling time.
**[planned, D]** Devices on the same COM port share it through one small `Com` class (opened by the first, closed by the last).
No `Task` inside `Step`: the controller is already asynchronous, so starting a move just means not waiting for it.

| Method | Meaning | C original |
|---|---|---|
| `Go(goal)` | clamp to `MinHw/MaxHw`, store direction, send the command, return immediately | `MoveStep(Wait=FALSE)` |
| `WaitPos(pos)` | poll every 20 ms until the position has **passed** `pos` in the move direction, or stalled (no change for max(2/`FreqActual`, 0.5 s): message on Display). Leaves with an error on `Run.Abort`; `Close` then stops the motor | `WaitPos` |
| `Wait()` | `WaitPos(Goal)` | `WaitStep` |
| `Move(goal)` | `Go(goal); Wait();` | `MoveStep(Wait=TRUE)` |
| `Stop()` | send stop, `Dir = 0`, then `Tell()` (the motor decelerates) | `StopStep` |
| `Tell()` | real position from the device, cached in public `Pos` and shown on the Display page | `TellPos` |
| `SetVel(freq)` | set speed; set per motion (CONT, Trim), restore `Freq` afterwards | `SetVel` |
| `Estimate(t)` | position from time: trapezoid profile (`FreqMin`, `FreqDelta`, `FreqActual`) from the last real `(t0, p0)` | new, planned (E) |

Public fields: `Pos` (last real position, hardware steps), `Goal`, `Dir` (+1, -1, 0 = not moving), `FreqActual`.
`Go` computes `Dir` from the cached `Pos`; if `Dir == 0` nothing is sent and `WaitPos` returns at once.
The position is shown on the Display page only at the end of `WaitPos` and in `Stop`, not at every poll.
Stepper `Mode`: `SINGLE` and `CONT` move and wait one at a time; `MULTI` steppers are started together and waited afterwards (C: `Mode != STEP_MULTI`). **[planned, B]** `CONT` disappears from `Mode`: continuous motion is decided only by `Loop.Cont` (NONE, STEP, RANGE). The motion itself (`StartCont`/`WaitCont`) comes in H.

Usage patterns:
- Multi-step: `Go` for all steppers, then `WaitPos` for all.
- Continuous: `SetVel; spc start; Go(stop); WaitPos(intermediate)...; WaitPos(stop)` (same order as C).
- Trim CONT: `Go(far); loop { wait time/spc/pos; measure; if (success) { Stop(); break; } }; Tell(); Move(best)`.
- Run.Step: `Init; Move(goal); [Oscill]; [Move(home)]; Close`.

Slow position readout (up to ~50 ms) **[planned, E]**: use `Estimate(t)` for real-time decisions. Real readings are timestamped at the midpoint between request and reply and reset `(t0, p0)`.
Later (H): positions of fast acquisitions are interpolated between real readings, using the times in `Acq`.
Long-term: stepper pulses into a spare Time Tagger input for exact positions in the photon time base.

Why no threads in `Step`: an earlier version ran each move in a `Task` with a `CancellationTokenSource`; it was replaced (Dec 2026) because only blocking moves were used, it had a dispose/cancel race, and polling for exact equality could hang forever.

## Spc (acquisition)
Abstract `Spc` + devices (`SpcSwab`, `SpcSimMulti`, `SpcSimDos`). The base class has the task and the ring, subclasses only the device I/O (`...Dev` methods).
Order in the task: `WaitEnd` → (`StopDev`, if the board did not decide the end) → `TimeEffDev` → `GetDev` → `RestartDev` → `CopyDev`. The restart comes before the copy, to keep the dead time short.
Simulators have `Sim` in the name (rules in `rules.md`). `SpcSimDos` simulates a realistic measurement from `DosPage`, with one detector. `SpcSimMulti` is simpler and has many detectors and boards.
`Data.Att` (dB) is the attenuation, set by `StepSimAtt` from its position. `SpcSimDos` applies its mean over the acquisition, so the counts are right also if the attenuator moves meanwhile; `SpcSimMulti` applies the value at the end of the acquisition.
No `static` variables in `Spc`, `Step` or `Data`: a second sensor must be possible later.

## Data file **[planned, C]**
Exact TRS `.DAT`: header 764 bytes, then for each loop pass and each page an optional sub-header of 204 bytes and the histogram (`uint`, 4 bytes per bin). Packed, no padding.
The header has room only for LOOP3-5 (compatibility with FIT). All settings are in the `.json` with the same name.
Today `Store` writes 256 bytes, almost all zero, and no sub-header.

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
