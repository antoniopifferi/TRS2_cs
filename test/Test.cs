using System.Runtime.InteropServices;
using System.Text.Json;

namespace TRS2 {
    // Standard scans on the simulators: each one fills Set, calls Run.Measure and compares the results with the expected ones.
    // To add a scan: write a function that calls Measure and Check, and add one line in Main.
    public static class Test {
        static bool Verbose = false;     // true: print also the messages of the Display page
        const double TIMEOUT = 30;       // s, a measurement still running after this time is aborted
        static readonly string DIR = Path.Combine(Path.GetTempPath(), "TRS2_test");

        // Results of the last measurement, one item per loop pass, taken from the events that feed the Display page
        static List<string> loops = [];  // Actual of LOOP1..LOOP5, e.g. "00012"
        static List<double> area = [];   // counts of ROI_01, i.e. first page
        static List<double> pos = [];    // position of STEP1, user units
        static List<Acq> acq = [];       // record of each histogram
        static double posNow;            // last position shown, also after the end of the loop
        static string error = "";        // text of the pop-ups
        static bool aborted;

        static List<double> errAtt = [];  // error of each point of a continuous scan, dB
        static List<double> errPos = [];  // error of the position in Acq, user units (dB)
        static int slowPlot;             // ms spent at each plot
        static Func<int, int>? slow;     // simulated slow display: ms spent at each loop pass
        static Func<string, string?>? answer;   // answer when the data file exists; null = nobody answers
        static List<(double pos, long area)> trimRoi = [];   // ROI_01 and position shown during a Trim (Status on)
        static int numPlot;              // plots shown
        static List<string> asked = [];  // names suggested for the .pos files, "home" for the question on Home
        static Func<string, string?>? answerPos;
        static bool answerHome;
        static int[] actual = new int[Konst.MAX_LOOP];
        static List<string> wrong = [];
        static int numFail;

        static int Main() {
            Display.LoopUpdated += (i, value) => actual[i] = value;
            Display.StepUpdated += (i, value) => { if (i == 0) posNow = value; };
            Display.Updated += data => { numPlot++; if (slowPlot > 0) Thread.Sleep(slowPlot); };
            Display.RoiUpdated += (res, zoom) => { if (InTrim()) { trimRoi.Add((posNow, res[0].Area)); return; } loops.Add(string.Concat(actual)); area.Add(res[0].Area); pos.Add(posNow); acq.Add(Run.data!.Acq); Thread.Sleep(slow?.Invoke(area.Count - 1) ?? 0); };
            Display.ErrorRequested += text => error += text;
            Display.FileRequested += path => answer?.Invoke(path);
            Display.PosRequested += (title, path) => { asked.Add(Path.GetFileName(path)); return answerPos?.Invoke(path); };
            Display.YesRequested += text => { asked.Add("home"); return answerHome; };
            Display.TextRequested += (text, newline) => { aborted |= text.StartsWith("ABORTED"); if (Verbose) Console.Write(text + (newline ? "\n" : "")); };
            if (Directory.Exists(DIR)) Directory.Delete(DIR, true);
            Directory.CreateDirectory(DIR);
            // todo = stage of doc/strategy.md that will make the scan pass; delete it when the scan passes
            Scan("1 Nested loops and file", Nested);
            Scan("2 DOS spectrum", Spectrum);
            Scan("3 Attenuator", Attenuator);
            Scan("4 Downward loop and Home", Downward);
            Scan("5 Stepper with Loop NONE", LoopNone);
            Scan("6 Error, Abort, restart", Restart);
            Scan("6 Restart with fewer points", FewerPoints);
            Scan("7 Wait SPC", () => WaitFor("SPC"));
            Scan("8 Wait DELAY", () => WaitFor("DELAY"));
            Scan("9 Wait TIME", () => WaitFor("TIME"));
            Scan("10 Wait TIME, late display", Late);
            Scan("11 Cont without stepper", ContAlone);
            foreach (string cont in new[] { "CONT", "RANGE" })
                foreach (string wait in cont == "RANGE" ? new[] { "SPC", "DELAY", "TIME", "POS" } : new[] { "SPC", "DELAY", "TIME" })
                    Scan($"12 Stepper {cont} {wait}", () => ContStep(cont, wait));
            Scan("13 XY, Y NONE", () => ScanXY("NONE"));
            Scan("13 XY, Y CONT", () => ScanXY("CONT"));
            Scan("13 XY, Y RANGE", () => ScanXY("RANGE"));
            foreach (string wait in new[] { "SPC", "DELAY", "TIME", "POS" })
                Scan($"14 10 ms, slow step, {wait}", () => Fast(wait));
            Scan("15 Stalled stepper", Stalled);
            Scan("16 Data file", DataFile);
            Scan("17 Settings beside it", Settings);
            Scan("18 Position file", PosFile);
            Scan("19 Dos file, interpolated", DosFile);
            foreach (string wait in new[] { "SPC", "DELAY" }) Scan($"20 Trim LIGHT {wait}", () => TrimRange("LIGHT", wait));
            foreach (string wait in new[] { "SPC", "DELAY", "TIME", "POS" }) Scan($"20 Trim CONT {wait}", () => TrimRange("CONT", wait));
            foreach (string type in new[] { "LIGHT", "CONT" }) {
                Scan($"21 Trim {type}, Sign and best", () => TrimSign(type));
                Scan($"22 Trim {type}, width", () => TrimWidth(type));
                Scan($"22 Trim {type}, few counts", () => TrimLowCounts(type));
            }
            Scan("23 Trim, Display and Status", TrimShow);
            Scan("24 Trim, Abort and errors", TrimErrors);
            Scan("25 Trim, .TRM file", TrimFile);
            Scan("26 Trim, Prompt", TrimPrompt);
            Console.WriteLine(numFail == 0 ? "\nOK" : $"\n{numFail} FAILED");
            return numFail;
        }

        // ===== SCANS =====
        // LOOP5 is the inner loop; the file has the same histograms that were displayed; an existing file is overwritten only if the user says so
        static void Nested() {
            Set.Spc.NumDet = 2;
            Loop(4, 0, 1);
            Loop(5, 0, 2);
            Set.Store.Save = true;
            Measure();
            string path = Store.DataPath;
            Check(loops.SequenceEqual(["00000", "00001", "00002", "00010", "00011", "00012"]), "loop order " + string.Join(" ", loops));
            Check(FileArea(path).SequenceEqual(area), "file different from the displayed data");
            byte[] old = File.ReadAllBytes(path);
            answer = null;
            Measure();
            Check(File.ReadAllBytes(path).SequenceEqual(old), "file overwritten without asking");
            answer = p => Path.Combine(DIR, "New.DAT");
            Measure();
            Check(File.ReadAllBytes(path).SequenceEqual(old), "old file changed, with a new name given");
            Check(FileArea(Path.Combine(DIR, "New.DAT")).SequenceEqual(area), "new file different from the displayed data");
            answer = p => p;
            Measure();
            Check(FileArea(path).SequenceEqual(area), "file not overwritten");
        }

        // The settings beside the data file: same name, also when the user gives a new one; only the .DAT is checked for overwriting
        static void Settings() {
            string Json(string name) => Path.Combine(DIR, name + ".json");
            int Last(string name) => JsonSerializer.Deserialize<SetData>(File.ReadAllText(Json(name)))!.Loop[4].Last;
            Set.Store.Save = true;
            Set.Store.Prefix = "Set";
            File.WriteAllText(Json("Set0000"), "old");
            Loop(5, 0, 2);
            Measure();
            Check(Last("Set0000") == 2, "settings of the first run");
            Loop(5, 0, 3);
            answer = p => Path.Combine(DIR, "SetNew.DAT");
            Measure();
            Check(Last("SetNew") == 3 && Last("Set0000") == 2, "settings with a new name");
            answer = null;   // the user does not save
            Loop(5, 0, 4);
            Measure();
            Check(Last("SetNew") == 3 && Last("Set0000") == 2, "settings written without the data file");
            answer = p => p;
            Measure();
            Check(Last("Set0000") == 4, "settings not overwritten with the data file");
            Set.Store.SaveSet = false;
            Set.Store.Tag = 1;
            Measure();
            Check(File.Exists(Path.Combine(DIR, "Set0001.DAT")) && !File.Exists(Json("Set0001")), "SaveSet off");
        }

        // Each point of a spectrum is equal to the same wavelength measured alone
        static void Spectrum() {
            Set.Spc.Type = "SIM_DOS";
            foreach (var d in Set.Dos)
                if (d.Param is "Mua" or "Mus" or "Lambda") d.Loop = 4;
            foreach (var d in Set.Dos)
                if (d.Param is "Mua" or "Mus") d.File = "Abdomen";
            List<double> alone = [];
            for (int lambda = 650; lambda <= 950; lambda += 100) {
                Loop(5, lambda, lambda);
                Measure();
                alone.AddRange(area);
            }
            Loop(5, 650, 950, 100);
            Measure();
            Check(area.Count == alone.Count, $"{area.Count} points instead of {alone.Count}");
            for (int i = 0; i < Math.Min(area.Count, alone.Count); i++)
                Check(Math.Abs(area[i] - alone[i]) < 5 * Math.Sqrt(area[i] + alone[i]), $"{650 + 100 * i} nm: {area[i]} counts, alone {alone[i]}");
        }

        // The counts follow the position of the attenuator (StepSimAtt: user units = dB)
        static void Attenuator() {
            Set.Spc.Type = "SIM_DOS";
            Set.Spc.TimeMeas = 0.1;
            Set.Dos[3].Value = 100;   // Power: enough counts also at 50 dB
            Loop(5, 0, 50, 10);
            Stepper(loop: 5, factor: 10, freq: 500);   // 0.2 s per move
            Measure();
            for (int i = 0; i < area.Count; i++) {
                double att = 10 * Math.Log10(area[0] / area[i]);
                Check(Math.Abs(att - 10 * i) < 0.5, $"set {10 * i} dB, measured {att:F1} dB");
            }
            Check(Math.Abs(area[0] / area[4] / 10000 - 1) < 0.05, $"40 dB: signal reduced by {area[0] / area[4]:F0} instead of 10000");
        }

        // First > Last goes down, and at the end the stepper goes back Home
        static void Downward() {
            Loop(5, 5, 0);
            Set.Loop[4].Home = 2;
            Stepper(loop: 5, factor: 10, freq: 500);
            Measure();
            Check(pos.SequenceEqual([5, 4, 3, 2, 1, 0]), "positions " + string.Join(" ", pos));
            Check(posNow == 2, $"end at {posNow} instead of Home = 2");
        }

        // A stepper without loop is allowed: it does not move during the scan
        static void LoopNone() {
            Loop(5, 1, 3);
            Stepper(loop: 0, factor: 10, freq: 500);
            Measure();
            Check(area.Count == 3, $"{area.Count} points instead of 3");
        }

        // After an error or an Abort everything is closed, and the next measurement is normal
        static void Restart() {
            Set.Trim[0].Step = 0;
            Set.Trim[0].Roi = 31;   // page 32 does not exist
            Measure(errorExpected: true);
            Check(error.Contains("Trim 1"), "no error for a Trim with a wrong ROI");
            Set.Trim[0].Step = -1;
            Loop(5, 0, 100, 100);
            Stepper(loop: 5, factor: 1, freq: 10);   // 10 s to move
            Measure(abortAfter: 1);
            Check(area.Count == 1 && posNow < 100, $"Abort did not stop the move: {area.Count} points, position {posNow}");
            Set.Step[0].Freq = 1000;
            Measure();
            Check(pos.SequenceEqual([0, 100]), "restart: positions " + string.Join(" ", pos));
        }

        // The Oscilloscope before the measurement uses the first point, also if the previous run ended on a point that no longer exists
        static void FewerPoints() {
            Set.Spc.Type = "SIM_DOS";
            Set.Dos[1].Loop = 4;   // Mua
            Set.Dos[1].File = "Abdomen";
            foreach (System.Action run in new System.Action[] { Run.Measure, Run.Oscilloscope }) {
                Set.Loop[4].Cont = "NONE";
                Loop(5, 650, 850, 100);
                Measure();
                Set.Loop[4].Cont = "RANGE";   // one point less
                loops = [];
                Set.Display.Continue = false;
                using (new Timer(_ => Set.Display.Continue = true, null, 300, Timeout.Infinite)) run();
                Check(error == "", error.Replace("\n", ", "));
                Check(loops.Count > 0 && loops[0] == "00000", "the Oscilloscope does not start from the first point");
            }
        }

        // Each Wait: right effective time and counts with a slow display, also when the attenuator moves, and Abort at once
        static void WaitFor(string wait) {
            const double T = 0.1;
            Set.Spc.Type = "SIM_DOS";
            Set.Spc.Wait = wait;
            Set.Spc.TimeMeas = T;
            Set.Dos[3].Value = 100;
            Loop(5, 1, 20);
            Set.Loop[4].Cont = "CONT";
            slow = i => 40;
            Measure();
            CheckTime(T);
            for (int i = 1; i < area.Count; i++)
                Check(Math.Abs(area[i] / area[0] * acq[0].TimeEff / acq[i].TimeEff - 1) < 0.02, $"pass {i}: counts {area[i]}, first pass {area[0]}");
            if (wait == "TIME") CheckPeriod(T);
            slow = null;
            Set.Loop[4].Cont = "NONE";
            Attenuator();
            CheckTime(T);
            Loop(5, 1, 3);
            Set.Step[0].Type = "NONE";
            Set.Spc.TimeMeas = 10;
            double t0 = Clock.Now;
            Measure(abortAfter: 0.5);
            Check(Clock.Now - t0 < 2.5, $"Abort after 0.5 s, end after {Clock.Now - t0:F1} s");
        }

        // One pass is much longer than TimeMeas: the next ones catch up, and the photons of the late pass are not lost
        static void Late() {
            const double T = 0.1;
            Set.Spc.Type = "SIM_DOS";
            Set.Spc.Wait = "TIME";
            Set.Spc.TimeMeas = T;
            Loop(5, 1, 20);
            Set.Loop[4].Cont = "CONT";
            slow = i => i == 5 ? 350 : 0;
            Measure();
            CheckPeriod(T, from: 12);
            Check(acq.Max(a => a.TimeEff) > 0.3, "the late pass has a normal effective time");
            Check(Math.Abs(acq.Sum(a => a.TimeEff) - 20 * T) < 0.05, $"total effective time {acq.Sum(a => a.TimeEff):F3} s instead of {20 * T} s");
        }

        // Without stepper: NONE has a gap (display) at each pass, CONT has none, also when the outer loop advances
        static void ContAlone() {
            const double T = 0.1;
            Set.Spc.Type = "SIM_DOS";
            Set.Spc.TimeMeas = T;
            Loop(4, 1, 3);
            Loop(5, 1, 5);
            slow = i => 40;
            foreach (string wait in new[] { "SPC", "DELAY", "TIME" })
                foreach (string cont in new[] { "NONE", "CONT" }) {
                    Set.Spc.Wait = wait;
                    Set.Loop[4].Cont = cont;
                    Measure();
                    Check(area.Count == 15, $"{area.Count} points instead of 15");
                    for (int i = 1; i < acq.Count; i++) {
                        double gap = acq[i].Start - acq[i - 1].Start - T;
                        Check(cont == "NONE" ? gap > 0.035 : gap < 0.025, $"{wait} {cont} pass {i}: gap {gap * 1000:F0} ms");
                    }
                }
            Set.Loop[4].Cont = "RANGE";
            Check(Set.Loop[4].Num == 4, "RANGE: Num is not Num-1");
        }

        // The attenuator moves slowly during the acquisitions, up and down, in 2 lines: compare with the exact mean over each interval
        static void ContStep(string cont, string wait) {
            const double T = 0.2;
            double full = Full(T);
            Set.Spc.Wait = wait;
            Set.Loop[4].Cont = cont;
            Loop(4, 1, 2);
            foreach (int sign in new[] { 1, -1 }) {
                Loop(5, sign > 0 ? 0 : 20, sign > 0 ? 20 : 0, 4);
                Stepper(loop: 5, factor: 100, freq: 5000);
                slow = i => 30;
                Measure();
                int num = cont == "RANGE" ? 5 : 6;
                Check(area.Count == 2 * num, $"{area.Count} points instead of {2 * num}");
                for (int i = 0; i < area.Count; i++) {
                    double a = Set.Loop[4].First + sign * 4 * (i % num);
                    int width = cont == "CONT" && i % num == num - 1 ? 0 : 4;   // CONT: the last pass is at Last, without movement
                    double trans = area[i] / full * T / acq[i].TimeEff;
                    CheckAtt($"sign {sign} pass {i}", trans, a, a + sign * width);
                    CheckPos($"sign {sign} pass {i}", trans, acq[i].Pos[0], width);
                }
                Check(posNow == Set.Loop[4].Home, $"end at {posNow} instead of Home");
            }
        }

        // 200 histograms of 10 ms, 0.1 dB each, with a stepper that takes 20 ms to answer and is 3% slower than asked (6 intervals at the end)
        static void Fast(string wait) {
            const double T = 0.01, INTERVAL = 0.1;
            StepSimAtt.Latency = 20;
            StepSimAtt.SpeedError = -0.03;
            double full = Full(T);
            Set.Spc.Wait = wait;
            Loop(4, 0, 20);
            Loop(5, 1, 10);
            Set.Loop[3].Cont = "RANGE";
            Stepper(loop: 4, factor: 1000, freq: 5000);
            Measure();
            Check(area.Count == 200, $"{area.Count} points instead of 200");
            double errAcq = 0, errNom = 0;
            for (int i = 0; i < area.Count; i++) {
                double real = -10 * Math.Log10(area[i] / full * T / acq[i].TimeEff);
                errAcq = Math.Max(errAcq, Math.Abs(acq[i].Pos[0] - real) / INTERVAL);
                errNom = Math.Max(errNom, Math.Abs((i + 0.5) * INTERVAL - real) / INTERVAL);
            }
            Console.Write($"max error (intervals): Acq {errAcq:F2}, nominal {errNom:F2}  ");
            Check(errAcq < 2, $"position in Acq wrong by {errAcq:F2} intervals");
            if (wait == "POS") Check(errNom < 2, $"position wrong by {errNom:F2} intervals");
        }

        // The motor does not move: the measurement stops with an error. POS without a stepper in RANGE is an error at Init
        static void Stalled() {
            Set.Spc.Wait = "POS";
            Loop(5, 0, 10);
            Set.Loop[4].Cont = "RANGE";
            Stepper(loop: 5, factor: 100, freq: 1000);
            StepSimAtt.SpeedError = -1;
            double t0 = Clock.Now;
            Measure(errorExpected: true);
            Check(error.Contains("stalled"), "no error for a stalled stepper");
            Check(Clock.Now - t0 < 4, $"stopped only after {Clock.Now - t0:F1} s");
            StepSimAtt.SpeedError = 0;
            Measure();
            Check(area.Count == 10, "no restart after the error");
            Set.Loop[4].Cont = "CONT";
            Measure(errorExpected: true);
            Check(error.Contains("RANGE"), "no error for POS without RANGE");
        }

        // Length of the file, main fields of the header, and the sub-header of each curve against Acq: 2 boards, 2 detectors, all kinds of loops
        static void DataFile() {
            Set.Spc.NumDet = 2;
            Set.Spc.NumBoard = 2;
            Set.Spc.Wait = "TIME";
            Set.Store.Save = true;
            Set.Store.Prefix = "Sub";
            Loop(1, 7, 8);
            Loop(3, 5, 1, 2);
            Loop(5, 0, 6, 2);
            Set.Loop[4].Cont = "RANGE";
            Stepper(loop: 5, factor: 100, freq: 2000);
            Stepper(loop: 3, factor: 10, freq: 2000, number: 10);
            Measure();
            byte[] file = File.ReadAllBytes(Store.DataPath);
            const int NUM = 2 * 3 * 3, PAGES = 4;
            int curve = 204 + 4 * Set.Spc.NumBins;
            Check(area.Count == NUM && file.Length == 764 + NUM * PAGES * curve, $"{area.Count} points, file of {file.Length} bytes");
            Check(FileArea(Store.DataPath).SequenceEqual(area), "histograms different from the displayed data");
            int Int(int pos) => BitConverter.ToInt32(file, pos);
            double Dbl(int pos) => BitConverter.ToDouble(file, pos);
            Check(Int(4) == 1 && Int(12) == 764 && Int(16) == 204 && Int(20) == 4, "header: sizes");
            Check(Int(116) == Set.Spc.NumBins && Int(120) == PAGES && Int(124) == NUM && Int(128) == 1, "header: numbers");
            for (int i = 0; i < NUM * PAGES; i++) {
                int p = 764 + i * curve, page = i % PAGES;
                Acq a = acq[i / PAGES];
                Check(Int(p) == a.Pass && Int(p + 4) == page && Int(p + 8) == page / 2 + 1 && Int(p + 12) == page % 2 + 1, $"curve {i}: pass, page, board or detector");
                for (int l = 0; l < 5; l++)
                    Check(Int(p + 16 + 4 * l) == a.Loop[l] && Int(p + 36 + 4 * l) == Set.Loop[l].Val(a.Loop[l]), $"curve {i}: LOOP{l + 1}");
                Check(Dbl(p + 64) == Set.Spc.TimeMeas && Dbl(p + 72) == a.TimeEff && Dbl(p + 80) == a.Pos[0] && Dbl(p + 152) == a.Pos[9], $"curve {i}: times or positions");
                Check(Math.Abs(Dbl(p + 56) - Dbl(764 + 56) - (a.Start - acq[0].Start)) < 1e-6 && Dbl(p + 56) > 0, $"curve {i}: start");
            }
        }

        // Position file as for a laser: Home in a row of its own, points every 10, negative and not whole numbers. Missing values are interpolated
        static void PosFile() {
            string path = Path.Combine(Konst.ROOT, "pos", "_Test.pos");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "0\t0\r\n500\t-3.006\r\n510\t-1\r\n520\t0.5\r\n");
            try {
                Set.Spc.Type = "SIM_DOS";
                Set.Spc.TimeMeas = 0.05;
                Set.Spc.Wait = "TIME";
                Stepper(loop: 5, factor: 100, freq: 5000);
                Set.Step[0].FileName = "_Test";
                Loop(5, 500, 520, 5);
                Set.Loop[4].Home = 0;
                Measure();
                CheckPoints([-3.01, -2, -1, -0.25, 0.5]);
                Loop(5, 520, 500, 5);
                Measure();
                CheckPoints([0.5, -0.25, -1, -2, -3.01], home: 0.5);   // Loop() sets Home = First
                foreach (string cont in new[] { "RANGE", "CONT" }) {
                    Set.Loop[4].Cont = cont;
                    Loop(5, 500, 520, 5);   // the file ends at 520
                    Measure();
                    Check(area.Count == (cont == "RANGE" ? 4 : 5), $"{cont}: {area.Count} points");
                }
                for (int i = 0; i < acq.Count; i++)   // CONT: each interval has its own speed, so its mean is in the middle
                    Check(Math.Abs(acq[i].Pos[0] - new[] { -2.5, -1.5, -0.625, 0.125, 0.5 }[i]) < 0.2, $"CONT pass {i}: mean position {acq[i].Pos[0]:F2}");
                Set.Loop[4].Cont = "NONE";
                foreach (int home in new[] { 0, 490 }) {
                    Loop(5, 490, 500, 5);   // must not interpolate between the label 0 and 500
                    Set.Loop[4].Home = home;
                    Measure(errorExpected: true);
                    Check(error.Contains("490 is outside"), $"no error for a value outside the file, Home = {home}");
                }
            }
            finally { File.Delete(path); }

            void CheckPoints(double[] real, double home = 0) => Check(pos.Count == real.Length && pos.Zip(real).All(p => Math.Abs(p.First - p.Second) < 1e-6) && Math.Abs(posNow - home) < 1e-6,
                $"positions {string.Join(" ", pos)}, end {posNow}");
        }

        // A value between two rows of the file gives the same counts as the mean of the two rows
        static void DosFile() {
            string path = Path.Combine(Konst.REPO_DIR, "_Test.Mua");
            File.WriteAllText(path, "Lambda (nm)\tMua (cm-1)\r\n650\t0.1\r\n660\t0.2\r\n");
            try {
                Set.Spc.Type = "SIM_DOS";
                Set.Dos[3].Value = 100;
                Set.Dos[1].Value = 0.15;
                Loop(5, 655, 655);
                Measure();
                double alone = area[0];
                Set.Dos[1].Loop = 4;
                Set.Dos[1].File = "_Test";
                Loop(5, 650, 660, 5);
                Measure();
                Check(area.Count == 3 && Math.Abs(area[1] / alone - 1) < 0.02, $"counts at 655: {area[1]} instead of {alone}");
                Check(area[0] > area[1] * 1.05 && area[1] > area[2] * 1.05, "counts do not follow the file");
                Loop(5, 645, 650, 5);
                Measure(errorExpected: true);
                Check(error.Contains("645") && error.Contains("outside"), "no error for a value outside the file");
            }
            finally { File.Delete(path); }
        }

        // Fast X: STEP1 on LOOP5, RANGE. Slow Y: STEP2 on LOOP4. The two attenuations are summed
        static void ScanXY(string contY) {
            const double T = 0.2;
            const int NX = 5;
            double full = Full(T);
            Set.Spc.Wait = "TIME";
            Loop(4, 0, 6, 2);
            Loop(5, 0, 10, 2);
            Set.Loop[3].Cont = contY;
            Set.Loop[4].Cont = "RANGE";
            Stepper(loop: 5, factor: 100, freq: 2000);          // 0.5 s to come back
            Stepper(loop: 4, factor: 100, freq: 2000, number: 2);
            Measure();
            int numY = contY == "RANGE" ? 3 : 4;
            Check(area.Count == numY * NX, $"{area.Count} points instead of {numY * NX}");
            for (int i = 0; i < area.Count; i++) {
                int x = i % NX, y = i / NX;
                double time = numY * NX * T + (numY - 1) * 0.5;   // s, all the scan
                double Y(int ix) => contY switch { "NONE" => 2 * y, "CONT" => Math.Min(2 * (y + (double)ix / NX), 6), _ => 6 * (y * (NX * T + 0.5) + ix * T) / time };
                CheckAtt($"x {x} y {y}", area[i] / full, 2 * x + Y(x), 2 * x + 2 + Y(x + 1));
                CheckPos($"x {x} y {y}", area[i] / full, acq[i].Pos[0] + acq[i].Pos[1], 2 + Y(x + 1) - Y(x));
            }
        }

        // RANGE from above and from below: it stops at 10 dB, just after the goal, and the data that follow are measured there.
        // The signal falls with the position (dB): Sign of the stepper = NEG. The sign of Delta is ignored. LOOP5 has 3 points: Trim at each one, the second time it does not move
        static void TrimRange(string type, string wait) {
            double full = Full(0.1) / 0.1;
            Set.Spc.Wait = wait == "POS" ? "SPC" : wait;
            Set.Step[0].Sign = "NEG";
            Trim(type, wait, "RANGE", delta: 0.5, num: 50);
            Set.Trim[0].GoalCps = full / 10;
            Set.Trim[0].LowCps = full / 14;
            Set.Trim[0].HighCps = full / 7;
            Loop(5, 1, 3);
            Stepper(loop: 1, factor: 100, freq: 5000);
            foreach (int first in new[] { 0, 20 }) {
                Loop(1, first, first);
                Set.Trim[0].Delta = -Set.Trim[0].Delta;
                Measure();
                Check(area.Count == 3, $"{area.Count} points instead of 3");
                double over = first == 0 ? pos[0] - 10 : 10 - pos[0];
                Console.Write($"from {first} dB: {pos[0]:F2}  ");
                Check(over > -0.05 && over < (type == "LIGHT" ? 0.55 : 1.1), $"from {first} dB: stopped at {pos[0]:F2} dB");
                for (int i = 0; i < area.Count; i++) {
                    double att = -10 * Math.Log10(area[i] / acq[i].TimeEff / full);
                    Check(Math.Abs(att - pos[i]) < 0.1 && pos[i] == pos[0], $"from {first} dB, point {i}: position {pos[i]:F2}, measured {att:F2} dB");
                }
            }
        }

        // UP, DOWN and MIDDLE, HIGHER and LOWER, with a goal that can or cannot be reached: in this case to the best point, also at the limit of the stepper
        static void TrimSign(string type) {
            double full = Full(0.1) / 0.1;
            Loop(1, 10, 10);
            Stepper(loop: 1, factor: 100, freq: 5000);
            Trim(type, "SPC", "", delta: 1, num: 6);
            (string scan, string sign, double goal, double min, double max)[] cases = [
                ("DOWN", "HIGHER", full / Math.Pow(10, 0.75), 6, 7.5),    // goal at 7.5 dB
                ("UP", "LOWER", full / Math.Pow(10, 1.25), 12.5, 14),
                ("DOWN", "HIGHER", 1e12, 4, 5),                           // never: the best is at the end of the scan
                ("UP", "HIGHER", 1e12, 10, 11),                           // never: the best is at the beginning
                ("MIDDLE", "LOWER", 0, 12, 13),
                ("MIDDLE", "HIGHER", 1e12, 7, 8),
                ("UP", "HIGHER", 1, 10, 10)];                             // already reached: it does not move
            foreach (var c in cases) {
                (Set.Trim[0].Scan, Set.Trim[0].Sign, Set.Trim[0].GoalCps) = (c.scan, c.sign, c.goal);
                Measure();
                Check(pos[0] >= c.min - 0.02 && pos[0] <= c.max + 0.02, $"{c.scan} {c.sign} {c.goal:G3}: stopped at {pos[0]:F2} dB instead of {c.min}..{c.max}");
            }
            Set.Step[0].MaxHw = 1250;
            (Set.Trim[0].Scan, Set.Trim[0].Sign, Set.Trim[0].GoalCps) = ("UP", "LOWER", 0);
            Measure();
            Check(pos[0] > 12 && pos[0] <= 12.5, $"limit at 12.5 dB: stopped at {pos[0]:F2} dB");
        }

        // The width of the pulse has a minimum at 7: LOWER with an impossible goal finds it. The trend is not monotonous
        static void TrimWidth(string type) {
            Stepper(loop: 0, factor: 100, freq: 5000);
            Run.Abort = false;
            foreach (var (scan, sign, goal, min, max) in new[] { ("UP", "POS", 0.0, 6.4, 7.6), ("UP", "NEG", 160.0, 3.9, 5.1),   // width 160 at position 4
                                                                 ("RANGE", "NEG", 160.0, 3.9, 5.1), ("RANGE", "POS", 160.0, 0, 0) }) {   // the last: wrong side, back to the start
                Set.Step[0].Sign = sign;
                Run.data = new Data();
                Run.roi = [new Roi { Page = 0, First = 0, Last = Set.Spc.NumBins - 1, Fract = 0.5, Valid = true }];
                Roi.NumBins = Set.Spc.NumBins;
                Roi.BinWidth = Set.Spc.BinWidth;
                var step = new StepSimAtt(0);
                var spc = new SpcPulse();
                step.Init();
                spc.Init();
                Trim(type, "TIME", scan, delta: 1, num: 12);
                (Set.Trim[0].Target, Set.Trim[0].Sign, Set.Trim[0].GoalCps) = ("WIDTH", "LOWER", goal);
                new Trim(0, step, spc).Auto();
                Console.Write($"{scan} {sign}: {step.User(step.Pos):F2}  ");
                Check(step.User(step.Pos) >= min && step.User(step.Pos) <= max, $"goal {goal} ps: stopped at {step.User(step.Pos):F2} instead of {min}..{max}");
                spc.Close();
                step.Close();
            }
        }

        // The signal falls until it disappears: the points with fewer than 1000 counts are ignored, although their width is the smallest
        static void TrimLowCounts(string type) {
            Full(0.05);
            Stepper(loop: 0, factor: 100, freq: 50000);
            foreach (string scan in new[] { "UP", "RANGE" })
                foreach (double power in scan == "UP" ? new[] { 0.001, 1e-6 } : new[] { 0.001 }) {   // 1e-6: never enough counts
                    Set.Dos[3].Value = power;
                    Trim(type, "SPC", scan, delta: 5, num: 10);
                    (Set.Trim[0].Target, Set.Trim[0].Sign, Set.Trim[0].GoalCps, Set.Trim[0].Status) = ("WIDTH", "LOWER", scan == "UP" ? 0 : 1, true);
                    Set.Step[0].Sign = "NEG";   // RANGE, width above Goal: it goes up in dB
                    Measure();
                    string name = $"{scan}, power {power}";
                    Check(trimRoi.Count == 11, $"{name}: {trimRoi.Count} points instead of 11");
                    if (power < 1e-5) Check(pos[0] == 0, $"{name}: stopped at {pos[0]} instead of the start");
                    else Check(trimRoi.MinBy(r => Math.Abs(r.pos - pos[0])).area > 900, $"{name}: stopped at {pos[0]}, " + string.Join(" ", trimRoi));
                }
        }

        // Pulse whose FWHM (ps) is 100 + 20 * |x - 7|, with x = position of the StepSimAtt
        class SpcPulse : Spc {
            private double seconds, last;
            private double[] sum = [];
            private uint[] hist = [];
            protected override void InitDev() { sum = new double[Set.Spc.NumBins]; hist = new uint[Set.Spc.NumBins]; }
            protected override void StartDev() { Array.Clear(sum); last = Clock.Now; }
            protected override void RestartDev() => StartDev();
            protected override void StopDev() { }
            protected override void CloseDev() { }
            protected override void SetTimeDev(double seconds) => this.seconds = seconds;
            protected override void WaitDev() { double end = Clock.Now + seconds; while (Running && Clock.Now < end) { Thread.Sleep(2); PollDev(); } }
            protected override void PollDev() {
                double now = Clock.Now, sigma = (100 + 20 * Math.Abs(Run.data!.SimAtt.Sum(s => s.Att) - 7)) / 2.355 / Set.Spc.BinWidth;
                if (now - last < 0.002) return;
                for (int i = 0; i < sum.Length; i++) { double u = (i - sum.Length / 2) / sigma; sum[i] += (now - last) * 1e6 / sigma * Math.Exp(-u * u / 2); }
                last = now;
            }
            protected override void GetDev() { for (int i = 0; i < sum.Length; i++) hist[i] = (uint)sum[i]; }
            protected override void CopyDev(Span<uint> destination) => hist.CopyTo(destination);
        }

        // Trim at each step of LOOP4, before a loop with CONT, on a stepper without loop. Display and Status are independent
        static void TrimShow() {
            double full = Full(0.05) / 0.05;
            Loop(4, 1, 2);
            Loop(5, 1, 3);
            Set.Loop[4].Cont = "CONT";
            Stepper(loop: 0, factor: 100, freq: 5000);
            foreach (string type in new[] { "LIGHT", "CONT" })
                foreach (bool plot in new[] { false, true })
                    foreach (bool status in new[] { false, true }) {
                        Trim(type, "SPC", "UP", delta: 0.5, num: 8);
                        Set.Trim[0].Loop = 3;
                        (Set.Trim[0].Sign, Set.Trim[0].GoalCps) = ("LOWER", full / Math.Pow(10, 0.22));   // goal at 2.2 dB, the second time already reached
                        Set.Trim[0].Display = plot;
                        Set.Trim[0].Status = status;
                        slowPlot = plot ? 40 : 0;   // less than Time: a slower one delays the stop of the motor, see architecture.md
                        Measure();
                        slowPlot = 0;
                        string name = $"{type}, Display {plot}, Status {status}";
                        Check(area.Count == 6 && loops[3] == "00010", $"{name}: {area.Count} points");
                        Check(plot ? numPlot > 6 : numPlot == 6, $"{name}: {numPlot} plots");
                        Check(status ? trimRoi.Count > 5 : trimRoi.Count == 0, $"{name}: {trimRoi.Count} ROI updates");
                        Check(pos[0] > 2.2 && pos[0] < 3.3, $"{name}: stopped at {pos[0]:F2} dB");
                        Check(pos.All(p => p == pos[0]), $"{name}: moved during the measurement: " + string.Join(" ", pos));
                    }
        }

        // Abort during a Trim stops the motor; wrong combinations stop at Init; a stalled motor is an error
        static void TrimErrors() {
            Full(0.1);
            Loop(1, 0, 0);
            Stepper(loop: 1, factor: 1, freq: 1000);
            foreach (string type in new[] { "LIGHT", "CONT" }) {
                Trim(type, "SPC", "UP", delta: 1, num: 1000);
                Set.Trim[0].GoalCps = 1e12;
                Measure(abortAfter: 1);
                Check(area.Count == 0, $"{type}: {area.Count} points after an Abort");
            }
            StepSimAtt.SpeedError = -1;
            Set.Trim[0].Delta = 10;
            Measure(errorExpected: true);
            Check(error.Contains("stalled"), "no error for a stalled stepper");
            StepSimAtt.SpeedError = 0;
            Set.Trim[0].Delta = 0.4;
            Measure(errorExpected: true);
            Check(error.Contains("less than one step"), "no error for a Delta of 0 steps");
            Set.Trim[0].Delta = 10;
            Set.Loop[0].Cont = "CONT";
            Measure(errorExpected: true);
            Check(error.Contains("Cont"), "no error for the stepper of a loop with Cont");
            Set.Loop[0].Cont = "NONE";
            Set.Step[0].Type = "NONE";
            Measure(errorExpected: true);
            Check(error.Contains("STEP1 is NONE"), "no error for a Trim without stepper");
            Stepper(loop: 1, factor: 1, freq: 1000);
            Stepper(loop: 4, factor: 1, freq: 1000, number: 2);
            Loop(4, 0, 4);
            Set.Loop[3].Cont = "RANGE";
            Set.Trim[0].Loop = 4;
            Measure(errorExpected: true);
            Check(error.Contains("STEP2 is moving"), "no error for a Trim during a RANGE");
        }

        // ROI chosen by the file: 2 = a part of the curve, 4 = all of it. 0 and -1 = no Trim: the stepper and also Spc are left alone (loop with CONT)
        static void TrimFile() {
            const double T = 0.1;
            string path = Path.Combine(Konst.ROOT, "trm", "_Test.TRM");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            void Write(params string[] rows) => File.WriteAllLines(path, rows);
            try {
                Set.RoiMode = "MANUAL";
                foreach (var r in Set.Roi) r.Page = 0;
                Set.Roi[1].Last = 40;
                Full(T);
                double part = Run.roi[1].Area / T, all = Run.roi[3].Area / T, goal = part / 10;
                Stepper(loop: 0, factor: 100, freq: 5000);
                Trim("LIGHT", "SPC", "UP", delta: 0.5, num: 100);
                (Set.Trim[0].Loop, Set.Trim[0].Sign, Set.Trim[0].GoalCps, Set.Trim[0].FileName, Set.Trim[0].Roi) = (4, "LOWER", goal, "_Test", 31);
                Set.Loop[4].Cont = "CONT";
                Write("630\t4", "600\t2", "", "610\t0", "620\t-1", "640\t2", "999\t40");   // any order, other values are not used
                Loop(4, 1, 2);
                Loop(5, 600, 640, 10);
                Measure();
                double pos2 = 10, pos4 = 10 * Math.Log10(all / goal);
                Check(pos4 > pos2 + 1, $"the two ROIs are too similar: {pos4:F1} dB");
                Check(pos.Count == 10 && pos[0] > pos2 - 0.1 && pos[0] < pos2 + 0.6, "ROI_02: positions " + string.Join(" ", pos));
                Check(pos[1] == pos[0] && pos[2] == pos[0], "Trim with ROI 0 or -1: positions " + string.Join(" ", pos));
                Check(pos[3] > pos4 - 0.1 && pos[3] < pos4 + 0.6, $"ROI_04: position {pos[3]} instead of {pos4:F1}");
                Check(pos[4] == pos[3], "goal already reached: positions " + string.Join(" ", pos));
                for (int i = 1; i < 10; i++) {
                    double gap = acq[i].Start - acq[i - 1].Start - T;
                    Check(i % 5 is 1 or 2 ? gap < 0.025 : gap > 0.05, $"pass {i}: gap {gap * 1000:F0} ms");
                }
                Set.Loop[4].Cont = "NONE";
                Loop(4, 1, 1);
                Loop(5, 640, 600, 10);   // downward
                Measure();
                Check(pos[1] > pos4 - 0.1 && pos[0] < pos2 + 0.6, "downward: positions " + string.Join(" ", pos));
                Expect("605 is missing", () => Loop(5, 600, 610, 5));
                Expect("ROI 40", () => Loop(5, 999, 999));
                Expect("Invalid row", () => Write("999\tA"));
                Expect("needs a Loop", () => Set.Trim[0].Loop = -1);
                Set.Trim[0].Loop = 4;
                Expect("not found", () => Set.Trim[0].FileName = "_None");
            }
            finally { File.Delete(path); }

            void Expect(string text, Action change) {
                change();
                Measure(errorExpected: true);
                Check(error.Contains(text), $"no error '{text}'");
            }
        }

        // Positions found by the Trim, saved in a .pos file that starts from the one of the stepper, and used again by the next measurement
        static void TrimPrompt() {
            string dir = Path.Combine(Konst.ROOT, "pos"), old = Path.Combine(dir, "_Test.pos"), data = Path.Combine(dir, "_Data0000.pos");
            Directory.CreateDirectory(dir);
            string Rows(string path) => string.Join(" | ", Table.ReadPos(path).Select(r => string.Join(" ", r.Select(v => v.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)))));
            try {
                double full = Full(0.05) / 0.05;
                Set.Store.Prefix = "_Data";
                File.WriteAllText(old, "0\t1\r\n520\t9\r\n500\t3\t4\r\n510\t4\r\n530\t8\t9\r\n");
                Loop(5, 500, 520, 10);
                Set.Loop[4].Home = 0;
                Stepper(loop: 5, factor: 100, freq: 5000);
                Set.Step[0].FileName = "_Test";
                Trim("LIGHT", "SPC", "UP", delta: 1, num: 100);
                (Set.Trim[0].Loop, Set.Trim[0].Sign, Set.Trim[0].GoalCps, Set.Trim[0].Prompt) = (4, "LOWER", full / Math.Pow(10, 0.65), true);   // goal at 6.5 dB
                string before = File.ReadAllText(old);

                Measure();   // Cancel
                Check(asked.SequenceEqual(["_Data0000.pos"]) && !File.Exists(data), "cancel: asked " + string.Join(", ", asked));

                answerPos = path => path;   // the name suggested: 500 and 510 go to 7, 520 stays at 9. The end of the interval moves too
                Measure();
                Check(pos.SequenceEqual([7, 7, 9]), "positions " + string.Join(" ", pos));
                Check(asked.SequenceEqual(["_Data0000.pos", "home"]), "asked " + string.Join(", ", asked));
                Check(Rows(data) == "0 1 | 500 7 8 | 510 7 | 520 9 | 530 8 9", "file: " + Rows(data));
                Check(File.ReadAllText(old) == before, "the old file is changed");

                Set.Trim[0].Step = -1;   // the new file gives the same positions without Trim
                Set.Step[0].FileName = "_Data0000";
                Measure();
                Check(pos.SequenceEqual([7, 7, 9]) && asked.Count == 0, "with the new file: positions " + string.Join(" ", pos));

                Set.Trim[0].Step = 0;   // on the old file: its previous version is kept. Home becomes 0
                Set.Step[0].FileName = "_Test";
                answerPos = path => old;
                answerHome = true;
                Measure();
                Check(Rows(old) == "0 0 | 500 6 7 | 510 6 | 520 8 | 530 7 8", "Home at zero: " + Rows(old));
                Check(File.ReadAllText(Path.Combine(dir, "x_Test.pos")) == before, "no copy of the old file");

                Set.Step[0].FileName = "";   // stepper without file, on another loop, and only the values not excluded by the .TRM file
                Set.Step[0].Loop = -1;
                answerPos = path => path;
                Directory.CreateDirectory(Path.Combine(Konst.ROOT, "trm"));
                File.WriteAllText(Path.Combine(Konst.ROOT, "trm", "_Test.TRM"), "500\t1\r\n510\t-1\r\n520\t1\r\n");
                Set.Trim[0].FileName = "_Test";
                Measure();
                Check(Rows(data) == "500 7 | 520 7" && asked.Count == 1, "without file: " + Rows(data));
                Set.Trim[0].FileName = "";

                Set.Trim[1] = new(2) { Step = 0, Loop = 4, Type = "LIGHT", Scan = "UP", Sign = "HIGHER", GoalCps = 1, Time = 0.05, Delta = 1, Prompt = true };
                answerPos = null;
                Measure();
                Check(asked.SequenceEqual(["_Data0000_TRIM1.pos", "_Data0000_TRIM2.pos"]), "two Trims: asked " + string.Join(", ", asked));
                Set.Trim[1].Step = -1;

                answerPos = path => path;   // Abort: the positions already found are not lost
                Set.Spc.TimeMeas = 1;
                Measure(abortAfter: 2);
                Check(Rows(data).StartsWith("500 7") && !Rows(data).Contains("520"), "Abort: " + Rows(data));
                Set.Trim[0].Loop = -1;
                Measure(errorExpected: true);
                Check(error.Contains("Prompt needs a Loop") && asked.Count == 0, "no error for Prompt without Loop");
            }
            finally {
                foreach (string f in Directory.GetFiles(dir, "*_Test.pos").Concat(Directory.GetFiles(dir, "*_Data0000*.pos")).Append(Path.Combine(Konst.ROOT, "trm", "_Test.TRM"))) File.Delete(f);
            }
        }

        // ===== TOOLS =====
        // Trim 1 on STEP1 and ROI_01, once at the first pass (Loop NONE)
        static void Trim(string type, string wait, string scan, double delta, int num) {
            var t = Set.Trim[0];
            (t.Type, t.Wait, t.Scan, t.Delta, t.Num) = (type, wait, scan, delta, num);
            (t.Step, t.Roi, t.Loop, t.Time) = (0, 0, -1, 0.05);
        }

        // The record of the histogram has no loop yet: it is not data
        static bool InTrim() => Set.Trim[0].Step >= 0 && Run.data!.Acq.Loop == null;

        // Counts of the simulator without attenuation
        static double Full(double time) {
            Set.Spc.Type = "SIM_DOS";
            Set.Spc.TimeMeas = time;
            Set.Dos[3].Value = 100;
            Measure();
            return area[0];
        }

        // Measured transmission against the exact mean while the attenuation goes from a to b (dB)
        static void CheckAtt(string name, double trans, double a, double b) {
            double k = Math.Log(10) / 10;
            double exact = a == b ? Math.Exp(-k * a) : (Math.Exp(-k * a) - Math.Exp(-k * b)) / (k * (b - a));
            double err = -10 * Math.Log10(trans / exact);
            errAtt.Add(err);
            Check(Math.Abs(err) < 0.6, $"{name}: {-10 * Math.Log10(trans):F2} dB instead of {-10 * Math.Log10(exact):F2}");
        }

        // Position in Acq (dB) against the position calculated from the counts, for a movement of width dB during the acquisition
        static void CheckPos(string name, double trans, double pos, double width) {
            double x = Math.Log(10) / 20 * width;
            double real = -10 * Math.Log10(trans) + (width == 0 ? 0 : 10 * Math.Log10(Math.Sinh(x) / x));
            errPos.Add(pos - real);
            Check(Math.Abs(pos - real) < 0.3, $"{name}: position in Acq {pos:F2}, from the counts {real:F2}");
        }

        static void CheckTime(double time) {
            for (int i = 0; i < acq.Count; i++)
                Check(Math.Abs(acq[i].TimeEff - time) < 0.02, $"pass {i}: effective time {acq[i].TimeEff:F3} s instead of {time} s");
        }

        // The histogram of pass i starts at i * time, with no error added at each pass
        static void CheckPeriod(double time, int from = 1) {
            for (int i = from; i < acq.Count; i++)
                Check(Math.Abs(acq[i].Start - acq[0].Start - i * time) < 0.02, $"pass {i}: start at {acq[i].Start - acq[0].Start:F3} s instead of {i * time:F3} s");
        }

        // Loop and stepper numbers from 1, as on the screen
        static void Loop(int number, int first, int last, int delta = 1) {
            var l = Set.Loop[number - 1];
            l.First = first;
            l.Last = last;
            l.Delta = delta;
            l.Home = first;
        }

        // StepSimAtt; loop 0 = NONE
        static void Stepper(int loop, double factor, int freq, int number = 1) {
            var s = Set.Step[number - 1];
            s.Type = "SIM_ATT";
            s.Loop = loop - 1;
            s.Factor = factor;
            s.Freq = freq;
        }

        static void Measure(double abortAfter = TIMEOUT, bool errorExpected = false) {
            loops = [];
            area = [];
            pos = [];
            acq = [];
            trimRoi = [];
            asked = [];
            numPlot = 0;
            error = "";
            aborted = false;
            Set.Display.Continue = true;   // skip the Oscilloscope
            using (new Timer(_ => Run.Abort = true, null, (int)(abortAfter * 1000), Timeout.Infinite)) Run.Measure();
            if (!errorExpected) Check(error == "", error.Replace("\n", ", "));
            for (int i = 0; i < acq.Count; i++)
                Check(acq[i].Pass == i && string.Concat(acq[i].Loop) == loops[i], $"pass {i}: Acq has pass {acq[i].Pass}, loops {string.Concat(acq[i].Loop)}");
            Check(aborted == (abortAfter < TIMEOUT), aborted ? "stopped after the timeout" : "Abort ignored");
        }

        // Counts of the first page of each loop pass, read from the data file
        static List<double> FileArea(string path) {
            byte[] file = File.ReadAllBytes(path);
            int curve = 204 + 4 * Set.Spc.NumBins;
            List<double> res = [];
            for (int i = 764; i < file.Length; i += curve * Set.Spc.NumDet * Set.Spc.NumBoard) {
                double sum = 0;
                foreach (uint n in MemoryMarshal.Cast<byte, uint>(file.AsSpan(i + 204, 4 * Set.Spc.NumBins))) sum += n;
                res.Add(sum);
            }
            return res;
        }

        static void Check(bool ok, string message) { if (!ok) wrong.Add(message); }

        // Run one scan from clean settings and print the result
        static void Scan(string name, Action scan, string todo = "") {
            Set = new SetData();
            Set.Spc.NumBins = 1000;
            Set.Spc.BinWidth = 10;
            Set.Spc.TimeMeas = 0.05;
            Set.Spc.TimeOscill = 0.01;
            Set.Store.Fdir = DIR;
            Set.Store.Save = false;
            wrong = [];
            slow = null;
            answer = null;
            answerPos = null;
            answerHome = false;
            errAtt = [];
            errPos = [];
            StepSimAtt.Latency = 0;
            StepSimAtt.SpeedError = 0;
            Console.Write($"{name,-30}");
            try { scan(); }
            catch (Exception ex) { wrong.Add(ex.Message); }
            bool ok = wrong.Count == 0;
            if (!ok && todo == "") numFail++;
            if (errAtt.Count > 0) Console.Write($"error {errAtt.Min():F2} to {errAtt.Max():F2} dB, position {errPos.Min():F2} to {errPos.Max():F2}  ");
            Console.WriteLine(ok ? (todo == "" ? "PASS" : $"PASS, delete todo {todo}") : (todo == "" ? "FAIL" : $"TODO {todo}"));
            foreach (string s in wrong) Console.WriteLine("    " + s);
        }
    }
}
