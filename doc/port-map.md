# TRS → TRS2 port map

C functions refer to `TRS/SOURCES/Measure.c` unless noted. Status: `todo` · `partial` · `ported` (simulators) · `hw` (tested on hardware) · `skip` (not planned).
Devices kept: steppers **MICRO**, **TEST**; acquisition **SWAB** (Swabian Time Tagger), **TEST**. Others are `skip` until needed. *(To confirm.)*

## Main flow
| C | C# | Status | Notes |
|---|---|---|---|
| `Measure`, `KernelGen` | `Run.Measure` | partial | |
| `SetLoopActual`, `CalcLoopIndex` | `Run.loopGet` | partial | loop `Invert` (`InvertIndex`) not yet; order: LOOP5 inner (fastest), LOOP1 outer |
| `DecideAction` | `Run.decideAction` + `Run.Action` | partial | see action table below |
| `Oscilloscope`, `RunOscilloscope` | `Run.Oscill` | partial | no Abort yet |
| `RunDoStep`, `DoStep` | `Run.Step` | todo | phase 3 |
| `GetCommand` (Continue/Abort) | `Set.Display.Continue`, `Run.Abort` | partial | `Run.Abort` checked in the loop and in `WaitPos`; no GUI button yet; `Continue` not `volatile` |
| `CompleteParmS` | `Set` | partial | |
| `CloseMeasure` | end of `Run.Measure` | partial | steppers never closed |
| `InitBreak` | | todo | breaks with oscilloscope |
| `CheckJump` | | todo | decide if needed |

## Action flags (`DecideAction`)
| C flag | C# | Status |
|---|---|---|
| `MoveStep`, `WaitStep` | `Action.moveStep` | ported: `MULTI` steppers move together |
| `StartCont`, `WaitCont` | | todo |
| `Trim` | | todo (phase 4) |
| `Break` | | todo |
| `SpcTime`, `SpcReset`, `SpcStop`, `SpcOut`, `WaitEnd` | `startSpc`, `stopSpc` | partial |
| `DataSave` | `Action.Save` | partial |
| `DisplayPlot`, `DisplayRoi`, `DisplayStatus` | `displayPlot`, `Action.CalcRoi`, `Action.DisplayRoi` | partial: ROI ported, status todo |
| `CheckJump`, `DoJump` | | todo / decide |
| `WaitChrono` | | todo / decide |
| `MoveSwitch`, `StartSync`/`StopSync`, `StartOma`/`StopOma`, `Ophir`, `StartAdc`/`WaitAdc`, `StartFlow`/`StopFlow`/`SpcFlow`, `*Mamm*`, `ScReInit.*`, `SwabNewFile`, `ReconsPy`, `NewFrame`, `ReadUIR` | | skip / decide |

## Step
| C | C# | Status | Notes |
|---|---|---|---|
| `InitStep`, `CloseStep` | `Step.Init`, `Step.Close` | ported | `Close` called at end of `Run.Measure` |
| `InitPos` | `Step.InitPos` | ported | |
| `DefineHome` | | todo | |
| `CalcGoal` | `Step.CalcGoal` | partial | loop invert missing |
| `MoveStep`, `WaitStep`, `WaitPos` | `Step.Go`, `Step.WaitPos`, `Step.Wait`, `Step.Move` | ported | passed-goal or stall (max(2/freq, 0.5 s)) or `Run.Abort` |
| `StopStep`, `TellPos`, `SetVel` | `Step.Stop`, `Step.Tell`, `Step.SetVel` | ported | |
| `StartCont`, `WaitCont` | | todo | speed per loop; `CONT_STEP` / `CONT_RANGE` |
| — | `Step.Estimate` | todo | new: position from time |
| `*Micro` (`InitMicro`, `MoveMicro`, `TalkMicro`, ...) | `StepMicro` | partial | check `goal - 1` for negative goals on hw |
| other devices (`*Newp`, `*Tio`, `*Pi`, `*Standa`, `*Ard`, `*Cham`, `*Esp300`, `*Pwm`, `*Mono`, ...) | | skip | |

## Spc
| C | C# | Status | Notes |
|---|---|---|---|
| `SpcInit`, `SpcClose`, `SpcReset`, `SpcTime`, `SpcStop`, `SpcWait`, `SpcOut`, `SpcGet` | `Spc` | partial | |
| `*Swab` (`InitSwab`, `GetDataSwab`, `StartSwab`, ...) | `SpcSwab` | partial | |
| `WaitEnd`, `WaitCount` | | todo | wait types: time, delay, spc, count, pos |
| `CalcArea`, `CalcWidth`, `GetRange` | `Roi.Calc`, `Run.InitRoi` | ported | Area total counts; Peak, Width in ps; `Fract = 0` → Width = (Last-First)·BinWidth; range clipped |
| other boards (`*Spc300`, `*Spcm`, `*Mharp`, `*Hydra`, `*TH260`, `*SC1000`, `*Spad`, `*Nirs`, `*Luca`, ...) | | skip | |

## Trim (phase 4)
| C | C# | Status | Notes |
|---|---|---|---|
| `InitTrim` | `Trim.Init` | todo | C bug: `numread` incremented for every loop value; "not enough points" check is inside the read loop |
| `AutoTrim` | `Trim.Auto` | todo | several commented "patch" variants for the CONT end; rewrite cleanly with `Go/Stop/WaitPos` |
| `CheckTrimGoal` | `Trim.Check` | todo | `TARGET_AREAWIDTH`: dangling `else` in the nested `if` — check intended logic |
| `SaveTrim` | `Trim.Save` | todo | |

## Data and display
| C | C# | Status | Notes |
|---|---|---|---|
| `InitMem`, `CloseMem`, `DataCopy` | `Data` | partial | |
| `InitDataFile`, `DataSave`, `CompileHeader`, `CloseDataFile` | `Store` | partial | decide: keep the C file format for existing analysis tools? |
| `InitDisplay`, `DisplayPlot`, `DisplayRoi`, `DisplayStatus` | `Display` + `DisplayPage` | partial | ROI table (REF/SIG/REFSIG_/MANUAL), Ref/Sig box, zoom box ported; status todo |

## Open points
| Item | Phase | Notes |
|---|---|---|
| `Abort` in `Run.Oscill` | 1 | loop checks only `Continue` |
| try/finally in `Run.Measure` | 1 | close steppers/spc/store after an exception |
| GUI Abort button, `volatile` `Set.Display.Continue` | 1 | |
| MICRO negative goals | hw | `StepMicro.MoveDev` sends `goal - 1`; check what `TellPos` reports |
| `Step.Estimate(t)` | 4 | with Trim |
| non-blocking, throttled display | 4 | `UpdatePlot` uses `Dispatcher.Invoke`; matters for Trim timing |
| delete "Step Movement Behavior" in `.github/copilot-instructions.md` | — | by hand, protected file |
