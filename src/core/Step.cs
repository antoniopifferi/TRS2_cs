using System;
using System.Diagnostics;
using System.Threading;
using System.IO;
using System.Globalization;

namespace TRS2 {
    // Stepper base class. No threads inside: the controller moves by itself, so Go() just sends the command.
    // All calls come from the measurement (worker) thread, see doc/architecture.md.
    public abstract class Step {
        protected readonly int iS;
        protected int[] _start = [];   // one position for each pass of the loop
        protected int[] _stop = [];    // end of the interval that starts there (continuous movement)
        protected int _home;

        public long Pos;            // last position read from the device (hardware steps)
        public long Goal;           // goal of the last Go()
        public int Dir;             // direction of the last Go(): +1, -1, 0 = not moving
        public double FreqActual;   // actual speed (steps/s)

        // Constants
        static readonly string POS_DIR = Path.Combine(Konst.ROOT, "pos");
        const string POS_EXT = ".pos";
        const int POLL_MS = 20;         // polling interval in WaitPos
        const double STALL_MIN = 0.5;   // s, minimum time without movement before WaitPos gives up

        protected Step(int index) { iS = index; }

        public void Init() {
            // initialise the start and stop positions
            int loop = Set.Step[iS].Loop;
            if (loop >= 0) InitPos();

            // initialise the device
            Display.Text($"initialising STEP {iS + 1} ({Set.Step[iS].Type})...", false);
            InitDev();
            SetVel(Set.Step[iS].Freq);
            ShowPos(Tell());
            Display.Text("SUCCESS");
            Home();
        }

        // Go to Home (Loop.Home * Factor, or the Home label of the pos file). A stepper without loop stays where it is
        public void Home() {
            if (Set.Step[iS].Loop < 0) return;
            Display.Text($"moving STEP {iS + 1} to home {_home}...", false);
            SetVel(Set.Step[iS].Freq);
            Move(_home);
            Display.Text("DONE");
        }

        // Start the movement and return immediately (C: MoveStep with Wait=FALSE)
        public void Go(long goal) {
            Goal = Math.Clamp(goal, Set.Step[iS].MinHw, Set.Step[iS].MaxHw);
            Dir = Math.Sign(Goal - Pos);
            if (Dir != 0) MoveDev(Goal);
        }

        // Wait until the position has passed pos in the direction of movement, or the motor stalls (C: WaitPos)
        public void WaitPos(long pos) {
            if (Dir == 0) return;
            double stall = Math.Max(2 / Math.Max(FreqActual, 1), STALL_MIN);
            long last = Tell();
            long t0 = Stopwatch.GetTimestamp();
            while (Dir > 0 ? Pos < pos : Pos > pos) {
                Run.CheckAbort(); // leave on Abort or SPC error (Run.Rest stops the motor)
                Thread.Sleep((int)Math.Clamp(1000 * Math.Abs(pos - Pos) / Math.Max(FreqActual, 1), 1, POLL_MS));   // not much longer than needed
                if (Tell() != last) { last = Pos; t0 = Stopwatch.GetTimestamp(); }
                else if (Stopwatch.GetElapsedTime(t0).TotalSeconds > stall) { Display.Text($"STEP {iS + 1} stopped at {Pos}, waiting for {pos}"); break; }
            }
            ShowPos(Pos);
        }

        public void Wait() { WaitPos(Goal); }

        // Move and wait (C: MoveStep with Wait=TRUE)
        public void Move(long goal) { Go(goal); Wait(); }

        public void Stop() {
            StopDev();
            Dir = 0;
            ShowPos(Tell());
        }

        public void Close() {
            try { StopDev(); }
            finally { CloseDev(); }
        }

        // Read the position from the device and keep it in Pos
        public long Tell() { Pos = TellPosDev(); return Pos; }

        public void SetVel(double freq) {
            FreqActual = Math.Abs(freq);
            SetVelDev(FreqActual);
        }

        // Show the position in user units (hardware steps / Factor) in the Display page
        private void ShowPos(long pos) {
            double factor = Set.Step[iS].Factor;
            Display.Step(iS, factor != 0 ? pos / factor : pos);
        }

        // Position of the actual pass, i.e. the beginning of the interval for a continuous movement
        public int CalcGoal() => _start[Set.Loop[Set.Step[iS].Loop].Actual];

        // Start a continuous movement that lasts time (s), and return immediately: to the end of the interval (CONT) or of the range (RANGE)
        public void GoCont(double time) {
            var l = Set.Loop[Set.Step[iS].Loop];
            long goal = l.Cont == "RANGE" ? _stop[^1] : _stop[l.Actual];
            if (goal != Pos) SetVel((goal - Pos) / time);
            Go(goal);
        }

        // Time (s) to go back from the end to the beginning of the range at normal speed
        public double TimeReturn() => (double)Math.Abs(_stop[^1] - _start[0]) / Math.Max(Set.Step[iS].Freq, 1);

        // Positions of the loop points. File: label (loop value), position, and optionally the end of the interval.
        // A continuous movement needs also the point after the last pass
        private void InitPos()
        {
            var s = Set.Step[iS];
            var l = Set.Loop[s.Loop];
            _start = new int[l.Num];
            _stop = new int[l.Num];
            Display.Text($"initialising POS FILE FOR STEP {iS + 1} ({s.Type})...", false);
            if (string.IsNullOrEmpty(s.FileName))
            {
                _home = (int)(l.Home * s.Factor);
                for (int il = 0; il < l.Num; il++)
                {
                    _start[il] = (int)(s.Factor * l.Val(il));
                    _stop[il] = (int)(s.Factor * l.Val(il + 1));
                }
            }
            else
            {
                string pathPos = Path.Combine(POS_DIR, s.FileName + POS_EXT);
                if (!File.Exists(pathPos)) throw new FileNotFoundException("Error Loading File Position", pathPos);
                bool setHome = false;
                int?[] start = new int?[l.Num + 1];   // null = not in the file
                int?[] stop = new int?[l.Num + 1];
                foreach (string row in File.ReadLines(pathPos))
                {
                    string[] fields = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 2) continue;
                    if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int label))
                        throw new InvalidDataException($"Invalid position label in {pathPos}: {fields[0]}");
                    int first = Read(fields[1]);
                    if (label == l.Home && !setHome) { _home = first; setHome = true; }
                    for (int il = 0; il <= l.Num; il++)
                    {
                        if (label != l.Val(il)) continue;
                        start[il] = first;
                        if (fields.Length > 2) stop[il] = Read(fields[2]);
                    }
                }
                for (int il = 0; il < l.Num; il++)
                {
                    _start[il] = start[il] ?? throw Missing(il);
                    _stop[il] = stop[il] ?? start[il + 1] ?? (l.Cont == "NONE" ? _start[il] : throw Missing(il + 1));
                }

                int Read(string field)
                {
                    if (!double.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
                        throw new InvalidDataException($"Invalid position in {pathPos}: {field}");
                    return (int)(value * s.Factor + 0.5);
                }
                InvalidDataException Missing(int il) => new($"Not enough points in {pathPos}: {l.Val(il)} is missing");
            }
            Display.Text($"Passed");
        }

        protected abstract void MoveDev(long goal);
        protected abstract long TellPosDev();
        protected virtual void InitDev() { }
        protected virtual void CloseDev() { }
        protected virtual void SetVelDev(double freq) { }
        protected virtual void StopDev() { }
    }
}