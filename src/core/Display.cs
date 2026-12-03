using System;

namespace TRS2 {
    public static class Display {
        internal static event Action? InitRequested;
        internal static event Action<ReadOnlyMemory<uint>>? Updated;
        internal static event Action<string, bool>? TextRequested;
        internal static event Action<int, double>? StepUpdated;
        internal static event Action<int, int>? TrimUpdated;
        internal static event Action<int, int>? LoopUpdated;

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
    }
}