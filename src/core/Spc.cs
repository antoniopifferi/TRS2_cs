using System;
using System.Threading;
using System.Threading.Tasks;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    public abstract class Spc {
        private readonly Data data = Run.data!;
        private Task? acquisition;  // producer: its exception is kept and rethrown by CheckError/Stop
        public volatile bool Running;

        protected Spc() { }

        public void Init() {
            Display.Text("initialising SPC " + Set.Spc.Type + "...",false);
            InitDev();
            Display.Text("SUCCESS");
        }

        // Everything acquired after Start is clean: a running acquisition is stopped first, and Stop discards its histograms
        public void Start(double seconds) {
            if (Running) Stop();
            SetTimeDev(seconds);
            StartDev();
            Running = true;
            acquisition = Task.Factory.StartNew(Acquire, TaskCreationOptions.LongRunning);
        }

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
                WaitDev();
                if (!Running) break;
                GetDev();
                int n = data.Produced;
                while (Running && n - data.Consumed >= data.NumAcq)
                    Thread.Yield();
                if (!Running) break;
                RestartDev();
                CopyDev(data.Ring(n % data.NumAcq));
                data.Produced = n + 1;
            }
        }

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
    }
}