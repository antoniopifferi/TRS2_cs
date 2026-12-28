using System;
using System.Diagnostics;

namespace TRS2 {
    // Simulated attenuator: a motor whose position, in user units, is the attenuation in dB.
    // The simulated Spc reads the attenuation at any time from its own task, so it follows the movement: here the lock is needed
    public class StepSimAtt : Step {
        private readonly object sync = new();
        private long start;
        private long goal;
        private long started;
        private double speed = 100;

        public StepSimAtt(int index) : base(index) { }

        protected override void InitDev() {
            start = goal = _home;   // simulated motor starts at Home
            Run.data!.Att.Add(() => SimPos() / Set.Step[iS].Factor);
        }

        protected override void SetVelDev(double freq) { lock (sync) { Restart(goal); speed = freq > 0 ? freq : 100; } }

        protected override void MoveDev(long goal) {
            Display.Text($"Step {this.iS} simulated move from {SimPos():F0} to {goal} at speed {speed:F1}");
            lock (sync) Restart(goal);
        }

        protected override long TellPosDev() => (long)Math.Round(SimPos());

        protected override void StopDev() { lock (sync) Restart((long)SimPos()); }

        // New movement from the present position
        private void Restart(long goal) {
            start = (long)Math.Round(SimPos());
            this.goal = goal;
            started = Stopwatch.GetTimestamp();
        }

        private double SimPos() {
            lock (sync) {
                double moved = Stopwatch.GetElapsedTime(started).TotalSeconds * speed;
                return moved >= Math.Abs(goal - start) ? goal : start + Math.Sign(goal - start) * moved;
            }
        }
    }
}
