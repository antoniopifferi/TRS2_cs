using CommunityToolkit.Mvvm.ComponentModel;

namespace TRS2 {
    public partial class SetData : ObservableObject {
        // members of Set
        public SpcData Spc { get; set; } = new();
        public SwabData Swab { get; set; } = new();
        public DosData[] Dos { get; set; } = {
            new("Rho", "cm") { Value = 2.0 },
            new("Mua", "cm-1") { Value = 0.1 },
            new("Mus", "cm-1") { Value = 10.0 },
            new("Power", "mW") { Value = 1.0 },
            new("Responsivity", "mm2 sr") { Value = 1.0 },
            new("Lambda", "nm") { Value = 800.0 },
        };
        public StoreData Store { get; set; } = new();
        public DisplayData Display { get; set; } = new();
        public LoopData[] Loop { get; set; } = CreateArray(Konst.MAX_LOOP, i => new LoopData(i + 1));
        public StepData[] Step { get; set; } = CreateArray(Konst.MAX_STEP, i => new StepData(i + 1));
        public TrimData[] Trim { get; set; } = CreateArray(Konst.MAX_TRIM, i => new TrimData(i + 1));
        public RangeData[] Range { get; set; } = { new("Ref"), new("Sig") };   // [0]=Ref, [1]=Sig: automatic ranges for the ROI table
        [ObservableProperty] private string roiMode = "SIG";                  // REF | SIG | REFSIG_ | MANUAL
        partial void OnRoiModeChanged(string value) => Set.FillRoi();          // global Set, not this: see FillRoi
        public RoiData[] Roi { get; set; } = CreateArray(Konst.MAX_ROI, i => new RoiData(i + 1));

        public partial class SpcData : ObservableObject {
            [ObservableProperty] private string type = "SIM_MULTI";
            public string Wait { get; set; } = "SPC";   // who decides the end of a histogram: SPC | DELAY | TIME | POS
            public double TimeMeas { get; set; } = 1.0;
            public double TimeOscill { get; set; } = 1.0;
            public int NumBins { get; set; } = 4096;
            public double BinWidth { get; set; } = 1.0;
            [ObservableProperty] private int numDet = 1;
            public int NumBoard { get; set; } = 1;

            // support function to change NumDet when Type is changed
            partial void OnTypeChanged(string value)
            {
                if (value == "SWAB")
                    NumDet = Set.Swab.Setting.Count(s => s.Type == "SIGN");
            }
        }

        public partial class SwabData {
            public string Type { get; set; } = "REAL";
            public string Meas { get; set; } = "HIST";
            public string Start { get; set; } = "SYNC";
            public string FilteredChannel { get; set; } = "SYNC";
            public bool SaveTags { get; set; }
            public string SplitFile { get; set; } = "NO";
            public string FileVirt { get; set; } = @"C:\Temp\Temp";
            public uint FrequencyDivider { get; set; }
            public uint FrequencyMultiplier { get; set; }
            public bool Filter { get; set; }
            public bool Reverse { get; set; }
            public SettingData[] Setting { get; set; } = CreateArray(18, i => new SettingData(i + 1));

            public partial class SettingData : ObservableObject {
                public SettingData(int number) { Number = number; }
                public int Number { get; }
                public string Channel => $"Channel{Number:00}";
                [ObservableProperty] private string type = "NONE";
                public double Level { get; set; } = 0.0;
                public int Delay { get; set; }
                public int Deadtime { get; set; }
                public int Hysteresis { get; set; } = 0;

                partial void OnTypeChanged(string value) {
                    if (Set.Spc.Type == "SWAB")
                        Set.Spc.NumDet = Set.Swab.Setting.Count(s => s.Type == "SIGN");
                }
            }
        }

        public partial class DosData {
            public DosData(string param, string unit) { Param = param; Unit = unit; }
            public string Param { get; }
            public string Unit { get; }
            public double Value { get; set; }
            public string File { get; set; } = string.Empty;
            public int Loop { get; set; } = -1;
        }

        public partial class RoiData : ObservableObject {
            public RoiData(int number) { Number = number; page = number - 1; }
            public int Number { get; }
            [ObservableProperty] private int page;
            [ObservableProperty] private int first = 0;
            [ObservableProperty] private int last = 4095;
            [ObservableProperty] private double fract = 0.5;  // Width at Fract*Max; 0 = Width over the whole range
        }

        public partial class RangeData : ObservableObject {
            public RangeData(string name) { Name = name; }
            public string Name { get; }
            [ObservableProperty] private int first = 0;
            [ObservableProperty] private int last = 4095;
            [ObservableProperty] private double fract = 0.5;
            protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e) {
                base.OnPropertyChanged(e);
                Set.FillRoi();
            }
        }

        // Fill the ROI table from the Ref/Sig ranges; MANUAL leaves it to the user.
        // Always called on the global Set: while a file is loaded the new object is half-filled, and its saved table is already right.
        public void FillRoi() {
            if (RoiMode == "MANUAL") return;
            bool refsig = RoiMode == "REFSIG_";
            for (int i = 0; i < Roi.Length; i++) {
                var r = Range[RoiMode == "REF" || (refsig && i % 2 == 0) ? 0 : 1];
                Roi[i].Page = refsig ? i / 2 : i;
                Roi[i].First = r.First; Roi[i].Last = r.Last; Roi[i].Fract = r.Fract;
            }
        }

        public partial class StoreData {
            public string Fdir { get; set; } = @"C:\Temp";
            public string Fext { get; set; } = "DAT";
            public string Prefix { get; set; } = "AAAAm";
            public int Tag { get; set; } = 0;
            public string Type { get; set; } = "BINARY";
            public bool Save { get; set; } = true;
            public bool SaveSet { get; set; } = true;   // settings beside the data file, same name with extension .json
        }

        public partial class DisplayData {
            public bool Continue { get; set; }
            public bool ShowRoi { get; set; } = true;   // compute and show all ROIs; off = only the zoom ROI (for speed)
            public int RoiZoom { get; set; } = -1;      // ROI shown in the big zoom box, -1 = none
        }

        public partial class LoopData : ObservableObject {
            public LoopData(int number) { Number = number; } public int Number { get; }
            public int Home { get; set; }
            [ObservableProperty] private int first; // need to be lowercase for [ObservableProperty] to work
            [ObservableProperty] private int last; // need to be lowercase for [ObservableProperty] to work
            [ObservableProperty] private int delta = 1; // need to be lowercase for [ObservableProperty] to work
            // NONE: Spc starts and stops at each pass. CONT, RANGE: Spc is stopped only by something that disturbs, e.g. a move.
            // A stepper on this loop: CONT = one slow movement per interval, then the last pass at Last, RANGE = one slow movement from First to Last (Num = intervals)
            [ObservableProperty] private string cont = "NONE";
            public int Num => Math.Abs((Last - First) / Delta) + (Cont == "RANGE" ? 0 : 1);
            public int Val(int i) => First + i * Math.Abs(Delta) * (Last < First ? -1 : 1);   // loop value of point i, also downward
            public int Actual { get; set; }
            public string FileBreak { get; set; } = string.Empty;
            public bool Break { get; set; }
            public bool Invert { get; set; }

            // Needed for visualization.
            partial void OnFirstChanged(int value) => OnPropertyChanged(nameof(Num));
            partial void OnLastChanged(int value) => OnPropertyChanged(nameof(Num));
            partial void OnDeltaChanged(int value) => OnPropertyChanged(nameof(Num));
            partial void OnContChanged(string value) => OnPropertyChanged(nameof(Num));
        }

        public partial class StepData {
            public StepData(int number) { Number = number; }
            public int Number { get; }
            public string Type { get; set; } = "NONE";
            public int Com { get; set; }
            public int Axis { get; set; } = 1;
            public string Mode { get; set; } = "SINGLE";
            public string Sign { get; set; } = "POS";   // POS: the signal grows with the position, NEG: it falls (e.g. attenuation in dB). Used by Trim RANGE
            public int Loop { get; set; } = -1;
            public string Hold { get; set; } = "OFF";
            public string Lcd { get; set; } = "OFF";
            public string FileName { get; set; } = string.Empty;
            public int MinHw { get; set; } = int.MinValue;
            public int MaxHw { get; set; } = int.MaxValue;
            public int FreqMin { get; set; }
            public int FreqMax { get; set; }
            public int Freq { get; set; }
            public int FreqDelta { get; set; }
            public double Factor { get; set; } = 1.0;
            public bool Sort { get; set; }
        }

        public partial class TrimData {
            public TrimData(int number) { Number = number; }
            public int Number { get; }
            public int Step { get; set; } = -1;
            public int Loop { get; set; } = -1;
            public string Type { get; set; } = "CONT";      // CONT: continuous movement | LIGHT: step by step
            public string Wait { get; set; } = "SPC";       // SPC | DELAY | TIME | POS, the last two only for CONT
            public string Target { get; set; } = "AREA";    // AREA | WIDTH
            public double LowCps { get; set; }              // Low and High: accepted without moving (only RANGE). Counts/s for AREA, ps for WIDTH
            public double GoalCps { get; set; }
            public double HighCps { get; set; }
            public string Sign { get; set; } = "HIGHER";    // success when the value is HIGHER or LOWER than Goal (not used by RANGE)
            public int Roi { get; set; } = 0;               // ROI_01: a Trim always needs a ROI. Not used if there is a FileName
            public double Time { get; set; }     // s, for each trial
            public double Delta { get; set; }    // user units, for each trial. Only a size: its sign is ignored
            public int Num { get; set; }         // maximum number of trials
            public string Scan { get; set; } = "RANGE";
            public string OnBreak { get; set; } = "BEFORE";
            public bool Display { get; set; }    // show the plot during the Trim
            public bool Status { get; set; }     // show ROI values, position and trial during the Trim
            public bool Prompt { get; set; }     // after the measurement ask to save the positions found in a .pos file
            public string FileName { get; set; } = string.Empty;   // trm\FileName.TRM: a ROI for each loop value, see Trim.ReadRoi
        }

        private static T[] CreateArray<T>(int length, Func<int, T> factory) {
            var array = new T[length];
            for (int i = 0; i < array.Length; i++) array[i] = factory(i);
            return array;
            }
        }
}
