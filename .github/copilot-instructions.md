# Copilot Instructions

Follow `CLAUDE.md` and the files it lists. All coding rules are in `doc/rules.md`.

GUI details:
- WPF pages are in `src/gui/pages`.
- CommunityToolkit.Mvvm only where WPF binding needs it. Its `On...Changed` callbacks are in `Set.cs`.
- `Set.cs`: nested classes are `partial`, with suffix `Data`; collections have singular names (`Loop`, `Step`, `Trim`, `Roi`).
- Boolean settings: label on the left, `CheckBox` on the right, as in `ParmPage`.
- Plot colours: named ScottPlot colours, the first curve is Yellow.
