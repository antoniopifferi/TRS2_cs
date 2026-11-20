using ScottPlot.AxisLimitManagers;
using System;
using System.Threading;
using System.Windows;
using TRS2;

namespace TRS2 {
    public abstract class Step {
        protected readonly int iS;
        private readonly object io = new();
        private Task? movement;
        private CancellationTokenSource? cancellation;

        protected int[] _start;
        protected int[] _stop;
        protected int _home;

        public bool Moving => movement is { IsCompleted: false };
        public long Goal { get; private set; }
        public double FreqActual { get; private set; }
        public long Actual { get { lock (io) return TellPosDev(); } }

        // Constants
        const string POS_DIR = "POS";
        const string POS_EXT = ".pos";

        protected Step(int index) { iS = index; }

        public void Init() {
            // initialise the start and stop positions
            this.InitPos();

            // initialise the device
            Display.Text($"initialising STEP {iS + 1} ({Set.Step[iS].Type})...", false);
            int loop = Set.Step[iS].Loop;
            int delta = _stop[Set.Loop[loop].Num - 1] - _start[0];

            lock (io) InitDev();
            if (Set.Step[iS].Mode == "CONT" && Set.Spc.TimeMeas > 0)
                SetVel((double) delta / (Set.Spc.TimeMeas * Set.Loop[loop].Num));
            else
                SetVel(Set.Step[iS].Freq);
            Display.Text("SUCCESS");
        }

        public void Move(long goal, bool wait = false) {
            if (Moving) throw new InvalidOperationException("Step is already moving");
            goal = Math.Clamp(goal, Set.Step[iS].MinHw, Set.Step[iS].MaxHw);
            if (Actual == goal) return;
            Goal = goal;
            var cts = new CancellationTokenSource();
            cancellation = cts;
            movement = Task.Run(() => {
                try {
                    lock (io) MoveDev(goal);
                    while (!cts.IsCancellationRequested && Actual != goal)
                        Thread.Sleep(20);
                }
                finally {
                    cts.Dispose();
                }
            });
            if (wait) Wait();
        }

        public void Wait() {
            movement?.GetAwaiter().GetResult();
        }

        public void Stop() {
            if (!Moving) return;
            cancellation!.Cancel();
            lock (io) StopDev();
            Wait();
        }

        public void Close() {
            Stop();
            lock (io) CloseDev();
        }

        public void SetVel(double freq) {
            FreqActual = Math.Abs(freq);
            lock (io) SetVelDev(FreqActual);
        }

        public int CalcGoal() {
            return _stop[Set.Loop[Set.Step[iS].Loop].Actual];
        }

        private void InitPos()
        {
            var s = Set.Step[iS];
            int loop = s.Loop;
            var l = Set.Loop[loop];
            string pathPos = POS_DIR + "\\" + s.FileName + POS_EXT;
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
                // Load positions from file
                // Implementation omitted for brevity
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
//    if ((P.Step[Step].Type == NEWP) && (P.Step[Step].Axis == AXIS1))
//    {
//        for (il = 0; il < num; il++)
//            P.Step[Step].Start[il] -= P.Step[Step].Home;
//        P.Step[Step].Home = 0;
//    }
//    P.Step[Step].Delta = P.Step[Step].Stop[num - 1] - P.Step[Step].Start[0];
//    P.Step[Step].Actual = P.Step[Step].Home;
//    sprintf(message, "Home=%ld  ", P.Step[Step].Home);
//    SetCtrlVal(hDisplay, DISPLAY_MESSAGE, message);
//    Passed();
//}



