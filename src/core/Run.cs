using System;
using System.Linq;
using System.Threading;

namespace TRS2
{
	public static class Run
	{
        public static Data? data;
        public static Roi[] roi = [];
        public static volatile bool Abort;     // set by the GUI, checked by the worker
        private static Spc? spc;
        private static Step?[] step = new Step?[Konst.MAX_STEP];
        private static Trim?[] trim = new Trim?[Konst.MAX_TRIM];
        private static int stepPos;            // stepper that ends the histograms with Wait = POS
        private static double click;           // s (Clock), end of the present pass with Wait = TIME
        private static double begin;           // s (Clock), start of the histogram of the present pass

        private static class Action {
            public static bool Oscill;
            public static bool MoveStep;                               // at least one stepper moves before the acquisition
            public static bool[] Step = new bool[Konst.MAX_STEP];      // which stepper moves
            public static bool[] StartCont = new bool[Konst.MAX_STEP]; // a continuous movement starts, just after Spc
            public static bool[] WaitCont = new bool[Konst.MAX_STEP];  // a continuous movement must be finished at the end of this pass
            public static bool[] Trim = new bool[Konst.MAX_TRIM];      // which Trim works, before or after the Break
            public static bool StartSpc;
            public static bool StopSpc;
            public static bool WaitEnd;                                // Run decides the end of the histogram
            public static bool CopyArchive;
            public static bool CopyTemp;
            public static bool CalcRoi;
            public static bool DisplayRoi;
            public static bool DisplayPlot;
            public static bool Save;
        }

        // ===== OPERATION =====
        // Any error (or user Abort) jumps out of Init/Loop; Close always puts the system at rest, then the pop-up is shown
        public static void Measure() {
            Exception? err = null;
            try { Init(); Loop(); }
            catch (AbortError) { Display.Text("ABORTED by user"); }
            catch (Exception ex) { err = ex; Display.Text("ERROR: " + ex.Message); }
            finally { Close(); }
            SaveTrim();
            if (err != null) Err.Show(err); else Thread.Sleep(1000);
        }

        public static void Oscilloscope() {
            Exception? err = null;
            try { Abort = false; InitData(); InitRoi(); InitSpc(); Display.Init(); LoopGet(0); Oscill(); }
            catch (AbortError) { Display.Text("ABORTED by user"); }
            catch (Exception ex) { err = ex; Display.Text("ERROR: " + ex.Message); }
            finally { Close(); }
            if (err != null) Err.Show(err);
        }

        // ===== CORE =====
        private static void Init() {
            Abort = false;
            CheckLoop();
            InitData();     // before Store: the header needs the number of pages; before InitSpc: Spc takes Run.data when it is created
            Store.Init();   // before InitSpc: SpcSwab needs the file name for SaveTags
            InitRoi();
            CheckTrim();
            InitSpc();
            Display.Init();
            LoopGet(0);     // the Oscilloscope works on the first point, not on the Actual left by the last run
            InitStep();
            InitTrim();
        }

        private static void Loop() {
            Oscill();
            Display.Text("Measurement started");
            for (int loop = 0; loop < NumLoops(); loop++) {
                CheckAbort();
                Display.Text("Loop " + loop + " started");
                LoopGet(loop);
                DecideAction(loop);
                if (Action.MoveStep) MoveStep();         // Spc is always stopped here
                AutoTrim("BEFORE");
                if (Action.Oscill) Oscill();
                AutoTrim("AFTER");
                if (Action.StartSpc) StartSpc();
                StartCont();
                if (Action.WaitEnd) WaitEnd(loop);
                if (Action.CopyArchive) data!.CopyArchive(0);
                if (Action.StopSpc) spc?.Stop();
                SetAcq(loop);
                if (Action.CalcRoi) CalcRoi();
                if (Action.DisplayRoi) Display.Roi();
                if (Action.DisplayPlot) Display.LogPlot();
                // Future:
                // Analysis.Process(data.Slice);
                // Feedback.Process(data.Slice);
                if (Action.Save) Store.Save();
                WaitCont();
            }
            foreach (Step? s in step) s?.Home();
            Display.Text("Measurement finished");
        }

        // Put the system at rest: mirror of Init in reverse order, each action independent so a failure does not stop the others
        private static void Close() {
            CloseStep();
            Safe(CloseSpc);
            Safe(Store.Close);
        }

        // ===== SPECIFIC FUNCTIONS =====
        private static void CheckLoop() {
            foreach (var l in Set.Loop)
                if (l.Num == 0) throw new InvalidOperationException($"LOOP{l.Number}: RANGE needs Last different from First");
            // Wait = POS: stepper in RANGE on the fastest loop
            stepPos = -1;
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                var s = Set.Step[iS];
                if (s.Type != "NONE" && s.Loop >= 0 && Set.Loop[s.Loop].Cont == "RANGE" && (stepPos < 0 || s.Loop > Set.Step[stepPos].Loop)) stepPos = iS;
            }
            if (Set.Spc.Wait == "POS" && stepPos < 0) throw new InvalidOperationException("Wait = POS needs a stepper on a loop with Cont = RANGE");
        }

        private static void InitData() {
            data = new Data();
        }

        // Freeze the ROI table for the whole run (later GUI edits have no effect); range clipped to the histogram
        private static void InitRoi() {
            int nb = data!.NumBins;
            Roi.NumBins = nb;
            Roi.BinWidth = Set.Spc.BinWidth;
            Roi.Zoom = Set.Display.RoiZoom;
            roi = new Roi[Konst.MAX_ROI];
            for (int i = 0; i < Konst.MAX_ROI; i++) {
                var s = Set.Roi[i];
                var r = roi[i] = new Roi { Page = s.Page, First = Math.Clamp(s.First, 0, nb - 1), Last = Math.Clamp(s.Last, 0, nb - 1), Fract = s.Fract };
                r.Valid = r.Page >= 0 && r.Page < data.NumPages && r.First <= r.Last;
                r.Show = Set.Display.ShowRoi || i == Roi.Zoom;
            }
        }

        // A Trim in use must have a ROI that can be computed, otherwise it would drive the stepper blindly.
        // During a Trim nothing else can move, and its stepper cannot also be driven by a loop with Cont
        private static void CheckTrim() {
            for (int i = 0; i < Konst.MAX_TRIM; i++) {
                var t = Set.Trim[i];
                if (t.Step < 0) continue;
                if (Set.Step[t.Step].Type == "NONE") throw new InvalidOperationException($"Trim {i + 1}: STEP{t.Step + 1} is NONE");
                if (Trim.Steps(t) == 0) throw new InvalidOperationException($"Trim {i + 1}: Delta = {t.Delta} is less than one step of STEP{t.Step + 1}, whose Factor is {Set.Step[t.Step].Factor} (steps per unit)");
                if (IsCont(Set.Step[t.Step].Loop)) throw new InvalidOperationException($"Trim {i + 1}: STEP{t.Step + 1} is on a loop with Cont");
                foreach (var s in Set.Step)
                    if (s.Type != "NONE" && s.Loop >= 0 && Set.Loop[s.Loop].Cont == "RANGE" && t.Loop >= s.Loop)
                        throw new InvalidOperationException($"Trim {i + 1}: it would start while STEP{s.Number} is moving (RANGE). Use a slower loop");
                if (t.Prompt && t.Loop < 0) throw new InvalidOperationException($"Trim {i + 1}: Prompt needs a Loop, its values are the labels of the .pos file");
                foreach (int r in Trim.ReadRoi(i))
                    if (r >= Konst.MAX_ROI || (r >= 0 && !roi[r].Valid))
                        throw new InvalidOperationException($"Trim {i + 1}: ROI {r + 1} cannot be computed (check its Page and range, {data!.NumPages} pages available)");
            }
        }

        public static void CalcRoi() {
            var s = data!.Slice.Span;
            foreach (var r in roi) if (r.Show) r.Calc(s);
        }

        private static void InitSpc() {
            spc = Set.Spc.Type switch {
                "SIM_MULTI" => new SpcSimMulti(),
                "SWAB" => new SpcSwab(),
                "SIM_DOS" => new SpcSimDos(),
                "NONE" => null
            };
            spc?.Init();
        }

        private static void InitStep() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                step[iS] = Set.Step[iS].Type switch {
                    "SIM_ATT" => new StepSimAtt(iS),
                    "MICRO" => new StepMicro(iS),
                    "NONE" => null
                };
                step[iS]?.Init();
            }
        }

        private static void InitTrim() {
            for (int it = 0; it < Konst.MAX_TRIM; it++)
                trim[it] = Set.Trim[it].Step >= 0 && spc != null ? new Trim(it, step[Set.Trim[it].Step]!, spc) : null;
        }

        private static void AutoTrim(string onBreak) {
            for (int it = 0; it < Konst.MAX_TRIM; it++)
                if (Action.Trim[it] && Set.Trim[it].OnBreak == onBreak) trim[it]!.Auto();
        }

        // The positions found are saved also after an Abort or an error, if the user wants
        private static void SaveTrim() {
            for (int it = 0; it < Konst.MAX_TRIM; it++) {
                try { trim[it]?.Save(); }
                catch (Exception ex) { Err.Show(ex); }
                trim[it] = null;
            }
        }

        private static void StartSpc() {
            spc?.Start(Set.Spc.TimeMeas, Set.Spc.Wait);
            click = begin = Clock.Now;
        }

        private static void WaitEnd(int pass) {
            if (Set.Spc.Wait == "POS") WaitPos(pass); else WaitTime();
            spc?.Next();
        }

        // Wait = TIME: one click every TimeMeas, display and save included. The clicks are not moved by a late pass: the next passes catch up
        private static void WaitTime() {
            click += Set.Spc.TimeMeas;
            double late = Clock.Now - click;
            if (late > 0) Display.Text($"TIME: loop late by {late * 1000:F0} ms");
            Clock.WaitUntil(click, () => { CheckAbort(); return true; });
        }

        // Wait = POS: the stepper passes the end of the interval, divided among the passes of the faster loops
        private static void WaitPos(int pass) {
            int num = NumInner(Set.Step[stepPos].Loop);
            if (!step[stepPos]!.WaitFast(step[stepPos]!.CalcWaitPos(pass % num, num))) Display.Text("POS: loop late");
        }

        private static void Oscill() {
            Display.Text("Oscilloscope, press CONTINUE to go on");
            spc?.Start(Set.Spc.TimeOscill, Set.Spc.Wait == "SPC" ? "SPC" : "DELAY");   // no loop here: only the clock of the board or of the PC
            while (!Set.Display.Continue) {
                CheckAbort();
                data!.CopyTemp();
                CalcRoi();
                Display.Roi();
                Display.LogPlot();
            }
            spc?.Stop();
            Set.Display.Continue = false;
        }

        // Start the continuous movements. If the pass is late, the movement is faster (at most 2 times), so the delay does not grow
        private static void StartCont() {
            if (!Action.StartSpc) begin = data!.Acq.Start + data.Acq.TimeEff;   // Spc is running: end of the previous histogram
            for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                if (Action.StartCont[iS]) {
                    double time = TimeCont(Set.Step[iS].Loop);
                    step[iS]!.GoCont(Math.Max(time - (Clock.Now - begin), time / 2));
                }
        }

        // Time (s) of a continuous movement on a loop: one interval (CONT) or the whole range (RANGE), with all the passes of the faster loops.
        // A faster stepper that comes back to its start in the meantime (XY scan) stops Spc, and its time is added
        private static double TimeCont(int iL) {
            int num = NumInner(iL) * (Set.Loop[iL].Cont == "RANGE" ? Set.Loop[iL].Num : 1);
            double time = num * Set.Spc.TimeMeas;
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                int fast = Set.Step[iS].Loop;
                if (step[iS] != null && fast > iL && IsCont(fast)) time += (num / NumInner(fast) / Set.Loop[fast].Num - 1) * step[iS]!.TimeReturn();
            }
            return time;
        }

        private static void WaitCont() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) if (Action.WaitCont[iS]) step[iS]!.Wait();
        }

        // Complete the record of the histogram just taken. The position of a moving stepper is estimated (FastPos), without asking the device
        private static void SetAcq(int pass) {
            ref Acq acq = ref data!.Acq;
            acq.Pass = pass;
            acq.Loop = Set.Loop.Select(l => l.Actual).ToArray();
            acq.Pos = new double[Konst.MAX_STEP];
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                Step? s = step[iS];
                if (s == null) continue;
                acq.Pos[iS] = s.User(s.PosMean(acq.Start, acq.Start + acq.TimeEff));
                if (s.Dir != 0) Display.Step(iS, acq.Pos[iS]);
            }
        }

        private static int NumLoops() {
            return Set.Loop[0].Num * Set.Loop[1].Num * Set.Loop[2].Num * Set.Loop[3].Num * Set.Loop[4].Num;
        }

        // Split the loop counter into the Actual of each loop: LOOP5 is the fastest (inner), LOOP1 the slowest (outer)
        private static void LoopGet(int loop) {
            int l = loop;
            for (int iL = Konst.MAX_LOOP - 1; iL >= 0; iL--) {
                if (Set.Loop[iL].Num > 0) {
                    Set.Loop[iL].Actual = l % Set.Loop[iL].Num;
                    l /= Set.Loop[iL].Num;
                }
                else {
                    Set.Loop[iL].Actual = 0;
                }
                Display.Loop(iL, Set.Loop[iL].Actual);
            }
        }

        // Everything is decided from the pass number, so the end of a pass already knows what the next one does
        private static void DecideAction(int pass) {
            bool cont = Enumerable.Range(0, Konst.MAX_LOOP).Any(IsCont);
            Action.Oscill = false;
            Action.StartSpc = !cont || pass == 0 || Disturb(pass);
            Action.StopSpc = !cont || pass == NumLoops() - 1 || Disturb(pass + 1);
            Action.WaitEnd = Set.Spc.Wait is "TIME" or "POS";
            Action.CopyArchive = true;
            //Action.CopyTemp = true;
            Action.CalcRoi = true;
            Action.DisplayRoi = true;
            Action.DisplayPlot = true;
            Action.Save = Set.Store.Save;
            for (int it = 0; it < Konst.MAX_TRIM; it++) Action.Trim[it] = Trims(it, pass);
            Action.MoveStep = false;
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                Action.Step[iS] = Moves(iS, pass);
                Action.MoveStep |= Action.Step[iS];
                int iL = Set.Step[iS].Loop;
                bool move = step[iS] != null && IsCont(iL);
                bool range = move && Set.Loop[iL].Cont == "RANGE";
                Action.StartCont[iS] = move && (range ? FirstLoop(iL, pass) : NewLoop(iL, pass));
                Action.WaitCont[iS] = move && (range ? FirstLoop(iL, pass + 1) : NewLoop(iL, pass + 1));   // C: last, old
            }
        }

        // Passes of all the faster loops, i.e. for one step of loop iL
        private static int NumInner(int iL) {
            int num = 1;
            for (int i = iL + 1; i < Konst.MAX_LOOP; i++) num *= Set.Loop[i].Num;
            return num;
        }

        private static bool NewLoop(int iL, int pass) => pass % NumInner(iL) == 0;                           // loop iL advances
        private static bool FirstLoop(int iL, int pass) => pass % (NumInner(iL) * Set.Loop[iL].Num) == 0;    // loop iL restarts from First
        private static bool IsCont(int iL) => iL >= 0 && (Set.Loop[iL].Cont is "CONT" or "RANGE");

        // This stepper moves before the acquisition: at each step of its loop, or only to go back to First if the movement is continuous
        private static bool Moves(int iS, int pass) {
            int iL = Set.Step[iS].Loop;
            if (step[iS] == null || iL < 0) return false;
            if (IsCont(iL)) return FirstLoop(iL, pass);
            return NewLoop(iL, pass) && (pass == 0 || Set.Loop[iL].Num > 1);   // with only one point it does not move again
        }

        // This Trim works at each step of its loop, if its file does not exclude it. With Loop NONE all the loops are faster: only once, at the first pass
        private static bool Trims(int it, int pass) {
            int iL = Set.Trim[it].Loop;
            return trim[it] != null && NewLoop(iL, pass) && trim[it]!.Works(iL < 0 ? 0 : pass / NumInner(iL) % Set.Loop[iL].Num);
        }

        // Something in this pass disturbs the measurement: Spc must be stopped before. Add here whatever else makes trash (Break)
        private static bool Disturb(int pass) => Enumerable.Range(0, Konst.MAX_STEP).Any(iS => Moves(iS, pass)) || Enumerable.Range(0, Konst.MAX_TRIM).Any(it => Trims(it, pass));

        // Start the moving steppers; each is waited at once, except MULTI steppers that are waited together at the end
        private static void MoveStep() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                if (Action.Step[iS]) {
                    if (IsCont(Set.Step[iS].Loop)) step[iS]!.SetVel(Set.Step[iS].Freq);   // the speed of the last scan is still set
                    step[iS]!.Go(step[iS]!.CalcGoal());
                    if (Set.Step[iS].Mode != "MULTI") step[iS]!.Wait();
                }
            for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                if (Action.Step[iS] && Set.Step[iS].Mode == "MULTI") step[iS]!.Wait();
        }

        // Each stepper closed independently; the reference is cleared first, so a closed device is never used again
        private static void CloseStep() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                Step? s = step[iS];
                step[iS] = null;
                Safe(() => s?.Close());
            }
        }

        private static void CloseSpc() {
            Spc? s = spc;
            spc = null;
            s?.Close();
        }

        // ===== INFRASTRUCTURE =====
        // Called in every wait loop: leave on user Abort or on an error of a background task (Spc, stepper in a continuous movement)
        public static void CheckAbort() {
            if (Abort) throw new AbortError();
            spc?.CheckError();
            foreach (Step? s in step) s?.CheckError();
        }

        // Run one close action; its error is logged and shown in the display, without stopping the others
        private static void Safe(System.Action action) {
            try { action(); }
            catch (Exception ex) { Err.Log(ex); Display.Text("Error in Close: " + ex.Message); }
        }
    }
}
