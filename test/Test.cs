using System.Runtime.InteropServices;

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
        static double posNow;            // last position shown, also after the end of the loop
        static string error = "";        // text of the pop-ups
        static bool aborted;

        static Func<string, string?>? answer;   // answer when the data file exists; null = nobody answers
        static int[] actual = new int[Konst.MAX_LOOP];
        static List<string> wrong = [];
        static int numFail;

        static int Main() {
            Display.LoopUpdated += (i, value) => actual[i] = value;
            Display.StepUpdated += (i, value) => { if (i == 0) posNow = value; };
            Display.RoiUpdated += (res, zoom) => { loops.Add(string.Concat(actual)); area.Add(res[0].Area); pos.Add(posNow); };
            Display.ErrorRequested += text => error += text;
            Display.FileRequested += path => answer?.Invoke(path);
            Display.TextRequested += (text, newline) => { aborted |= text.StartsWith("ABORTED"); if (Verbose) Console.Write(text + (newline ? "\n" : "")); };
            if (Directory.Exists(DIR)) Directory.Delete(DIR, true);
            Directory.CreateDirectory(DIR);
            // todo = stage of doc/strategy.md that will make the scan pass; delete it when the scan passes
            Scan("1 Nested loops and file", Nested);
            Scan("2 DOS spectrum", Spectrum);
            Scan("3 Attenuator", Attenuator);
            Scan("4 Downward loop and Home", Downward, todo: "B");
            Scan("5 Stepper with Loop NONE", LoopNone, todo: "B");
            Scan("6 Error, Abort, restart", Restart);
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

        // ===== TOOLS =====
        // Loop and stepper numbers from 1, as on the screen
        static void Loop(int number, int first, int last, int delta = 1) {
            var l = Set.Loop[number - 1];
            l.First = first;
            l.Last = last;
            l.Delta = delta;
            l.Home = first;
        }

        // STEP1 = StepSimAtt; loop 0 = NONE
        static void Stepper(int loop, double factor, int freq) {
            var s = Set.Step[0];
            s.Type = "SIM_ATT";
            s.Loop = loop - 1;
            s.Factor = factor;
            s.Freq = freq;
        }

        static void Measure(double abortAfter = TIMEOUT, bool errorExpected = false) {
            loops = [];
            area = [];
            pos = [];
            error = "";
            aborted = false;
            Set.Display.Continue = true;   // skip the Oscilloscope
            using (new Timer(_ => Run.Abort = true, null, (int)(abortAfter * 1000), Timeout.Infinite)) Run.Measure();
            if (!errorExpected) Check(error == "", error.Replace("\n", ", "));
            Check(aborted == (abortAfter < TIMEOUT), aborted ? "stopped after the timeout" : "Abort ignored");
        }

        // Counts of the first page of each loop pass, read from the data file
        static List<double> FileArea(string path) {
            var data = MemoryMarshal.Cast<byte, uint>(File.ReadAllBytes(path).AsSpan(Konst.HEAD_LEN));
            int num = Set.Spc.NumBins * Set.Spc.NumDet;
            List<double> res = [];
            for (int i = 0; i < data.Length; i += num) {
                double sum = 0;
                foreach (uint n in data.Slice(i, Set.Spc.NumBins)) sum += n;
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
            Console.Write($"{name,-28}");
            try { scan(); }
            catch (Exception ex) { wrong.Add(ex.Message); }
            bool ok = wrong.Count == 0;
            if (!ok && todo == "") numFail++;
            Console.WriteLine(ok ? (todo == "" ? "PASS" : $"PASS, delete todo {todo}") : (todo == "" ? "FAIL" : $"TODO {todo}"));
            foreach (string s in wrong) Console.WriteLine("    " + s);
        }
    }
}
