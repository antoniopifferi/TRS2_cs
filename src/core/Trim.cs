using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace TRS2 {
    // Optimiser: moves a stepper until the Area (counts/s) or the Width (ps) of a ROI passes the goal, otherwise to the best point (C: AutoTrim).
    // Rules in doc/architecture.md. Spc is stopped before and after, because a Trim is one of the things that disturb (Run.Disturb)
    public sealed class Trim {
        const int MIN_AREA = 1000;       // counts in the ROI: with fewer the width has no meaning (it is falsely small), and the point is ignored
        static readonly string TRM_DIR = Path.Combine(Konst.ROOT, "trm");
        const string TRM_EXT = ".TRM";
        private readonly int iT;
        private readonly SetData.TrimData set;
        private readonly Step step;
        private readonly Spc spc;
        private readonly int[] rois;     // ROI for each step of the loop, or only one
        private Roi roi = null!;         // ROI of the actual step
        private readonly Dictionary<int, double> found = [];   // final position (user units) for each loop value, see Save
        private long origin, delta;      // steps
        private int dir;                 // direction of the scan: +1 = the position grows
        private bool higher;             // success = value higher than Goal, otherwise lower
        private int num;                 // trials, fewer than set.Num if the stepper has a limit
        private int trial, trialBest;    // 0 = before moving
        private double best;             // best value until now
        private long posBest;            // steps
        private bool success;

        public Trim(int index, Step step, Spc spc) {
            iT = index;
            set = Set.Trim[iT];
            rois = ReadRoi(iT);
            this.step = step;
            this.spc = spc;
        }

        // ROI for each step of the loop of the Trim, from 0, -1 = no Trim. Without file: only one, always the same (C: InitTrim).
        // File: loop value, ROI as on the screen (from 1), 0 or -1 = no Trim. Every loop value must be there
        public static int[] ReadRoi(int iT) {
            var t = Set.Trim[iT];
            if (string.IsNullOrEmpty(t.FileName)) return [t.Roi];
            string path = Path.Combine(TRM_DIR, t.FileName + TRM_EXT);
            if (t.Loop < 0) throw new InvalidDataException($"Trim {iT + 1}: file {t.FileName} needs a Loop");
            if (!File.Exists(path)) throw new FileNotFoundException($"Trim {iT + 1}: file {path} not found");
            Dictionary<int, int> table = [];
            foreach (string row in File.ReadLines(path)) {
                string[] f = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                if (f.Length < 2) continue;
                if (!int.TryParse(f[0], out int label) || !int.TryParse(f[1], out int number)) throw new InvalidDataException($"Invalid row in {path}: {row}");
                table[label] = Math.Max(number, 0) - 1;
            }
            var l = Set.Loop[t.Loop];
            int[] res = new int[l.Num];
            for (int il = 0; il < l.Num; il++)
                if (!table.TryGetValue(l.Val(il), out res[il])) throw new InvalidDataException($"Trim {iT + 1}: {l.Val(il)} is missing in {path}");
            return res;
        }

        private int RoiAt(int il) => rois[rois.Length == 1 ? 0 : il];
        public bool Works(int il) => RoiAt(il) >= 0;   // il = step of its loop

        // ===== OPERATION =====
        public void Auto() {
            Init();
            First();
            if (!success)
                if (set.Type == "CONT") ScanCont(); else ScanLight();
            if (!success) step.Move(posBest);   // after a success it stays where it is
            Display.Trim(iT, trialBest);
            if (set.Loop >= 0) found[Set.Loop[set.Loop].Val(Set.Loop[set.Loop].Actual)] = step.User(step.Pos);
        }

        // After the measurement: write a .pos file equal to the one of the stepper, with the positions found by the Trim (C: SaveTrim).
        // The name suggested is the one of the data file. If the file chosen exists, its old version is kept with an x before the name
        public void Save() {
            if (!set.Prompt || found.Count == 0) return;
            bool more = Set.Trim.Count(t => t.Step >= 0 && t.Prompt) > 1;
            string name = Path.GetFileNameWithoutExtension(Store.DataPath) + (more ? $"_TRIM{iT + 1}" : "");
            string? path = Display.AskPos($"Trim {iT + 1}: save the positions found for STEP{set.Step + 1}", Step.PosPath(name));
            if (path == null) { Display.Text($"Trim {iT + 1}: positions NOT saved"); return; }
            string old = Step.PosPath(Set.Step[set.Step].FileName);
            List<double[]> rows = File.Exists(old) ? Table.ReadPos(old) : [];
            foreach (var (label, pos) in found) {
                double[]? row = rows.Find(r => r[0] == label);
                if (row == null) { rows.Add([label, pos]); continue; }
                if (row.Length > 2) row[2] += pos - row[1];   // the end of the interval moves with its beginning
                row[1] = pos;
            }
            rows = rows.OrderBy(r => r[0]).ToList();
            double zero = rows.Find(r => r[0] == Set.Loop[set.Loop].Home)?[1] ?? 0;
            if (zero != 0 && Display.AskYes($"Trim {iT + 1}: do you want to set the HOME position to ZERO?\nAll the positions of the file are shifted by {-zero:G6}"))
                foreach (double[] r in rows) for (int i = 1; i < r.Length; i++) r[i] -= zero;
            if (File.Exists(path)) File.Copy(path, Path.Combine(Path.GetDirectoryName(path)!, "x" + Path.GetFileName(path)), true);
            Table.WritePos(path, rows);
            Display.Text($"Trim {iT + 1}: positions saved in {path}");
        }

        // Choose the ROI and go to the first point: where the stepper is, or half a scan before (MIDDLE)
        private void Init() {
            roi = Run.roi[RoiAt(set.Loop < 0 ? 0 : Set.Loop[set.Loop].Actual)];
            delta = Steps(set);
            dir = set.Scan == "DOWN" ? -1 : 1;
            higher = set.Sign == "HIGHER";
            trial = trialBest = 0;
            if (set.Scan == "MIDDLE") step.Move(step.Pos - set.Num * delta / 2);
            origin = posBest = step.Pos;
        }

        // Without moving: perhaps the goal is already reached. RANGE also chooses the direction here: the signal must grow if it is below Goal.
        // Sign of the stepper: POS = the signal grows with the position, NEG = it falls (attenuator in dB)
        private void First() {
            Acquire();
            if (set.Scan == "RANGE") {
                double value = Value();
                higher = !(value > set.GoalCps);
                dir = higher == (Set.Step[set.Step].Sign != "NEG") ? 1 : -1;
                best = value;
                success = value > set.LowCps && value < set.HighCps;
            }
            else {
                best = higher ? double.MinValue : double.MaxValue;
                Check(origin);
            }
            Show();
            num = (int)Math.Min(set.Num, Math.Ceiling(Math.Abs(step.Clamp(Goal(set.Num)) - origin) / Math.Abs((double)delta)));
        }

        // LIGHT: move, acquire, check
        private void ScanLight() {
            while (!success && trial < num) {
                trial++;
                step.Move(Goal(trial));
                Acquire();
                Check(step.Pos);
                Show();
            }
        }

        // CONT: one movement, at a speed of Delta / Time, and one histogram after the other without gaps, as a loop with RANGE
        private void ScanCont() {
            if (num == 0) return;
            spc.Start(set.Time, set.Wait);
            double click = Clock.Now;
            step.GoCont(Goal(set.Num), set.Num * set.Time);
            while (!success && trial < num) {
                trial++;
                if (set.Wait == "TIME") Clock.WaitUntil(click += set.Time, () => { Run.CheckAbort(); return true; });
                if (set.Wait == "POS") step.WaitFast(step.Clamp(Goal(trial)));
                if (set.Wait is "TIME" or "POS") spc.Next();
                Run.data!.CopyTemp();
                Acq acq = Run.data.Acq;
                Check((long)Math.Round(step.PosMean(acq.Start, acq.Start + acq.TimeEff)));
                if (success) step.Stop();   // before the display, which is slow
                Show();
            }
            spc.Stop();
            if (!success) step.Wait();
            step.SetVel(Set.Step[set.Step].Freq);
        }

        // ===== TOOLS =====
        // Delta in steps of the motor, always as a size: the direction comes from Scan (and from Factor, if it is negative)
        public static long Steps(SetData.TrimData t) => (long)Math.Round(Math.Abs(t.Delta) * Set.Step[t.Step].Factor);

        private long Goal(int i) => origin + dir * i * delta;

        // One histogram with the stepper at rest
        private void Acquire() {
            spc.Start(set.Time, set.Wait == "SPC" ? "SPC" : "DELAY");
            Run.data!.CopyTemp();
            spc.Stop();
        }

        // NaN = not enough counts to calculate the width
        private double Value() {
            roi.Calc(Run.data!.Slice.Span);
            if (set.Target == "WIDTH") return roi.Area < MIN_AREA ? double.NaN : roi.Width;
            return roi.Area / Run.data.Acq.TimeEff;
        }

        // C: CheckTrimGoal
        private void Check(long pos) {
            double value = Value();
            if (double.IsNaN(value)) return;
            success = higher ? value > set.GoalCps : value < set.GoalCps;
            bool improved = double.IsNaN(best) || (set.Scan == "RANGE" ? Math.Abs(value - set.GoalCps) < Math.Abs(best - set.GoalCps) : higher ? value > best : value < best);
            if (success || improved) { best = value; posBest = pos; trialBest = trial; }
        }

        private void Show() {
            if (set.Status) {
                Run.CalcRoi();
                Display.Roi();
                Display.Step(set.Step, step.User(step.FastPos(Clock.Now)));
                Display.Trim(iT, trial);
            }
            if (set.Display && Run.data!.Consumed == Run.data.Produced) Display.LogPlot();   // not if another histogram is already waiting: the plot takes time
        }
    }
}
