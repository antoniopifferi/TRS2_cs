# TRS2 rules

For everyone who changes the code: Antonio, students, Claude, Copilot. If a rule gets in the way, ask Antonio, do not work around it.

## Never
1. Never add a special case for one device or one experiment in `Run.cs`. Device code stays in the device file. Special cases are what made the TRS kernel hard to read.
2. Never talk to hardware from the GUI, and never use WPF, ScottPlot or `MessageBox` in `src/core`, `src/step`, `src/spc`. Use `Display`.
3. Never start a thread or a `Task` inside a device.
4. Never wait without a way out. Every wait loop calls `Run.Check()`, every serial port has a timeout.
5. Never ignore an error code. Vendor functions go through `Err.Check`. Errors stop the measurement.
6. Never make a branch for a setup. Setups differ only in their settings file.
7. Never change the `.DAT` format.
8. Never change `Run.cs`, `Step.cs`, `Spc.cs`, `Data.cs` or `Store.cs` as part of a device job, except the one line that adds the device (see below). If a device seems to need more, stop and ask.

## Style
- Short, simple, compact. One instruction per line, no blank lines inside a function, opening brace on the declaration line.
- Public fields. No get/set unless WPF binding needs it. No interfaces, no factories, no extra layers.
- Same names as TRS where possible (`Init`, `Move`, `Tell`, `Trim`, `Loop`, `Roi`).
- The operation stays visible as separate named steps: Init → Loop → Close.
- The user is in charge of the values: no input checks, except where a wrong value could damage hardware or silently spoil data.
- Comments say why, or give the unit. Old code is deleted, not commented out: git keeps it.
- Units: ps for time in the histogram, s for acquisition time, user units for positions shown or typed.
- Settings in lists count from 0 in the code and from 1 on the screen.
- Settings pages follow the existing ones in `src/gui/pages` (`ParmRow`, `DataGrid`). `double` boxes use `UpdateSourceTrigger=LostFocus`.

## How to add a stepper
Everything that takes a number is a `Step`: motor, switch, laser on/off, wavelength.

1. Copy `src/step/StepMicro.cs` to `StepXxx.cs` and rename the class.
2. Fill only what the device can do:

| Method | Does |
|---|---|
| `InitDev` | open, set up, check that the device answers |
| `MoveDev(goal)` | send the command and return at once |
| `TellPosDev` | return the real position, in device units |
| `TELL_POS_ms` | constant: pause (ms) between two readings of the position during a continuous movement. Longer if the readings disturb the motor |
| `SetVelDev(freq)` | set the speed, if there is one |
| `StopDev` | stop now |
| `CloseDev` | leave the device safe and release it, even after an error |

3. Add one line in `Run.InitStep` and the name in the list of `StepPage.xaml`.
4. Vendor DLL: 64-bit, in `lib/`, with its `[DllImport]` lines in one file, `XxxDll.cs`.

A new board works the same way: copy `SpcSimMulti.cs`, then use `src/spc`, `Run.InitSpc` and `ParmPage.xaml`.

## Simulators and virtual devices
- **Simulator**: an instrument made only of software, to test the kernel, Trim, display and data file. One class in its own file, `SpcSimXxx` or `StepSimXxx`, `SIM_XXX` in the `Type` list.
- **Virtual mode**: the real driver, fed by the virtual device of the vendor or by a recorded file (Swabian `VIRTUAL`). It is an option in the page of that device, only if the vendor provides it.
- No general Real/Virtual flag, and no simulated part inside a real device.
- Simulators act on each other only through shared quantities in `Data`, like `Data.Trans()`, never directly. Real devices never use these quantities.

## Before every commit
- [ ] It compiles without new warnings.
- [ ] The programme in `test/` passes.
- [ ] Tested on the device: Init, move, Abort during a move, unplugged cable, two measurements in a row.
- [ ] Only the files of this job are changed.
- [ ] `port-map.md` updated.
- [ ] Commit message: stage and what, e.g. `F: StepLeoni working`.

Students work on their own branch, one job each, and Antonio merges it. The branch is deleted after the merge.
