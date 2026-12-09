using System;
using System.Threading;

namespace TRS2
{
	public static class Run
	{
        public static Data? data;
        public static volatile bool Abort;     // set by the GUI, checked by the worker
        private static Spc? spc;
        private static Step?[] step=new Step?[Konst.MAX_STEP];

        public static void MarkSpcTrash() { if (spc != null) spc.isTrash = true; }

        private static class Action {
            public static bool Oscill;
            public static bool[] moveStep = new bool[Konst.MAX_STEP];
            public static bool startSpc;
            public static bool stopSpc;
            public static bool copyArchive;
            public static bool copyTemp;
            public static bool displayPlot;
            public static bool Save;
        }

        private static void decideAction() {
            bool[] firstloop = new bool[Konst.MAX_LOOP];
            bool[] newloop = new bool[Konst.MAX_LOOP];
            bool[] lastloop = new bool[Konst.MAX_LOOP];
            for (int iL = 0; iL < Konst.MAX_LOOP; iL++)
            {
                firstloop[iL] = (Set.Loop[iL].Actual == 0);
                lastloop[iL] = (Set.Loop[iL].Actual == Set.Loop[iL].Num - 1);
            }
            for (int iL = 0; iL < Konst.MAX_LOOP; iL++)
            {
                newloop[iL] = iL == 0 ? true : firstloop[iL - 1];
            }
            Action.Oscill = false;
            Action.Save = Set.Store.Save;
            Action.startSpc = firstloop[0]&&firstloop[1]&&firstloop[2]&&firstloop[3]&&firstloop[4];
            Action.stopSpc = lastloop[0]&&lastloop[1]&&lastloop[2]&&lastloop[3]&&lastloop[4];
            Action.copyArchive = true;
            //Action.copyTemp = true;
            Action.displayPlot = true;
            for(int iS = 0; iS < Konst.MAX_STEP; iS++)
            {
                int loop = Set.Step[iS].Loop;
                Action.moveStep[iS] = step[iS] != null && loop >= 0 && loop < Konst.MAX_LOOP && newloop[loop];
            }
        }

        private static void loopGet(int loop) {
            int l = loop;
            for (int iL = 0; iL < Konst.MAX_LOOP; iL++) {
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

        // ===== OPERATION: Measure = Init -> Loop -> Close =====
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
            try { Abort = false; InitSpc(); Oscill(); }
            catch (AbortError) { Display.Text("ABORTED by user"); }
            catch (Exception ex) { err = ex; Display.Text("ERROR: " + ex.Message); }
            finally { Close(); }
            if (err != null) Err.Show(err);
        }

        private static void Init() {
            Abort = false;
            Store.Init();
            InitSpc();
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) {
                step[iS] = Set.Step[iS].Type switch {
                    "TEST" => new StepTest(iS),
                    "MICRO" => new StepMicro(iS),
                    "NONE" => null
                };
                step[iS]?.Init();
            }
            Oscill();
        }

        private static void Loop() {
            Display.Text("Measurement started");
            int loop = 0;
            while (loop < Set.Loop[0].Num * Set.Loop[1].Num * Set.Loop[2].Num * Set.Loop[3].Num * Set.Loop[4].Num) {
                Check();
                Display.Text("Loop " + loop + " started");
                loopGet(loop);
                decideAction();

                for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                    if (Action.moveStep[iS]) {
                        step[iS]!.Go(step[iS]!.CalcGoal());
                        if (Set.Step[iS].Mode != "MULTI") step[iS]!.Wait();
                    }
                for (int iS = 0; iS < Konst.MAX_STEP; iS++)
                    if (Action.moveStep[iS] && Set.Step[iS].Mode == "MULTI") step[iS]!.Wait();

                if (Action.Oscill) Oscill();
                if (Action.startSpc) spc?.Start(Set.Spc.TimeMeas);
                if (Action.copyArchive) data!.CopyArchive(0);
                if (Action.displayPlot) Display.LogPlot();

                // Future:
                // Analysis.Process(data.Slice);
                // Feedback.Process(data.Slice);

                if (Action.Save) Store.Save();
                if (Action.stopSpc) spc?.Stop();

                loop++;
            }
            Display.Text("Measurement finished");
        }

        // Put the system at rest: standard end procedures, each one independent so a failure does not stop the others
        private static void Close() {
            for (int iS = 0; iS < Konst.MAX_STEP; iS++) { int i = iS; Safe(() => step[i]?.Close()); }
            Safe(() => spc?.Close());
            Safe(Store.Close);
            Array.Clear(step);
            spc = null;
        }

        // ===== INFRASTRUCTURE =====
        private static void InitSpc() {
            data = new Data();
            spc = Set.Spc.Type switch {
                "TEST" => new SpcTest(),
                "SWAB" => new SpcSwab(),
                "DOS" => new SpcDos(),
                "NONE" => null
            };
            spc?.Init();
            Display.Init();
        }

        private static void Oscill() {
            Display.Text("Oscilloscope, press CONTINUE to go on");
            spc?.Start(Set.Spc.TimeOscill);

            while (!Set.Display.Continue) {
                data!.CopyTemp();
                Display.LogPlot();
            }

            spc?.Stop();
            Set.Display.Continue = false;
            spc?.isTrash = true;
        }

        // Called in every wait loop: leave on user Abort or on an error of the SPC acquisition task
        public static void Check() {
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
