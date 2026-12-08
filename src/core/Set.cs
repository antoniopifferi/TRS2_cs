using CommunityToolkit.Mvvm.ComponentModel;

namespace TRS2 {
    public partial class SetData {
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
        public RoiData[] Roi { get; set; } = CreateArray(Konst.MAX_ROI, i => new RoiData(i + 1));

        public partial class SpcData : ObservableObject {
            [ObservableProperty] private string type = "TEST";
            public string Wait { get; set; } = "SPC";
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

        public partial class RoiData {
            public RoiData(int number) { Number = number; }
            public int Number { get; }
            public int Low { get; set; } = 0;
            public int High { get; set; } = 4095;
        }

        public partial class StoreData {
            public string Fdir { get; set; } = @"C:\Temp";
            public string Fext { get; set; } = "DAT";
            public string Prefix { get; set; } = "AAAAm";
            public int Tag { get; set; } = 0;
            public string Type { get; set; } = "BINARY";
            public bool Save { get; set; } = true;
        }

        public partial class DisplayData {
            public bool Continue { get; set; }
        }

        public partial class LoopData : ObservableObject {
            public LoopData(int number) { Number = number; } public int Number { get; }
            public int Home { get; set; }
            [ObservableProperty] private int first; // need to be lowercase for [ObservableProperty] to work
            [ObservableProperty] private int last; // need to be lowercase for [ObservableProperty] to work
            [ObservableProperty] private int delta = 1; // need to be lowercase for [ObservableProperty] to work
            public int Num => Math.Abs(Last - First) / Delta + 1;
            public int Actual { get; set; }
            public string FileBreak { get; set; } = string.Empty;
            public bool Break { get; set; }
            public bool Invert { get; set; }
            public string Cont { get; set; } = "NONE";

            // Needed for visualization.
            partial void OnFirstChanged(int value) => OnPropertyChanged(nameof(Num));
            partial void OnLastChanged(int value) => OnPropertyChanged(nameof(Num));
            partial void OnDeltaChanged(int value) => OnPropertyChanged(nameof(Num));
        }

        public partial class StepData {
            public StepData(int number) { Number = number; }
            public int Number { get; }
            public string Type { get; set; } = "NONE";
            public int Com { get; set; }
            public int Axis { get; set; } = 1;
            public string Mode { get; set; } = "SINGLE";
            public string Sign { get; set; } = "POS";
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
            public string Type { get; set; } = "CONT";
            public string Wait { get; set; } = "SPC";
            public string Target { get; set; } = "AREA";
            public int LowCps { get; set; }
            public int GoalCps { get; set; }
            public int HighCps { get; set; }
            public string Sign { get; set; } = "HIGHER";
            public int Roi { get; set; } = -1;
            public double Fraction { get; set; }
            public double Time { get; set; }
            public double Delta { get; set; }
            public int Num { get; set; }
            public string Scan { get; set; } = "RANGE";
            public string OnBreak { get; set; } = "BEFORE";
            public bool Display { get; set; }
            public bool Status { get; set; }
            public bool Prompt { get; set; }
            public string FileName { get; set; } = string.Empty;
        }

        private static T[] CreateArray<T>(int length, Func<int, T> factory) {
            var array = new T[length];
            for (int i = 0; i < array.Length; i++) array[i] = factory(i);
            return array;
            }
        }
}
