using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.IO;

namespace TRS2 {
    // Stepper base class. The controller moves by itself, so Go() just sends the command.
    // All calls come from the measurement (worker) thread, see doc/architecture.md. Only exception: during a continuous movement
    // the task Follow reads the position, and nobody else talks to the device. Devices have no threads.
    public abstract class Step {
        protected readonly int iS;
        protected int[] _start = [];   // one position for each pass of the loop
        protected int[] _stop = [];    // end of the interval that starts there (continuous movement)
        protected int _home;

        public long Pos;            // last position read from the device (hardware steps)
        public long Goal;           // goal of the last Go()
        public int Dir;             // direction of the last Go(): +1, -1, 0 = not moving
        public double FreqActual;   // actual speed (steps/s)
        private double timeTell;    // s, how long the device took to answer the last Tell()
        private long from;          // position at the last Go()

        // Estimated position (FastPos)
        private sealed record Fix(double Pos, double Time);   // steps, s (Clock)
        private volatile Fix fix = new(0, 0);                 // the estimate starts from here
        private Task? follow;                                 // corrects the estimate during a continuous movement
        private readonly ManualResetEventSlim end = new();    // tells Follow to end

        // Constants
        static readonly string POS_DIR = Path.Combine(Konst.ROOT, "pos");
        const string POS_EXT = ".pos";
        public static string PosPath(string name) => Path.Combine(POS_DIR, name + POS_EXT);
        const int POLL_MS = 20;         // polling interval in WaitPos
        const double STALL_MIN = 0.5;   // s, minimum time without movement before WaitPos gives up
        const double CORRECT = 0.3;     // part of the error corrected by each reading, so that the jitter of the readings is averaged
        protected virtual int TELL_POS_ms => 50;   // ms, pause between two readings during a continuous movement: each device has its own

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
            Goal = Clamp(goal);
            Dir = Math.Sign(Goal - Pos);
            from = Pos;
            if (Dir != 0) MoveDev(Goal);
            fix = new(Pos, Clock.Now);
        }

        public long Clamp(long goal) => Math.Clamp(goal, Set.Step[iS].MinHw, Set.Step[iS].MaxHw);

        // Wait until the position has passed pos in the direction of movement, or the motor stalls (C: WaitPos)
        public void WaitPos(long pos) {
            if (Dir == 0) return;
            EndFollow();
            double stall = TimeStall();
            long last = Dir * (Pos - pos) >= 0 ? Pos : Tell();   // already passed at the last reading: do not ask again
            long t0 = Stopwatch.GetTimestamp();
            while (Dir > 0 ? Pos < pos : Pos > pos) {
                Run.CheckAbort(); // leave on Abort or SPC error (Run.Rest stops the motor)
                Thread.Sleep((int)Math.Clamp(1000 * Math.Abs(pos - Pos) / Math.Max(FreqActual, 1), 1, POLL_MS));   // not much longer than needed
                if (Tell() != last) { last = Pos; t0 = Stopwatch.GetTimestamp(); }
                else if (Stopwatch.GetElapsedTime(t0).TotalSeconds > stall) { Display.Text($"STEP {iS + 1} stopped at {Pos}, waiting for {pos}"); break; }
            }
            ShowPos(Pos);
        }

        public void Wait() { WaitPos(Goal); Dir = 0; }

        // Move and wait (C: MoveStep with Wait=TRUE)
        public void Move(long goal) { Go(goal); Wait(); }

        // Time without movement (s) after which the motor is considered stalled
        private double TimeStall() => Math.Max(2 / Math.Max(FreqActual, 1), STALL_MIN);

        // Stop, and return when the motor is at rest: it can need some time to slow down
        public void Stop() {
            EndFollow();
            StopDev();
            Dir = 0;
            long last;
            do {
                last = Tell();
                Run.CheckAbort();
                Thread.Sleep(POLL_MS);
            } while (Tell() != last);
            ShowPos(Pos);
        }

        public void Close() {
            try { EndFollow(); } catch { }   // its error, if any, has already stopped the measurement
            try { StopDev(); }
            finally { CloseDev(); }
        }

        // Read the position from the device and keep it in Pos. It can take tens of ms: see FastPos
        public long Tell() {
            fix = new(Read(out double time), time);
            return Pos;
        }

        private long Read(out double time) {
            double start = Clock.Now;
            Pos = TellPosDev();
            timeTell = Clock.Now - start;
            time = start + timeTell / 2;   // the device reads its position somewhere in between
            return Pos;
        }

        // ===== ESTIMATED POSITION =====
        // Position at a given time (s, Clock), at once and without asking the device: last estimate + speed * time, inside the movement in progress
        public double FastPos(double time) {
            if (Dir == 0) return Pos;
            return Math.Clamp(Estimate(time), Math.Min(from, Goal), Math.Max(from, Goal));
        }

        private double Estimate(double time) { var f = fix; return f.Pos + Dir * FreqActual * (time - f.Time); }

        // Task: real readings during a continuous movement. A difference that cannot be jitter (e.g. acceleration) is corrected at once
        private void Follow() {
            long last = Pos;
            double moved = Clock.Now;
            do {
                long pos = Read(out double time);
                double fast = Estimate(time), error = pos - fast;
                if (Dir * (pos - Goal) >= 0) {   // arrived, some time ago: the estimate is changed only if it is still behind
                    if (Dir * error > 0) fix = new(pos, time);
                    return;
                }
                fix = new(Math.Abs(error) > FreqActual * timeTell + 1 ? pos : fast + CORRECT * error, time);
                if (pos != last) { last = pos; moved = Clock.Now; }
                else if (Clock.Now - moved > TimeStall()) throw new InvalidOperationException($"STEP {iS + 1} stalled at {User(pos)}, going to {User(Goal)}");
            } while (!end.Wait(TELL_POS_ms));
        }

        private void EndFollow() {
            Task? t = follow;
            follow = null;
            end.Set();
            t?.GetAwaiter().GetResult();   // rethrow its error, if any
        }

        // Rethrow (on the measurement thread) the error raised in the task Follow, if any
        public void CheckError() { if (follow?.IsFaulted == true) follow.GetAwaiter().GetResult(); }

        // Wait until the estimated position has passed pos: precise to about 1 ms, because the device is not asked. False = it was already passed
        public bool WaitFast(double pos) {
            if (Dir * (pos - Goal) > 0) throw new InvalidOperationException($"STEP {iS + 1}: {User(pos)} is beyond the limits MinHw, MaxHw");
            bool wait = false;
            double left;
            while ((left = Dir * (pos - FastPos(Clock.Now))) > 0) {
                wait = true;
                Run.CheckAbort();
                Clock.Pause(left / Math.Max(FreqActual, 1));
            }
            return wait;
        }

        // Mean position between two times: in a movement by intervals (CONT) the motor rests for a while, then moves
        public double PosMean(double start, double stop) {
            const int NUM = 20;
            double sum = 0;
            for (int i = 0; i < NUM; i++) sum += FastPos(start + (stop - start) * (i + 0.5) / NUM);
            return sum / NUM;
        }

        public void SetVel(double freq) {
            FreqActual = Math.Abs(freq);
            SetVelDev(FreqActual);
        }

        // Show the position in user units (hardware steps / Factor) in the Display page
        private void ShowPos(long pos) => Display.Step(iS, User(pos));

        // Hardware steps -> user units
        public double User(double pos) => Set.Step[iS].Factor != 0 ? pos / Set.Step[iS].Factor : pos;

        // Position of the actual pass, i.e. the beginning of the interval for a continuous movement
        public int CalcGoal() => _start[Set.Loop[Set.Step[iS].Loop].Actual];

        // Continuous movement on the loop of the stepper: to the end of the interval (CONT) or of the range (RANGE)
        public void GoCont(double time) {
            var l = Set.Loop[Set.Step[iS].Loop];
            GoCont(l.Cont == "RANGE" ? _stop[^1] : _stop[l.Actual], time);
        }

        // Start a continuous movement that lasts time (s), and return immediately
        public void GoCont(long goal, double time) {
            if (goal != Pos) SetVel((goal - Pos) / time);
            Go(goal);
            if (Dir == 0) return;
            end.Reset();
            follow = Task.Factory.StartNew(Follow, TaskCreationOptions.LongRunning);
        }

        // End of the histogram number i of the num acquired in the actual interval of the loop (Wait = POS)
        public double CalcWaitPos(int i, int num) {
            int a = Set.Loop[Set.Step[iS].Loop].Actual;
            return _start[a] + (double)(_stop[a] - _start[a]) * (i + 1) / num;
        }

        // Time (s) to go back from the end to the beginning of the range at normal speed
        public double TimeReturn() => (double)Math.Abs(_stop[^1] - _start[0]) / Math.Max(Set.Step[iS].Freq, 1);

        // Positions of the loop points. File: label (loop value), position, and optionally the end of the interval.
        // A loop value missing in the file is interpolated between the adjacent labels. An interval ends at the next point.
        // In RANGE this includes the end of the range; otherwise the last pass has no next point, so the stepper stays there
        private void InitPos()
        {
            var s = Set.Step[iS];
            var l = Set.Loop[s.Loop];
            int Next(int il) => l.Cont == "RANGE" ? il + 1 : Math.Min(il + 1, l.Num - 1);
            _start = new int[l.Num];
            _stop = new int[l.Num];
            Display.Text($"initialising POS FILE FOR STEP {iS + 1} ({s.Type})...", false);
            if (string.IsNullOrEmpty(s.FileName))
            {
                _home = (int)(l.Home * s.Factor);
                for (int il = 0; il < l.Num; il++)
                {
                    _start[il] = (int)(s.Factor * l.Val(il));
                    _stop[il] = (int)(s.Factor * l.Val(Next(il)));
                }
            }
            else
            {
                string pathPos = PosPath(s.FileName);
                if (!File.Exists(pathPos)) throw new FileNotFoundException("Error Loading File Position", pathPos);
                List<(double x, double y)> start = [], stop = [];
                double? home = null;
                int end = l.Val(Next(l.Num - 1));
                double min = Math.Min(l.First, end), max = Math.Max(l.First, end);
                foreach (double[] row in Table.ReadPos(pathPos))
                {
                    double label = row[0], pos = row[1] * s.Factor;
                    if (row.Length > 2) stop.Add((label, row[2] * s.Factor));
                    if (label == l.Home) home ??= pos;
                    if (label == 0 && (min > 0 || max < 0)) continue;   // 0 in a list of e.g. wavelengths is only the Home position: not a point to interpolate
                    start.Add((label, pos));
                }
                home ??= Table.Interp(start, l.Home);
                if (home == null) Display.Text($"Home {l.Home} is not in the file: 0 is used... ", false);
                _home = Round(home ?? 0);
                for (int il = 0; il < l.Num; il++)
                {
                    _start[il] = Round(Table.Interp(start, l.Val(il)) ?? throw Outside(il));
                    _stop[il] = Round(Table.Interp(stop, l.Val(il)) ?? Table.Interp(start, l.Val(Next(il))) ?? throw Outside(Next(il)));
                }

                int Round(double pos) => (int)Math.Round(pos, MidpointRounding.AwayFromZero);
                InvalidDataException Outside(int il) => new($"{l.Val(il)} is outside the points of {pathPos} (label 0 is only for Home, if 0 is not in the loop)");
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