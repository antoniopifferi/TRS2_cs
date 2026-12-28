using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace TRS2 {
    // Data file as in TRS: header, then for each pass and each page a sub-header and the histogram (uint, 4 bytes per bin)
    public static class Store {
        private static byte[] header = new byte[Konst.HEAD_LEN];
        private static byte[] sub = new byte[Konst.SUB_LEN];
        private static double start;   // s (Clock), time written in the header: origin of Start in the sub-headers
        public static string DataPath = string.Empty; // full path to data file
        private static FileStream? datafileobj;

        // Open the data file. If the user chooses not to save (Save off, Cancel, no valid name) go on without file.
        // Any error in creating the file is thrown and aborts the measurement.
        public static void Init() {
            var store = Set.Store;
            DataPath = Path.Combine(store.Fdir,$"{store.Prefix}{store.Tag:D4}.{store.Fext.TrimStart('.')}");
            if (!store.Save) return;
            if (File.Exists(DataPath)) {
                string? path = Display.AskFile(DataPath);
                if (path == null) { Display.Text("File NOT saved"); return; }
                DataPath = path;
                }
            CompileHead();
            datafileobj = new FileStream(DataPath,FileMode.Create,FileAccess.Write,FileShare.Read);
            datafileobj.Write(header);
            if (store.SaveSet) SaveSet(Path.ChangeExtension(DataPath, ".json"));   // only the data file is checked: an old .json is overwritten
            Display.Text("Initialised File: " + DataPath);
            }

        // Write all the settings in a file that LoadSet can read
        public static void SaveSet(string path) => File.WriteAllText(path, JsonSerializer.Serialize(Set, new JsonSerializerOptions { WriteIndented = true }));

        public static void Save() {
            var data = Run.data;
            var file = datafileobj;
            if (data is null || file is null) return;
            for (int page = 0; page < data.NumPages; page++) {
                CompileSub(data.Acq, page);
                file.Write(sub);
                file.Write(MemoryMarshal.AsBytes(data.Archive.AsSpan(page * data.NumBins, data.NumBins)));
                }
            }

        public static void Close() {
            datafileobj?.Close();
            datafileobj = null;
            }

        // Same fields and order as sHeader2 in TRS (int = long in C). There is room only for LOOP3, LOOP4, LOOP5
        private static void CompileHead() {
            Array.Clear(header);
            using var w = new BinaryWriter(new MemoryStream(header));
            start = Clock.Now;
            w.Write((short)-Konst.HEAD_VER_DUE); w.Write((short)Konst.HEAD_VER_GEN);
            w.Write(1);                             // SubHeader: present
            w.Write(Konst.HEAD_VER_SUB);
            w.Write(Konst.HEAD_LEN);
            w.Write(Konst.SUB_LEN);
            w.Write(sizeof(uint));                  // SizeData
            w.Write(1); w.Write(0); w.Write(0);     // Kind, Appl (GEN), Oma
            Text(w, DateTime.Now.ToString("MM-dd-yyyy", CultureInfo.InvariantCulture), 11);
            Text(w, DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture), 9);
            var loop = Set.Loop.AsSpan(2);
            foreach (var l in loop) w.Write(l.Home);
            foreach (var l in loop) w.Write(l.First);
            foreach (var l in loop) w.Write(l.Last);
            foreach (var l in loop) w.Write(l.Delta);
            foreach (var l in loop) w.Write(l.Num);
            int num = 1;
            foreach (var l in Set.Loop) num *= l.Num;
            w.Write(Run.data!.NumBins);
            w.Write(Run.data.NumPages);
            w.Write(num); w.Write(1);               // FrameNum, RamNum: all the passes in one block
            w.Write(Set.Spc.TimeMeas);
            w.Write(Set.Spc.BinWidth);              // McaFactor, ps
            // Then MeasNorm, labels, Const (n, rho, thickness), Mamm: not in TRS2, all 0
            }

        // Sub-header of TRS2. The bytes after Pos are free, all 0
        private static void CompileSub(in Acq acq, int page) {
            Array.Clear(sub);
            using var w = new BinaryWriter(new MemoryStream(sub));
            w.Write(acq.Pass);                                                  //   0 int
            w.Write(page);                                                      //   4 int, from 0
            w.Write(page / Set.Spc.NumDet + 1);                                 //   8 int, board from 1
            w.Write(page % Set.Spc.NumDet + 1);                                 //  12 int, detector from 1
            foreach (int i in acq.Loop) w.Write(i);                             //  16 int[5], index of LOOP1..LOOP5, from 0
            for (int i = 0; i < Konst.MAX_LOOP; i++) w.Write(Set.Loop[i].Val(acq.Loop[i]));   //  36 int[5], value of LOOP1..LOOP5
            w.Write(acq.Start - start);                                         //  56 double, s from the time in the header
            w.Write(Set.Spc.TimeMeas);                                          //  64 double, s, nominal
            w.Write(acq.TimeEff);                                               //  72 double, s, effective
            foreach (double pos in acq.Pos) w.Write(pos);                       //  80 double[10], mean position of STEP1..STEP10, user units
            }

        private static void Text(BinaryWriter w, string text, int len) => w.Write(Encoding.ASCII.GetBytes(text.PadRight(len, '\0')));
        }
    }
