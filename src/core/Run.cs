using System;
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
        private static double click;           // s (Clock), end of the present pass with Wait = TIME

        private static class Action {
            public static bool Oscill;
            public static bool MoveStep;                               // at least one stepper moves
            public static bool[] Step = new bool[Konst.MAX_STEP];      // which stepper moves
            public static bool StopSpc;                                // something in this pass disturbs the acquisition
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
            if (err != null) Err.Show(err); else Thread.Sleep(1000);
        }

        public static void Oscilloscope() {
            Exception? err = null;
            try { Abort = false; InitData(); InitRoi(); InitSpc(); Display.Init(); Oscill(); }
            catch (AbortError) { Display.Text("ABORTED by user"); }
            catch (Exception ex) { err = ex; Display.Text("ERROR: " + ex.Message); }
            finally { Close(); }
            if (err != null) Err.Show(err);
        }

        // ===== CORE =====
        private static void Init() {
            Abort = false;
            Store.Init();   // first: SpcSwab needs the file name for SaveTags
            InitData();     // before InitSpc: Spc takes Run.data when it is created
            InitRoi();
            CheckTrim();
            InitSpc();
            Display.Init();
            InitStep();
        }

        private static void Loop() {
            Oscill();
            Display.Text("Measurement started");
            for (int loop = 0; loop < NumLoops(); loop++) {
                CheckAbort();
                Display.Text("Loop " + loop + " started");
                LoopGet(loop);
                DecideAction();
                if (Action.StopSpc) spc?.Stop();
                if (Action.MoveStep) MoveStep();
                if (Action.Oscill) Oscill();
                if (spc?.Running == false) StartSpc();   // after a stop: only clean data from here
                if (Action.WaitEnd) WaitEnd();
                if (Action.CopyArchive) data!.CopyArchive(0);
                if (Action.CalcRoi) CalcRoi();
                if (Action.DisplayRoi) Display.Roi();
                if (Action.DisplayPlot) Display.LogPlot();
                // Future:
                // Analysis.Process(data.Slice);
                // Feedback.Process(data.Slice);
                if (Action.Save) Store.Save();
            }
            spc?.Stop();
            Display.Text("Measurement finished");
        }

        // Put the system at rest: mirror of Init in reverse order, each action independent so a failure does not stop the others
        private static void Close() {
            CloseStep();
            Safe(CloseSpc);
            Safe(Store.Close);
        }

        // ===== SPECIFIC FUNCTIONS =====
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

        // A Trim in use must have a ROI that can be computed, otherwise it would drive the stepper blindly
        private static void CheckTrim() {
            for (int i = 0; i < Konst.MAX_TRIM; i++) {
                var t = Set.Trim[i];
                if (t.Step < 0) continue;
                if (t.Roi < 0 || t.Roi >= Konst.MAX_ROI || !roi[t.Roi].Valid)
                    throw new InvalidOperationException($"Trim {i + 1}: ROI {t.Roi + 1} cannot be computed (check its Page and range, {data!.NumPages} pages available)");
            }
        }

        private static void CalcRoi() {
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

        private static void StartSpc() {
            spc!.Start(Set.Spc.TimeMeas, Set.Spc.Wait);
            click = Clock.Now;
        }

        // Wait = TIME: one click every TimeMeas, display and save included. The clicks are not moved by a late pass: the next passes catch up
        private static void WaitEnd() {
            click += Set.Spc.TimeMeas;
            double late = Clock.Now - click;
            if (late > 0) Display.Text($"TIME: loop late by {late * 1000:F0} ms");
            Clock.WaitUntil(click, () => { CheckAbort(); return true; });
            spc?.Next();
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

        private static void DecideAction() {
            bool[] firstloop = new bool[Konst.MAX_LOOP];
            bool[] newloop = new bool[Konst.MAX_LOOP];
            for (int iL = 0; iL < Konst.MAX_LOOP; iL++)
                firstloop[iL] = (Set.Loop[iL].Actual == 0);
            // a loop advances when every faster (inner) loop restarts: LOOP5 always, LOOP4 when LOOP5 is at 0, ...
            newloop[Konst.MAX_LOOP - 1] = true;
            for (int iL = Konst.MAX_LOOP - 2; iL >= 0; iL--)
                newloop[iL] = newloop[iL + 1] && firstloop[iL + 1];
            Action.Oscill = false;
            Action.Save = Set.Store.Save;
            Action.WaitEnd = Set.Spc.Wait == "TIME";
            Action.CopyArchive = true;
            //Action.CopyTemp = true;
            Action.CalcRoi = true;
            Action.DisplayRoi = true;
            Action.DisplayPlot = true;
            Action.MoveStep = false;
            for(int iS = 0; iS < Konst.MAX_STEP; iS++)
            {
                int loop = Set.Step[iS].Loop;
                Action.Step[iS] = step[iS] != null && loop >= 0 && loop < Konst.MAX_LOOP && newloop[loop];
                Action.MoveStep |= Action.Step[iS];
            }
            Action.StopSpc = Action.MoveStep || Action.Oscill; // add here whatever else makes trash (Trim)
        }

        // Start the moving steppers; each is waited at once, except MULTI steppers that are waited together at the end
        private static void MoveStep() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                if (Action.Step[iS]) {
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
        // Called in every wait loop: leave on user Abort or on an error of the SPC acquisition task
        public static void CheckAbort() {
            if (Abort) throw new AbortError();
            spc?.CheckError();
        }

        // Run one close action; its error is logged and shown in the display, without stopping the others
        private static void Safe(System.Action action) {
            try { action(); }
            catch (Exception ex) { Err.Log(ex); Display.Text("Error in Close: " + ex.Message); }
        }
    }
}
