using System;
using System.Diagnostics;
using System.Threading;

namespace TRS2 {
    // Simulated attenuator: a motor whose position, in user units, is the attenuation in dB. At 40 the signal is 10000 times lower.
    // The simulated Spc reads the attenuation at any time from its own task, so it follows the movement: here the lock is needed
    public class StepSimAtt : Step {
        protected override int TELL_POS_ms => 50;   // ms, pause between two readings during a continuous movement
        public static int Latency = 0;              // ms, time to answer TellPos (changed by Test)
        public static double SpeedError = 0;        // 0.01 = 1% faster than asked, -1 = the motor does not move (changed by Test)
        private readonly object sync = new();
        private long start;
        private long goal;
        private long started;
        private double speed = 100;

        public StepSimAtt(int index) : base(index) { }

        protected override void InitDev() {
            start = goal = _home;   // simulated motor starts at Home
            Run.data!.SimAtt.Add(this);
        }

        public double Att => SimPos() / Set.Step[iS].Factor;   // dB, now: also while it moves. See Data.Trans

        protected override void SetVelDev(double freq) { lock (sync) { Restart(goal); speed = freq > 0 ? freq : 100; } }

        protected override void MoveDev(long goal) {
            Display.Text($"Step {this.iS} simulated move from {SimPos():F0} to {goal} at speed {speed:F1}");
            lock (sync) Restart(goal);
        }

        protected override long TellPosDev() {
            if (Latency > 0) Thread.Sleep(Latency / 2);
            long pos = (long)Math.Round(SimPos());
            if (Latency > 0) Thread.Sleep(Latency / 2);
            return pos;
        }

        protected override void StopDev() { lock (sync) Restart((long)SimPos()); }

        // New movement from the present position
        private void Restart(long goal) {
            start = (long)Math.Round(SimPos());
            this.goal = goal;
            started = Stopwatch.GetTimestamp();
        }

        private double SimPos() {
            lock (sync) {
                double moved = Stopwatch.GetElapsedTime(started).TotalSeconds * speed * (1 + SpeedError);
                return moved >= Math.Abs(goal - start) ? goal : start + Math.Sign(goal - start) * moved;
            }
        }
    }
}
