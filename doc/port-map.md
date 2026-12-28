# TRS → TRS2 port map

C functions refer to `TRS/SOURCES/Measure.c`, branch `SwabAP`. The stage (A-I) is the one in `strategy.md`, `low` = low priority, no fixed stage.
Status: `todo` · `partial` · `ported` (simulators) · `hw` (tested on hardware) · `drop` (not ported).

## Main flow
| C | C# | Status | Stage | Notes |
|---|---|---|---|---|
| `Measure`, `KernelGen` | `Run.Measure` | partial | B | acquisition stopped during moves, see `architecture.md`. Break, Invert missing |
| `CompleteParmS` | `Set`, then `P` | partial | low | frozen copy `P` missing (change 2, low priority) |
| `SetLoopActual` | `Run.LoopGet` | partial | B | LOOP5 inner, LOOP1 outer. `Invert` missing |
| `CalcLoopIndex` | `Run.SetAcq`, `Acq.Loop` | ported | | loop numbers for the sub-header |
| loop part of `CompleteParmS` | `Set.Loop.Num`, `Val`, `Step.InitPos` | ported | | First > Last goes down, with any sign of Delta. Delta = 0 not handled |
| `DecideAction` | `Run.DecideAction` + `Run.Action` | partial | B | see the action table |
| `Oscilloscope`, `RunOscilloscope` | `Run.Oscill`, `Run.Oscilloscope` | ported | | `SkipOscill` missing (B) |
| `GetCommand` | `Run.Abort`, `Set.Display.Continue` | ported | low | buttons work; `Continue` to be moved to `Run` as `volatile` with `P` |
| `CloseMeasure` | `Run.Loop`, `Run.Close` | ported | | closes everything also after an error. Steppers go Home only at the normal end (in C also after an Abort) |
| `UpdateTag` | | todo | B | file tag + 1 after each measurement |
| `Autorun` | | todo | B | repeat until Abort. To confirm |
| `ErrHandler`, `Failure` | `Err` | ported | A | C goes on after `ErrHandler`; C# stops. Pop-up through `Display.Error`, opened in `App.xaml.cs` |
| `RunDoStep`, `DoStep` | `Run.Step` | todo | E | |
| `InitBreak` | | todo | B | Break at every step, or from a file |
| `CheckJump` | | todo | H | C fills the skipped part of the file with zeros |
| `InitFilter`, `DataCopy` | `Data` | todo | H | only a table detector → page (-1 = discard), without geometry |

## Action flags (`DecideAction`)
| C flag | C# | Status | Stage |
|---|---|---|---|
| `MoveStep`, `WaitStep` | `Action.MoveStep`, `Action.Step` | ported | |
| `SpcTime`, `SpcReset`, `SpcStop`, `SpcOut`, `WaitEnd` | `Action.StartSpc`, `Action.StopSpc`, `Action.WaitEnd`, `Action.CopyArchive` | ported | |
| `Break` | | todo | B |
| `Trim` | `Action.Trim`, `Run.AutoTrim` | ported | |
| `DataSave` | `Action.Save` | partial | C |
| `DisplayPlot`, `DisplayRoi` | `Action.DisplayPlot`, `Action.CalcRoi`, `Action.DisplayRoi` | ported | |
| `StartCont`, `WaitCont` | `Action.StartCont`, `Action.WaitCont` | ported | |
| `StartFlow`, `SpcFlow`, `StopFlow` | | todo | H |
| `CheckJump`, `DoJump` | | todo | H |
| `StartSync`, `StopSync` | | todo | H |
| `SwabNewFile` | | todo | D |
| `MoveSwitch` | `Action.Step` | drop | Leoni becomes a `Step` |
| `*Mamm*`, `ScReInit.*`, `*Oma`, `Ophir`, `*Adc`, `WaitChrono`, `NewFrame`, `ReconsPy`, `ReadUIR` | | drop | |

## Step
| C | C# | Status | Stage | Notes |
|---|---|---|---|---|
| `InitStep`, `CloseStep`, `InitPos` | `Step.Init`, `Close`, `InitPos` | ported | | missing loop values are interpolated (C: only exact labels). Negative positions are rounded to the nearest step: C can differ by 1 step |
| `MoveStep`, `WaitStep`, `WaitPos` | `Step.Go`, `WaitPos`, `Wait`, `Move` | ported | | passed goal, stall (max(2/freq, 0.5 s)) or Abort |
| `StopStep`, `TellPos`, `SetVel` | `Step.Stop`, `Tell`, `SetVel` | ported | | |
| `CalcGoal` | `Step.CalcGoal` | partial | B | Invert missing |
| `DefineHome` | | todo | F | needed only by Standa |
| `StartCont`, `WaitCont` | `Run.StartCont`, `Run.TimeCont`, `Step.GoCont` | partial | B | C `CONT_STEP` = `CONT`, but the last pass stays at Last. Each interval begins where the motor is, without a second move. `Invert` missing |
| — | `Step.Estimate` | todo | E | position from time |

| Device | C | C# | Status | Stage | Notes |
|---|---|---|---|---|---|
| MICRO | `*Micro` | `StepMicro` | partial | D | C# sends text (`1G100`), C sends 4 binary bytes: which controller? Two axes on one COM not possible yet. Check `goal - 1` for negative goals |
| Simulated attenuator | — | `StepSimAtt` | ported | | gives `Data.Trans()` |
| Arduino | `*Ard` | | todo | F | text protocol, like MICRO in C#. C does not wait for the end of the move |
| Leoni switch | `*SwitchLeoni` | | todo | F | `ch%d`, 57600 baud, no position readout |
| Manny | `*Manny` | | todo | F | goal 1 = on, 2 = off; slow (waits of several seconds) |
| Wavemeter | `*Wave` | | todo | F | only reads; needs the HighFinesse software running. 64-bit DLL available |
| Standa | `*Standa`, `*Standa2` | | todo | F | two controllers: 8SMC1 (USB) and 8SMC4 (COM). 64-bit DLL needed. C waits for an exact position |
| PI | `*Pi` | | todo | F | `MercLib.dll` is 32-bit: serial protocol instead |
| DMD | `*DmdTx` | | todo | H | if doable: works with flow; own 32-bit DLLs to be rebuilt; parameters typed in a console |
| all others | | | drop | | |

## Spc
| C | C# | Status | Stage | Notes |
|---|---|---|---|---|
| `SpcInit`, `SpcClose`, `SpcReset`, `SpcTime`, `SpcStop`, `SpcWait`, `SpcOut`, `SpcGet` | `Spc` | ported | | C `P.Spc.Trash` (set by `MoveStep`, `Oscilloscope`, `AutoTrim`) becomes `Action.StopSpc`: `Spc` is stopped, and `Stop` discards the old histograms |
| `CalcTime` | `Spc.TimeEffDev`, `Acq.TimeEff` | ported | | effective time of each board. Swabian: to test on hardware |
| `WaitEnd` | `Set.Spc.Wait`, `Spc.WaitEnd`, `Run.WaitEnd` | partial | B, H | SPC, DELAY, TIME, POS done. TIME keeps the period (in C it did not, if the board restarts at each pass). POS: C calculates the goal only once per sweep, so it does not work with RANGE. MARKER in H |
| `WaitCount` | | todo | later | needs a quick way to read the data often |
| `CalcArea`, `CalcWidth`, `GetRange` | `Roi.Calc`, `Run.InitRoi` | ported | | Area in counts; Peak, Width in ps; `Fract = 0` → Width = (Last-First)·BinWidth |

| Board | C | C# | Status | Stage | Notes |
|---|---|---|---|---|---|
| Swabian | `*Swab` | `SpcSwab` | partial | D | missing: SplitFile. Effective time, DELAY and TIME to test on hardware |
| Simulators | `*Test` | `SpcSimMulti`, `SpcSimDos` | ported | | `SpcSimMulti` is TEST of TRS, `SpcSimDos` is new |
| MultiHarp | `*Mharp` | | todo | G, H | `mhlib64.dll` is in the TRS repository. Flow (T3) in H |
| HydraHarp | `*Hydra` | | todo | G | library similar to MultiHarp. 64-bit DLL needed |
| SPC130 | `*Spcm` | | todo | G, H | `SPC130` and `SPC630` share the code. 64-bit DLL needed. Flow in H |
| SC1000 | `*SC1000` | | todo | G | 64-bit DLL needed. The most special cases in C: port only the plain histogram first |
| all others | | | drop | | |

## Trim (B, change 11; hardware in E)
| C | C# | Status | Notes |
|---|---|---|---|
| `InitTrim` | `Trim.ReadRoi` | ported | `.TRM` file, same format as in C, where only 0 is no Trim (here also -1). C bug: `numread` grows for every loop value; the "not enough points" check is inside the read loop |
| `AutoTrim` | `Trim.Auto` | ported | only `CONT` and `LIGHT` (the other types have no code in C). After a success the stepper stays where it is, otherwise it goes to the best point (C: only with `POS`). In C the Swabian is missing from `is_any_SPC`, so its counts add up over the trials: do not compare with TRS on Swabian |
| `CheckTrimGoal` | `Trim.Check` | ported | only `AREA` and `WIDTH`. `Sign` decides the success (C: the direction of the movement did). In `RANGE` the direction comes from `Sign` of the stepper (C: the signal had to grow with the position; `Sign` was only for old motors). Counts are divided by the effective time (`Acq.TimeEff`). C `TARGET_AREAWIDTH` is replaced by `MIN_AREA` |
| `SaveTrim` | `Trim.Save` | ported | the name suggested is the one of the data file (C: the `.pos` file of the stepper is overwritten). The copy of an existing file is always made. Loop values missing in the old file are added |
| branch `BinaryTrim` (2019) | | decide | binary search, "working on DOS", never merged in `SwabAP` |

## Data and display
| C | C# | Status | Stage | Notes |
|---|---|---|---|---|
| `InitMem`, `CloseMem` | `Data` | ported | | |
| `InitDataFile`, `DataSave`, `CloseDataFile` | `Store` | partial | C | histograms saved. If the file exists: `Display.AskFile` |
| `CompileHeader` | `Store.CompileHead` | ported | | 764 bytes, checked with the structure of `MEASURE.H`. Labels, `Const`, Mamm are 0 |
| `CompileSub` | `Store.CompileSub` | ported | | 204 bytes, new content: see `architecture.md` |
| `SaveSet`, `LoadSet` | JSON, `Store.SaveSet` | ported | | also beside the `.DAT`, flag `SaveSet` |
| `InitDisplay`, `DisplayPlot`, `DisplayRoi` | `Display` + `DisplayPage` | ported | E | plot refresh still blocks the worker |
| `DisplayStatus`; plot, ROI and status every N loops | | todo | E | |
