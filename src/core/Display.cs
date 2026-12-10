using System;

namespace TRS2 {
    public static class Display {
        internal static event Action? InitRequested;
        internal static event Action<ReadOnlyMemory<uint>>? Updated;
        internal static event Action<string, bool>? TextRequested;
        internal static event Action<int, double>? StepUpdated;
        internal static event Action<int, int>? TrimUpdated;
        internal static event Action<int, int>? LoopUpdated;
        internal static event Action<RoiResult[], int>? RoiUpdated;

        public readonly record struct RoiResult(long Area, uint Max, double Peak, double Width);

        public static void Init() {
            InitRequested?.Invoke();
        }

        public static void LogPlot() {
            Updated?.Invoke(Run.data!.Slice);
        }

        public static void Text(string textString, bool appendNewLine = true) {
            TextRequested?.Invoke(textString, appendNewLine);
        }

        public static void Step(int i, double value) => StepUpdated?.Invoke(i, value);
        public static void Trim(int i, int value) => TrimUpdated?.Invoke(i, value);
        public static void Loop(int i, int value) => LoopUpdated?.Invoke(i, value);

        // Send a copy of the ROI results (the worker keeps overwriting Run.roi), plus the frozen zoom index
        public static void Roi() {
            var r = Run.roi;
            var res = new RoiResult[r.Length];
            for (int i = 0; i < r.Length; i++) res[i] = new(r[i].Area, r[i].Max, r[i].Peak, r[i].Width);
            RoiUpdated?.Invoke(res, TRS2.Roi.Zoom);
        }
    }
}