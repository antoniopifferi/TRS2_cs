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
        static Func<int, int>? slow;     // simulated slow display: ms spent at each loop pass
        static Func<string, string?>? answer;   // answer when the data file exists; null = nobody answers
        static int[] actual = new int[Konst.MAX_LOOP];
        static List<string> wrong = [];
        static int numFail;

        static int Main() {
            Display.LoopUpdated += (i, value) => actual[i] = value;
            Display.StepUpdated += (i, value) => { if (i == 0) posNow = value; };
            Display.RoiUpdated += (res, zoom) => { loops.Add(string.Concat(actual)); area.Add(res[0].Area); pos.Add(posNow); acq.Add(Run.data!.Acq); Thread.Sleep(slow?.Invoke(area.Count - 1) ?? 0); };
            Display.ErrorRequested += text => error += text;
            Display.FileRequested += path => answer?.Invoke(path);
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

        // ===== TOOLS =====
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
