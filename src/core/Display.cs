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
        internal static event Action<string>? ErrorRequested;
        internal static event Func<string, string?>? FileRequested;
        internal static event Func<string, string, string?>? PosRequested;
        internal static event Func<string, bool>? YesRequested;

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

        // Pop-up with the text of an error: returns when the user closes it
        public static void Error(string text) => ErrorRequested?.Invoke(text);

        // The data file already exists: returns the same path (overwrite), a new path, or null (do not save).
        // Without a GUI the answer is null, so a file is never overwritten by accident
        public static string? AskFile(string path) => FileRequested?.Invoke(path);

        // Name of the position file to write, starting from the one suggested in path. Null = do not save, also without a GUI
        public static string? AskPos(string title, string path) => PosRequested?.Invoke(title, path);

        // Question with answer yes or no. Without a GUI the answer is no
        public static bool AskYes(string text) => YesRequested?.Invoke(text) ?? false;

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