using System;
using System.Threading;
using System.Threading.Tasks;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    public abstract class Spc {
        private readonly Data data = Run.data!;
        private Task? acquisition;  // producer: its exception is kept and rethrown by CheckError/Stop
        public volatile bool Running;

        const double TIME_FREE = 360000;                  // s (100 h): time given to the board when it does not decide the end of a histogram
        private readonly SemaphoreSlim next = new(0);     // Next() called by Run
        private string wait = "SPC";                      // who decides the end of a histogram, see WaitEnd
        private double time;                              // s, acquisition time asked by Start
        private double start;                             // s, start of the histogram in progress (Clock)
        protected double TimeEff;                         // s, effective time of the last histogram, ready before GetDev

        protected Spc() { }

        public void Init() {
            Display.Text("initialising SPC " + Set.Spc.Type + "...",false);
            InitDev();
            Display.Text("SUCCESS");
        }

        // Everything acquired after Start is clean: a running acquisition is stopped first, and Stop discards its histograms
        public void Start(double seconds, string wait) {
            if (Running) Stop();
            time = seconds;
            this.wait = wait;
            while (next.Wait(0)) { }   // forget old calls of Next
            SetTimeDev(wait == "SPC" ? seconds : TIME_FREE);
            StartDev();
            start = Clock.Now;
            Running = true;
            acquisition = Task.Factory.StartNew(Acquire, TaskCreationOptions.LongRunning);
        }

        // The histogram in progress ends now and the next one starts (only for the Wait decided by Run)
        public void Next() { next.Release(); }

        public void Stop() {
            Running = false;
            try { StopDev(); }
            finally {
                try { acquisition?.Wait(); } catch { } // wait for the end, its error is rethrown below
                data.Consumed = data.Produced;
            }
            Task? t = acquisition;
            acquisition = null;
            t?.GetAwaiter().GetResult();
        }

        public void Close() {
            try { Stop(); }
            finally { CloseDev(); }
        }

        // Rethrow (on the measurement thread) the error raised in the acquisition task, if any
        public void CheckError() {
            if (acquisition?.IsFaulted == true) acquisition.GetAwaiter().GetResult();
        }

        public void Acquire() {
            while (Running) {
                WaitEnd();
                if (!Running) break;
                TimeEff = wait == "SPC" ? time : Clock.Now - start;
                if (wait != "SPC") StopDev();   // the board is still running
                TimeEff = TimeEffDev();
                GetDev();
                int n = data.Produced;
                while (Running && n - data.Consumed >= data.NumAcq)
                    Thread.Yield();
                if (!Running) break;
                data.RingAcq[n % data.NumAcq] = new Acq { Start = start, TimeEff = TimeEff };
                RestartDev();
                start = Clock.Now;
                CopyDev(data.Ring(n % data.NumAcq));
                data.Produced = n + 1;
            }
        }

        // Wait for the end of the histogram
        private void WaitEnd() {
            switch (wait) {
                case "SPC": WaitDev(); break;                                      // clock of the board
                case "DELAY": Clock.WaitUntil(start + time, Poll); break;          // PC clock, from the real start of the board
                case "TIME" or "POS": while (Poll() && !next.Wait(1)) { } break;            // Run decides, and calls Next
                default: throw new NotSupportedException($"Wait = {wait} not available");
            }
        }

        private bool Poll() { PollDev(); return Running; }

        protected abstract void InitDev();
        protected abstract void CloseDev();
        protected abstract void StartDev();
        protected abstract void StopDev();
        protected abstract void SetTimeDev(double seconds);
        protected abstract void WaitDev();
        protected abstract void GetDev();
        protected abstract void CopyDev(Span<TypeData> destination);
        protected virtual void ClearDev() { }
        protected virtual void RestartDev() { }
        protected virtual double TimeEffDev() => TimeEff;   // boards that measure it return their own value (s)
        protected virtual void PollDev() { }                // called again and again while the PC waits (only for the simulators)
    }
}