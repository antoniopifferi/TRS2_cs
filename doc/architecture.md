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
- Flags written by the GUI and read by the worker are `volatile`.
- Display updates are throttled (a few Hz), independent of the acquisition rate.

## Main loop
Same structure as C `KernelGen`: for each loop index, `loopGet` → `decideAction` → execute the `Action` flags in a fixed order.
New features are added as new `Action` flags, not as special cases inside the loop.

## Step (stepper / actuator)
Abstract `Step` + one subclass per device (`StepMicro`, `StepTest`). The base class has the logic, subclasses only the device I/O (`...Dev` methods).
No `Task` inside `Step`: the controller is already asynchronous, so starting a move just means not waiting for it.

| Method | Meaning | C original |
|---|---|---|
| `Go(goal)` | clamp to `MinHw/MaxHw`, store direction, send the command, return immediately | `MoveStep(Wait=FALSE)` |
| `WaitPos(pos)` | poll until the position has **passed** `pos` in the move direction, or stalled (no change for ~2 step periods), or `Abort` | `WaitPos` |
| `Move(goal)` | `Go(goal); WaitPos(goal);` | `MoveStep(Wait=TRUE)` |
| `Stop()` | send stop, then `Tell()` (the motor decelerates) | `StopStep` |
| `Tell()` | real position from the device, cached in public `Pos` and shown on the Display page | `TellPos` |
| `SetVel(freq)` | set speed; set per motion (CONT, Trim), restore `Freq` afterwards | `SetVel` |
| `Estimate(t)` | position from time: trapezoid profile (`FreqMin`, `FreqDelta`, `FreqActual`) from the last real `(t0, p0)` | new |

Usage patterns:
- Multi-step: `Go` for all steppers, then `WaitPos` for all.
- Continuous: `SetVel; Go(stop); spc start; WaitPos(intermediate)...; WaitPos(stop)`.
- Trim CONT: `Go(far); loop { wait time/spc/pos; measure; if (success) { Stop(); break; } }; Tell(); Move(best)`.
- Run.Step: `Init; Move(goal); [Oscill]; [Move(home)]; Close`.

Slow position readout (up to ~50 ms): use `Estimate(t)` for real-time decisions. Real readings are timestamped at the midpoint between request and reply and reset `(t0, p0)`.
Later (phase 5): a per-stepper tracker task polls `Tell` during motion (then `Go/Stop` need a lock on the port); fast acquisitions are timestamped and given positions afterwards by interpolation between real readings.
Long-term: stepper pulses into a spare Time Tagger input for exact positions in the photon time base.

## Spc (acquisition)
Abstract `Spc` + devices (`SpcSwab`, `SpcTest`). For fast continuous scans: acquire continuously and split into time bins; no start/stop per acquisition.

## Phases
0 Scope · 1 Core cleanup (Step API, flags, Close, errors) · 2 Measure parity with C (same settings → same data) · 3 Run.Step · 4 Trim · 5 Performance (tracker, continuous fast scans, background saving) · 6 Extras.
Each phase: port → test with `StepTest`/`SpcTest` → test on hardware → update `port-map.md` → commit.
