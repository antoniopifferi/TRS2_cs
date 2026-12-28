using System;
using System.Diagnostics;
using System.Threading;

namespace TRS2 {
    // PC clock
    public static class Clock {
        const double FAR = 0.03;   // s: Sleep can end about 15 ms late in Windows, so it is used only when the goal is far

        public static double Now => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;   // s, only differences have a meaning

        // Wait until the clock reaches goal (s), or as long as go() is true. go() can also throw, e.g. on Abort
        public static void WaitUntil(double goal, Func<bool> go) {
            while (go() && Now < goal) Pause(goal - Now);
        }

        // One short pause inside a wait loop that will end in about left seconds
        public static void Pause(double left) { if (left > FAR) Thread.Sleep(10); else Thread.Yield(); }
    }
}
