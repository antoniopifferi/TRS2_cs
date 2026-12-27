# TRS2

C# (WPF, .NET 10) control programme for lab instrumentation. It replaces the ANSI C / LabWindows programme in repo `antoniopifferi/TRS`, branch `SwabAP`.

Read before working:
- `doc/strategy.md`: goal, decisions, stages, open questions.
- `doc/rules.md`: what never to do, style, how to add a device, checklist. It also applies to students.
- `doc/architecture.md`: how things work. **[planned]** = decided, not in the code yet.
- `doc/port-map.md`: C function → C# class, with status. Update it when a piece is ported or tested.

Working method:
- One task per chat, named after its stage (e.g. "B: Invert loop").
- The C sources are a read-only reference. Explain what the C code does and agree a plan before porting.
- For structural changes, propose first and wait for the answer.
- Test with the simulators (`StepSim...`, `SpcSim...`) before hardware. Only the user tests on hardware.
- Do not build things listed as "not now" or "not to do" in `strategy.md`.
