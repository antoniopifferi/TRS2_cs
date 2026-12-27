using System;
using System.Diagnostics;

namespace TRS2 {
    // Simulated attenuator: a motor whose position, in user units, is the attenuation in dB
    public class StepSimAtt : Step {
        private long start;
        private long goal;
        private long started;
        private double speed = 100;

        public StepSimAtt(int index) : base(index) { }

        protected override void InitDev() { start = goal = _home; }   // simulated motor starts at Home

        protected override void SetVelDev(double freq) {
            speed = freq > 0 ? freq : 100;
        }

        protected override void MoveDev(long goal) {
            start = TellPosDev();
            this.goal = goal;
            started = Stopwatch.GetTimestamp();
            Display.Text($"Step {this.iS} simulated move from {start} to {goal} at time {started}");
        }

        // Simulated position; it also sets Data.Att = position in user units (dB), so the attenuation follows the motion
        protected override long TellPosDev() {
            long pos = SimPos();
            Run.data!.Att = (float)(pos / Set.Step[iS].Factor);
            return pos;
        }

        private long SimPos() {
            long distance = goal - start;
            if (distance == 0) return goal;
            long moved = (long)((Stopwatch.GetTimestamp() - started) / (double)Stopwatch.Frequency * speed);
            if (moved >= Math.Abs(distance)) return goal;
            return start + Math.Sign(distance) * moved;
        }

        protected override void StopDev() {
            start = TellPosDev();
            goal = start;
        }
    }
}
