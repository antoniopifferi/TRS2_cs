using System;
using System.IO;

namespace TRS2 {
    public static class Konst {
        public const string AppName = "TRS2";
        public const int MAX_LOOP = 5;
        public const int MAX_STEP = 10;
        public const int MAX_TRIM = 10;
        public const int MAX_ROI = 32;
        public const double TEST_MUS = 10.0; // cm-1
        public const double TEST_MUA = 0.1; // cm-1
        public const double TEST_RHO = 1.0; // cm
        public const double TEST_V = 0.03; // cm/ps
        public const double TEST_AREA = 1000000;
        public const double TEST_NOISE = 0.1;
        public const double PLANCK = 6.62607015e-34; // J s
        public const double C_LIGHT = 2.99792458e8; // m/s
        public const int RAND_MAX = 32767;
        public static readonly string ROOT = FindRoot(); // TRS2_cs folder
        public static readonly string FILE_SET = Path.Combine(ROOT, "set", "TRS2.json");
        public static readonly string FILE_ERR = Path.Combine(ROOT, "set", "Error.log"); // error log, see Err
        public static readonly string REPO_DIR = Path.Combine(ROOT, "repo"); // optical properties files for SpcSimDos (e.g. Abdomen.Mua)
        public const int HEAD_LEN = 764;    // bytes, header of the data file, as in TRS
        public const int SUB_LEN = 204;     // bytes, sub-header before each histogram: same length as in TRS, new content
        public const int HEAD_VER_DUE = 2;
        public const int HEAD_VER_GEN = 0;
        public const int HEAD_VER_SUB = 2;  // version of the sub-header: 1 = TRS, 2 = TRS2
        public const int MAX_ACQ = 512; // max number of slots for acq (full slice) in ring array
        public const int MAX_CURVE = 16; // max number of curves in plot

        // first folder above the exe (bin\...) that contains "set", i.e. TRS2_cs
        private static string FindRoot() {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
                if (Directory.Exists(Path.Combine(d.FullName, "set"))) return d.FullName;
            return AppContext.BaseDirectory;
        }
    }
}
