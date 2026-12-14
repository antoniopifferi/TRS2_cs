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
        protected int[] _start;
        protected int[] _stop;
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
            this.InitPos();

            // initialise the device
            Display.Text($"initialising STEP {iS + 1} ({Set.Step[iS].Type})...", false);
            int loop = Set.Step[iS].Loop;
            int delta = _stop[Set.Loop[loop].Num - 1] - _start[0];
            InitDev();
            if (Set.Step[iS].Mode == "CONT" && Set.Spc.TimeMeas > 0)
                SetVel((double) delta / (Set.Spc.TimeMeas * Set.Loop[loop].Num));
            else
                SetVel(Set.Step[iS].Freq);
            ShowPos(Tell());
            Display.Text("SUCCESS");

            // go to Home (Loop.Home * Factor, or the Home label of the pos file) before the measurement starts
            Display.Text($"moving STEP {iS + 1} to home {_home}...", false);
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
                Run.Check(); // leave on Abort or SPC error (Run.Rest stops the motor)
                Thread.Sleep(POLL_MS);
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

        // Goal of the actual loop step: the point itself (SINGLE/MULTI), or the end of its interval in a continuous scan (CONT)
        public int CalcGoal() {
            int a = Set.Loop[Set.Step[iS].Loop].Actual;
            return Set.Step[iS].Mode == "CONT" ? _stop[a] : _start[a];
        }

        private void InitPos()
        {
            var s = Set.Step[iS];
            int loop = s.Loop;
            var l = Set.Loop[loop];
            string pathPos = Path.Combine(POS_DIR, s.FileName + POS_EXT);
            _start = new int[l.Num];
            _stop = new int[l.Num];

            Display.Text($"initialising POS FILE FOR STEP {iS + 1} ({Set.Step[iS].Type})...", false);
            if (string.IsNullOrEmpty(s.FileName))
            {
                _home = (int)(l.Home * s.Factor);
                for (int il = 0; il < l.Num; il++)
                {
                    _start[il] = (int)(s.Factor * (l.First + il * l.Delta));
                    _stop[il] = (int)(s.Factor * (l.First + (il + 1) * l.Delta));
                }
            }
            else
            {
                if (!File.Exists(pathPos)) throw new FileNotFoundException("Error Loading File Position", pathPos);
                bool setHome = false;
                int numRead = 0;
                int? pendingStop = null;

                foreach (string row in File.ReadLines(pathPos))
                {
                    string[] fields = row.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
                    if (fields.Length < 2) continue;
                    if (!int.TryParse(fields[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int label))
                        throw new InvalidDataException($"Invalid position label in {pathPos}: {fields[0]}");
                    if (!double.TryParse(fields[1], NumberStyles.Float, CultureInfo.InvariantCulture, out double firstPos))
                        throw new InvalidDataException($"Invalid position in {pathPos}: {fields[1]}");

                    if (label == l.Home && !setHome)
                    {
                        _home = (int)(firstPos * s.Factor + 0.5);
                        setHome = true;
                    }

                    for (int il = 0; il < l.Num; il++)
                    {
                        if (label != l.First + il * l.Delta) continue;
                        _start[il] = (int)(firstPos * s.Factor + 0.5);
                        numRead++;
                        if (pendingStop is int stop && il > 0) _stop[il - 1] = stop;
                        pendingStop = null;

                        if (fields.Length > 2)
                        {
                            if (!double.TryParse(fields[2], NumberStyles.Float, CultureInfo.InvariantCulture, out double secondPos))
                                throw new InvalidDataException($"Invalid position in {pathPos}: {fields[2]}");
                            _stop[il] = (int)(secondPos * s.Factor + 0.5);
                        }
                        else
                            pendingStop = _start[il];
                    }
                }

                // SINGLE/MULTI go to _start, so every point is needed; CONT goes to _stop and can miss the last start (as in C)
                if (numRead < (s.Mode == "CONT" ? l.Num - 1 : l.Num)) throw new InvalidDataException("Error: Not Enough Points on File Pos");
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

///* INIT INCREMENT POS/NEG VERSION*/
//void InitPos(char Step)
//{
//    int il,is,ns;
//    int sethome = FALSE;
//    int numread = 0;
//    char set_stop = TRUE;
//    long label;
//    int loop = P.Step[Step].Loop;
//    long num = P.Loop[loop].Num;
//    double dpos[2];
//    char message[STRLEN];
//    char row0[STRLEN],string[3][STRLEN];
//    char* row;
//    FILE* fpos;

//    P.Step[Step].DiffHome = FALSE;
//    //**if(P.Loop[P.Step[Step].Loop].Cont != CONT_NONE) num+=1; 
//    sprintf(message, "Initializing Array Position for Stepper # %d ... ", Step + 1);
//    SetCtrlVal(hDisplay, DISPLAY_MESSAGE, message);
//    if (strlen(P.Step[Step].FName) == 0)
//    {
//        P.Step[Step].Home = (long)(P.Loop[loop].Home * P.Step[Step].Factor);
//        for (il = 0; il < num; il++)
//        {
//            P.Step[Step].Start[il] = (long)(P.Step[Step].Factor * (P.Loop[loop].First + il * P.Loop[loop].Delta));
//            P.Step[Step].Stop[il] = (long)(P.Step[Step].Factor * (P.Loop[loop].First + (il + 1) * P.Loop[loop].Delta));
//        }
//    }
//    else
//    {
//        fpos = fopen(P.Step[Step].FPath, "r");
//        if (fpos == NULL)
//        {
//            Failure("Error Loading File Position");
//            return;
//        }
//        while (fgets(row0, STRLEN, fpos) != NULL)
//        {
//            row = row0;
//            ns = 0;
//            while (sscanf(row, "%s", string[ns]) != EOF) row += strlen(string[ns++]) + 1;
//            sscanf(string[0], "%d", &label);
//            for (is= 1;is < ns;is ++) sscanf(string[is], "%lf", &dpos[is -1]);

//            if (label == P.Loop[loop].Home)
//                if (!sethome)
//                {
//                    P.Step[Step].Home = (long)(dpos[0] * P.Step[Step].Factor + 0.5);
//                    sethome = TRUE;
//                }
//                else
//                    P.Step[Step].DiffHome = TRUE;

//            set_stop = TRUE;
//            for (il = 0; il < num; il++)
//            {
//                if (label == (P.Loop[loop].First + il * P.Loop[loop].Delta))
//                {
//                    P.Step[Step].Start[il] = (long)(dpos[0] * P.Step[Step].Factor + 0.5);
//                    numread++;
//                    if (!set_stop) P.Step[Step].Stop[il - 1] = P.Step[Step].Start[il]; // for il=0,set_stop=TRUE;
//                    if ((ns - 1) > 1) set_stop = TRUE; else set_stop = FALSE;
//                    if (set_stop) P.Step[Step].Stop[il] = (long)(dpos[1] * P.Step[Step].Factor + 0.5);
//                }
//            }
//        }
//        fclose(fpos);
//        if (numread < (num - 1)) { Failure("Error: Not Enough Points on File Pos"); return; }
//    }
//    P.Step[Step].Actual = P.Step[Step].Home;
//    sprintf(message, "Home=%ld  ", P.Step[Step].Home);
//    SetCtrlVal(hDisplay, DISPLAY_MESSAGE, message);
//    Passed();
//}





