# TRS2 architecture

C# (WPF, .NET 10) rewrite of the ANSI C / LabWindows TRS programme (repo `antoniopifferi/TRS`, sources in `SOURCES/`, mainly `Measure.c`).
The C code (branch `SwabAP`) is a read-only reference: port behaviour, not code. Fix its known quirks instead of copying them (see `port-map.md`).
This file says how things work. Plan and reasons: `strategy.md`. Coding rules: `rules.md`.
Parts marked **[planned]** are decided but not in the code yet; the letter is the stage in `strategy.md`, "low priority" = no fixed stage.

## Threads
- **GUI thread**: WPF pages only. Never talks to hardware. Only sets flags (`Continue`, `Abort`, ...) and shows cached values.
- **Worker thread**: runs one user action at a time (`Run.Measure`, `Run.Oscilloscope`, later `Run.Step`). Actions never overlap.
  Only this thread sends commands to hardware, so no locks are needed for commands. Exception: the position task below.
- **Acquisition task**: one background task inside `Spc` (`Acquire`). It fills the ring buffer of `Data`; the worker empties it (`CopyArchive`, `CopyTemp`).
- **Position task**: one for each stepper in a continuous movement (`Step.Follow`), only from `GoCont` to `Wait` or `Stop`. It only reads the position. Meanwhile the worker does not talk to that stepper, so no locks are needed: this holds as long as each stepper has its own COM port. In all other moves there is no task.
- `Run.CheckAbort()` is called in every wait loop: it leaves on `Run.Abort` or on an error of a background task.
- `Run.Abort` is `volatile` and cleared at Init. `Continue` is still a plain field in `Set.Display`: it moves to `Run` as `volatile` **[planned, low priority]**.
- Display **[planned, E]**: it gets a copy of the data and refreshes a few times per second. Today `UpdatePlot` uses `Dispatcher.Invoke`, so the worker waits for each repaint.

## Errors
Any error is an exception. It leaves `Init` or `Loop`, is caught once in `Run.Measure`, `Close` puts the system at rest, then the pop-up is shown and `set/Error.log` is written.
- `Err.Check(ret, device, message)` for vendor DLLs that return a code. `DevError` carries device, function and code.
- `AbortError` is the same path without pop-up.
- In `Close` each action is independent (`Safe`): a failure does not stop the others.
- Pop-ups and questions go through `Display`: `Error(text)`, `AskFile(path)`, `AskPos(title, path)` and `AskYes(text)`. The windows are opened in `App.xaml.cs`, on the GUI thread, and the worker waits for the answer. Without a GUI `AskFile` returns null (do not save).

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
- Whatever disturbs the measurement (move, Break, Trim) finds `Spc` stopped. The kernel starts it again just before taking data.
- `DecideAction(pass)` decides everything from the pass number, before doing anything: `StartSpc` looks at this pass, `StopSpc` at the next one. So `Spc` is stopped at the end of a pass, never at the beginning. `Disturb(pass)` lists what disturbs: a new source of trash adds one term there.
- No loop with `Cont`: `Spc` starts and stops at every pass. At least one loop with `Cont`: it starts at the first pass, stops at the last one, and in between stops only for something that disturbs, also when an outer loop advances.
- Fixed order in a pass: move, and wait for all the steppers → Trim before Break → Break (Oscilloscope) **[planned, B]** → Trim after Break → `StartSpc` → `StartCont` → `WaitEnd` → take the histogram → `StopSpc` → ROI, display, save → `WaitCont`.
- After the last pass the steppers go Home. After an error or an Abort they only stop where they are.
- `Spc.Stop` ends the task, then discards the histograms not yet taken. This is safe only when the task has ended: with the task running, the histogram in progress would arrive after the cleaning. `Spc.Start` stops a running acquisition first, so what comes after it is always clean.

`Loop.Cont`:

| Cont | `Spc` | Steppers of the loop | Num |
|---|---|---|---|
| `NONE` | starts and stops at each pass, if no other loop has `Cont` | move and wait before the acquisition | points |
| `CONT` | runs as long as nothing disturbs | one slow movement for each interval, waited at its end. The last pass is at Last, without movement (`CONT_STEP` in C goes on to Last + Delta) | points |
| `RANGE` | runs as long as nothing disturbs | one slow movement from First to Last | intervals = points - 1 |

- `CONT` is useful also without a stepper: a time series without gaps.
- Speed = distance / (`TimeMeas` * passes). If a movement starts late, it is faster (at most 2 times), so the delay does not grow. The way back to First is at `Freq`, and it disturbs.
- `RANGE` with `TIME` is the most regular scan. With `SPC` and `DELAY` the dead time of the board is not in the speed, so the motor is slightly ahead.
- In `CONT` the motor rests during display, save and the reading of the position. With a stepper that answers in 50 ms and `TimeMeas` = 200 ms this is almost half of the pass: use `RANGE`.
- With `SPC` and `DELAY` the board does not wait for the kernel: if a pass takes longer than `TimeMeas`, the histograms no longer match their interval in `CONT`. Use `TIME`.
- More loops can have `Cont`: XY scan with X on LOOP5 in `RANGE`, and Y on LOOP4 in `NONE`, `CONT` or `RANGE`. X stops `Spc` when it goes back. For Y in `RANGE` the time of the way back of X is estimated from `Freq`, without acceleration; with Y in `CONT` X and Y are in step again at each line.
- Position file (`pos/*.pos`, e.g. `TUNE_FIA.pos`): label (loop value), position, and optionally the end of the interval. A loop value missing in the file is interpolated linearly between the two adjacent labels (`Table.Interp`). Outside the labels there is an error, never an extrapolation: the motor could go beyond its limits. The labels must cover only First..Last, also in `CONT` and `RANGE`.
- The label 0 is only the Home position, if 0 is not inside the loop: it is not used to interpolate. If Home is neither in the file nor between its labels, 0 is used, with a message.
- Non-linear files (e.g. laser tuning): `CONT` gives each interval its own speed, so the same time and the right wavelengths. `RANGE` has one speed for all: use `Wait` = `POS`, and the intervals last a different time.
- Not done yet: `Invert`.

`Acq`: one small record per histogram. `Data.Acq` is the record of the current slice.
- From the acquisition task, in a ring parallel to the data: `Start` (PC clock) and `TimeEff`, both in s.
- From `Run.SetAcq`, just after the histogram is taken: `Pass`, `Loop` (Actual of LOOP1..LOOP5) and `Pos` (mean position of each stepper during the acquisition, user units).
- The position comes from `Step.FastPos`, see below.
- `Acq.Pos` is right also when the nominal position is not, e.g. a motor slower than asked.
- **[planned]** overflow. `Acq` is used by the sub-header, by Trim (counts per second) and by continuous scans.
- `Acq` is saved in the sub-header of each histogram.

## End of a histogram: `Set.Spc.Wait`
It says who decides that a histogram is finished (C: `WaitEnd`).

| Wait | Who decides | Where | What is exact |
|---|---|---|---|
| `SPC` | clock of the board | `WaitDev` of each board | acquisition time |
| `DELAY` | PC clock, from the real start of the board | `Spc.WaitEnd`, same for all boards | acquisition time |
| `TIME` | PC clock, one click every `TimeMeas` | `Run.WaitEnd`, which calls `Spc.Next` | period of the loop, display and save included |
| `POS` | the stepper passes a position | `Run.WaitPos`: `Step.WaitFast`, then `Spc.Next`. New goal for every histogram, also inside an interval if there are faster loops | position |
| `MARKER` **[planned, H]** | marker of an external device | `WaitMarkerDev` of each board; Swabian: `TimeDifferences` with `next_channel` | synchronisation with the device |
| `COUNT` **[planned, later]** | counts reached | needs a quick way to read the data often, without stopping the board | counts |

- `SPC`, `DELAY`, `MARKER`: nothing to do in the kernel, `CopyArchive` waits for the next histogram. `TIME`, `POS`: `Action.WaitEnd`.
- When the board does not decide, it gets a very long time (100 h) and is stopped by `StopDev` before `GetDev`.
- `TIME`: the clicks are at t0 + n * `TimeMeas`. A late pass gives a longer histogram and a message, then the next passes catch up: no photons are lost, apart from the restart of the board. TRS instead restarts its clock with the board, so the period grows with display and save.
- `TIME`: t0 is set again when `Spc` restarts after a move, Break or Trim, so `TimeMeas` never includes them.
- `TIME` keeps the period only in a loop with `CONT` or `RANGE`. With `NONE` the clock restarts at each pass, so display and save are added.
- Oscilloscope: `SPC` if it is selected, otherwise `DELAY`. `Spc.Start(time, wait)` takes the mode, so Trim can use its own.
- Effective time: the nominal one for `SPC`, the PC clock for the others. A board that measures it returns its own value in `TimeEffDev` (Swabian).
- `Clock.WaitUntil`: `Sleep` can be about 15 ms late in Windows, so the last 30 ms are waited without it.

## Step (stepper / actuator)
Abstract `Step` + one subclass per device (`StepMicro`, `StepSimAtt`). The base class has the logic, subclasses only the device I/O (`...Dev` methods).
Everything that takes a number is a `Step`: motors, Leoni switch, Manny, wavemeter, DMD. There is no Switch class.
**[planned, F]** Devices without position readout: `TellPosDev` returns the goal after a fixed settling time.
**[planned, D]** Devices on the same COM port share it through one small `Com` class (opened by the first, closed by the last).
No `Task` to move: the controller is already asynchronous, so starting a move just means not waiting for it. The only task reads the position, in the base class and never in a device.

| Method | Meaning | C original |
|---|---|---|
| `Go(goal)` | clamp to `MinHw/MaxHw`, store direction, send the command, return immediately | `MoveStep(Wait=FALSE)` |
| `WaitPos(pos)` | poll every 20 ms until the position has **passed** `pos` in the move direction, or stalled (no change for max(2/`FreqActual`, 0.5 s): message on Display). Leaves with an error on `Run.Abort`; `Close` then stops the motor | `WaitPos` |
| `Wait()` | `WaitPos(Goal)` | `WaitStep` |
| `Move(goal)` | `Go(goal); Wait();` | `MoveStep(Wait=TRUE)` |
| `Stop()` | send stop, `Dir = 0`, then `Tell()` until the position does not change (the motor decelerates) | `StopStep` |
| `Tell()` | real position from the device, cached in public `Pos` and shown on the Display page | `TellPos` |
| `SetVel(freq)` | set speed; set per motion (CONT, Trim), restore `Freq` afterwards | `SetVel` |
| `Estimate(t)` | position from time: trapezoid profile (`FreqMin`, `FreqDelta`, `FreqActual`) from the last real `(t0, p0)` | new, planned (E) |

Public fields: `Pos` (last real position, hardware steps), `Goal`, `Dir` (+1, -1, 0 = not moving), `FreqActual`.
`Go` computes `Dir` from the cached `Pos`; if `Dir == 0` nothing is sent and `WaitPos` returns at once.
The position is shown on the Display page only at the end of `WaitPos` and in `Stop`, not at every poll.
Stepper `Mode`: `SINGLE` steppers move and wait one at a time; `MULTI` steppers are started together and waited afterwards (C: `Mode != STEP_MULTI`). Continuous motion is decided only by `Loop.Cont`.

Usage patterns:
- Multi-step: `Go` for all steppers, then `WaitPos` for all.
- Continuous: `SetVel; spc start; Go(stop); WaitPos(intermediate)...; WaitPos(stop)` (same order as C).
- Trim CONT: `spc.Start; GoCont(far, time); loop { wait; take; if (success) Stop(); }; spc.Stop; if (!success) { Wait(); Move(best); }`.
- Run.Step: `Init; Move(goal); [Oscill]; [Move(home)]; Close`.

Slow position readout (up to ~50 ms) **[planned, E]**: use `Estimate(t)` for real-time decisions. Real readings are timestamped at the midpoint between request and reply and reset `(t0, p0)`.
### Estimated position: `Step.FastPos`
`Tell` asks the device and can take tens of ms. `FastPos(time)` answers at once: last estimate + speed * time (PC clock), inside the movement in progress.
- The task `Follow` reads the real position, waits `TELL_POS_ms` (constant of each device), and again until the motor arrives.
- Each reading corrects 30% of the difference, so the jitter of the readings is averaged. A difference that cannot be jitter is corrected at once.
- If the real position does not change for 0.5 s, the measurement stops with an error.
- Limits: during the acceleration the estimate is a little ahead until the first readings. The device reads its position at an unknown moment while it answers: the middle is assumed, so there can be a small constant shift.
- `Wait` = `POS` needs a stepper in `RANGE`; with more than one, the one on the fastest loop is used.
- Simulated on 10 ms histograms, with a stepper that takes 20 ms to answer and is 3% slow: error below 1 interval, against 6 for the nominal position.
Long-term: stepper pulses into a spare Time Tagger input for exact positions in the photon time base.

Why no threads in `Step`: an earlier version ran each move in a `Task` with a `CancellationTokenSource`; it was replaced (Dec 2026) because only blocking moves were used, it had a dispose/cancel race, and polling for exact equality could hang forever.

## Spc (acquisition)
Abstract `Spc` + devices (`SpcSwab`, `SpcSimMulti`, `SpcSimDos`). The base class has the task and the ring, subclasses only the device I/O (`...Dev` methods).
Order in the task: `WaitEnd` → (`StopDev`, if the board did not decide the end) → `TimeEffDev` → `GetDev` → `RestartDev` → `CopyDev`. The restart comes before the copy, to keep the dead time short.
Simulators have `Sim` in the name (rules in `rules.md`). Files in `repo` (e.g. `Abdomen.Mua`): a missing wavelength is interpolated linearly, outside the file there is an error. `SpcSimDos` simulates a realistic measurement from `DosPage`, with one detector. `SpcSimMulti` is simpler and has many detectors and boards.
Simulated attenuation: the position of `StepSimAtt` in user units is the attenuation `Att` in dB (40 dB = signal 10000 times lower). `Data.SimAtt` is the list of these steppers, and `Data.Trans()` their total transmission now, 10^(-dB/10). The simulated `Spc` multiplies the signal by it. It reads it from its task at any time, so it follows the movement. `SpcSimDos` applies the mean transmission over the acquisition; `SpcSimMulti` the value at the end of the acquisition.
No `static` variables in `Spc`, `Step` or `Data`: a second sensor must be possible later.

## Trim
`Trim` (`src/core/Trim.cs`) moves one stepper until the value of one ROI passes `Goal`: `AREA` in counts/s (effective time) or `WIDTH` in ps. It works with any `Step` and any `Spc`.
It works at each step of its `Loop`, after the steppers have moved, before or after the Break (`OnBreak`). With `Loop` NONE: only once, at the first pass. It starts from where the stepper is.

1. **First histogram, without moving.** If the goal is already reached, nothing moves.
2. **Scan**, at most `Num` trials of `Delta` (user units), fewer at `MinHw`, `MaxHw`.
   - `LIGHT`: move, wait, acquire for `Time`, check.
   - `CONT`: one movement at a speed of `Delta` / `Time`. As in a loop with `RANGE`, `Spc` starts once and takes one histogram after the other (`GoCont`, same `Wait`), and the position of each one is `PosMean`. The motor stops as soon as the goal is reached.
3. **End.** Goal reached: the stepper stays where it is, no step back. Not reached: it goes to the best point, without messages. It is a normal result, and with an impossible goal it finds the maximum or the minimum. The best is chosen among all the points, so the trend can go up and down.

| Scan | Goes | Success | Best |
|---|---|---|---|
| `UP`, `DOWN` | position grows, falls | `Sign` HIGHER: value > Goal. LOWER: value < Goal | highest or lowest |
| `MIDDLE` | first back by Num * Delta / 2, then up | same | same |
| `RANGE` | value between Low and High: it does not move. Below Goal: where the signal grows. Above: where it falls | value on the other side of Goal, `Sign` not used | nearest to Goal |

- `Delta` is only a size, its sign is ignored. If it is less than one step of the motor (`Delta` * `Factor`), there is an error at Init.
- `RANGE` must know where the signal grows: `Sign` of the stepper (Step page), `POS` = with the position, `NEG` = against it, e.g. an attenuation in dB.
- `CONT`: the value is the mean over an interval, and the motor stops after it, so it ends about one interval beyond the goal. A smaller `Delta` is more precise.
- `Wait` in `LIGHT`, and in the first histogram: `SPC`, or `DELAY` for all the others.
- `Status` shows ROI values, position and trial during the Trim, `Display` shows the plot. Until the plot is refreshed separately (stage E), a refresh slower than `Time` delays the stop of the motor.
- `WIDTH`: a point with fewer than `MIN_AREA` counts in the ROI (constant in `Trim.cs`) is ignored, because its width is falsely small. If all are ignored, the stepper goes back to the start. It replaces `AREAWIDTH` of TRS.
- Errors at Init: ROI not valid, stepper NONE, stepper on a loop with `Cont`, Trim on a loop that advances while another stepper is in `RANGE`.
- `FileName`: file `trm/FileName.TRM` with a ROI for each value of the loop of the Trim, instead of `Roi`. Two columns: loop value, ROI number as on the screen (from 1). 0 or -1 = no Trim at that value: the stepper does not move and `Spc` is not stopped. Every loop value must be in the file, in any order; other values are ignored. Read and checked at Init (`Trim.ReadRoi`).
- `Prompt`: after the measurement, also after an Abort or an error, it asks where to save the positions found (`Trim.Save`).
  - The name suggested is the one of the data file, in `pos/`, with `_TRIMn` added if more than one Trim has `Prompt`. Cancel = not saved. To use the file, write its name in the Step page.
  - The new file starts from the `.pos` file of the stepper, if there is one: the rows of the loop values where the Trim worked get the new position, the others stay. Without file: only the values found. Labels = values of the loop of the Trim, so a Loop is needed. If an outer loop repeats the Trim, the last position is saved.
  - Then it asks whether Home becomes 0 (C: `SET HOME TO ZERO`): all the positions are shifted. Asked only if the row of Home is in the file and is not already 0.
  - If the file chosen exists, its old version is kept with an `x` before the name (C: button `SAVE & COPY`).

## Data file
`Store`, as in TRS: header of 764 bytes, then for each loop pass and each page a sub-header of 204 bytes and the histogram (`uint`, 4 bytes per bin). Packed, no padding.
- **Header**: same fields and order as `sHeader2` in TRS. It has room only for LOOP3-5. `FrameNum` = all the passes, `RamNum` = 1. Not in TRS2, so 0: `MeasNorm`, labels, `Const` (n, rho, thickness), Mamm.
- **Sub-header**: always present, same length as in TRS but new content (`SubHeadVer` = 2, it is 1 in TRS). No program read the old one.

| Byte | Type | Field |
|---|---|---|
| 0 | int | `Pass`, from 0 |
| 4 | int | `Page`, from 0 |
| 8 | int | `Board`, from 1 |
| 12 | int | `Det`, from 1 |
| 16 | int[5] | `Loop`: index of LOOP1..LOOP5, from 0 |
| 36 | int[5] | `LoopVal`: value of LOOP1..LOOP5. In `RANGE` and `CONT`: beginning of the interval |
| 56 | double | `Start`: s, from the time in the header |
| 64 | double | `TimeNom`: s |
| 72 | double | `TimeEff`: s |
| 80 | double[10] | `Pos`: mean position of STEP1..STEP10 during the acquisition, user units |
| 160 | 44 bytes | free, 0 |

NumPy type to read it:
```python
sub = np.dtype([('Pass','<i4'), ('Page','<i4'), ('Board','<i4'), ('Det','<i4'), ('Loop','<i4',5), ('LoopVal','<i4',5),
                ('Start','<f8'), ('TimeNom','<f8'), ('TimeEff','<f8'), ('Pos','<f8',10), ('Free','V44')])
data = np.fromfile(path, np.dtype([('Sub', sub), ('Hist', '<u4', NUM_BINS)]), offset=764)
```
**Settings**: if `Set.Store.SaveSet` is on, all the settings go in a `.json` with the same name beside the `.DAT`, written at Init. `LoadSet` reads it. Only the `.DAT` is checked for overwriting: with a new name the `.json` follows it, and an old `.json` is overwritten. No data file, no `.json`.
Files written by TRS2 before 28 Dec 2026 had a header of 256 bytes and no sub-header.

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
Trim calls `roi[i].Calc` for its own ROI; the others only with `Status`. `Run.CheckTrim()` (Measure only) stops at Init if a Trim in use (`Step >= 0`) points to a ROI that is not `Valid`. `Trim.Roi` defaults to 0 (ROI_01).
Results live only in `Run.roi` and in the Display rows: never in `Set`, never saved.
