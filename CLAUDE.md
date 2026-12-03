# TRS2

C# (WPF, .NET 10) control programme for lab instrumentation, rewriting the ANSI C / LabWindows programme in repo `antoniopifferi/TRS`.

Read before working:
- `doc/architecture.md`: threading, Step/Spc design, phases. It takes precedence over the "Step Movement Behavior" section of `.github/copilot-instructions.md`.
- `doc/port-map.md`: C function → C# class, status. Update it when a piece is ported or tested.
- `.github/copilot-instructions.md`: coding style (short, compact, public fields, minimal checks).

Rules:
- Treat the C sources as a read-only reference. Explain the C behaviour and propose a plan before porting a piece.
- Keep instrument classes (`src/core`, `src/step`, `src/spc`) free of WPF/ScottPlot references.
- Test with `StepTest`/`SpcTest` before hardware.
