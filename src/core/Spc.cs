using System;
using System.Threading;
using System.Threading.Tasks;
using TypeData = System.UInt32; // 4 bytes

namespace TRS2 {
    public abstract class Spc {
        private readonly Data data = Run.data; //ASK is this needed? why not just use Run.data directly?
        public bool isTrash = false;
        private Task? acquisition;  // producer: its exception is kept and rethrown by CheckError/Stop
        private volatile bool running;

        protected Spc() { }

        public void Init() {
            Display.Text("initialising SPC " + Set.Spc.Type + "...",false);
            InitDev();
            Display.Text("SUCCESS");
        }

        public void Start(double seconds) {
            SetTimeDev(seconds);
            StartDev();
            running = true;
            acquisition = Task.Factory.StartNew(Acquire, TaskCreationOptions.LongRunning);
        }

        public void Stop() {
            running = false;
            try { StopDev(); }
            finally {
                try { acquisition?.Wait(); } catch { } // wait for the end, its error is rethrown below
                Volatile.Write(ref data.Consumed, Volatile.Read(ref data.Produced));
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
            while (running) {
                WaitDev();
                if (!running) break;
                GetDev();
                long n = Volatile.Read(ref data.Produced);
                while (running && n - Volatile.Read(ref data.Consumed) >= data.NumAcq)
                    Thread.Yield();
                if (!running) break;
                RestartDev();
                CopyDev(data.Ring((int)(n % data.NumAcq)));
                Volatile.Write(ref data.Produced, n + 1);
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